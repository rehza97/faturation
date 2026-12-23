using System;
using System.Net.Http;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using Facturation.Core;
using Facturation.Core.Domain.Stock;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Platform.Ipc;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Platform.Time;
using Facturation.Service.Handlers;
using Facturation.Service.Rpc;
using Facturation.Service.Security;

namespace Facturation.Service;

/// <summary>Entry point. Runs as a Windows service normally, or as a console program when started by a developer.</summary>
internal static class Program
{
    private static void Main()
    {
        if (Environment.UserInteractive)
        {
            Console.WriteLine("Facturation service (console mode). Press Enter to stop.");
            using var host = new ServiceHost(ConsolePaths(), PipeNames.FromEnvironmentOrDefault());
            host.Start();
            Console.ReadLine();
            host.Stop();
        }
        else
        {
            ServiceBase.Run(new FacturationWindowsService());
        }
    }

    /// <summary>
    /// Console mode only: a developer may point the service at a scratch folder with FACTURATION_DATA_ROOT so a test run never touches real shop data.
    /// The real Windows service ignores this setting and always uses the machine folder.
    /// </summary>
    private static AppPaths ConsolePaths()
    {
        var root = Environment.GetEnvironmentVariable("FACTURATION_DATA_ROOT");
        return string.IsNullOrWhiteSpace(root) ? AppPaths.ForMachine() : new AppPaths(root);
    }
}

/// <summary>The thin Windows-service wrapper. All real work is in <see cref="ServiceHost"/>.</summary>
internal sealed class FacturationWindowsService : ServiceBase
{
    private readonly ServiceHost _host = new(AppPaths.ForMachine(), PipeNames.Default);

    public FacturationWindowsService()
    {
        ServiceName = "FacturationService";
    }

    protected override void OnStart(string[] args) => _host.Start();

    protected override void OnStop() => _host.Stop();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _host.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// Starts and stops everything the service owns. Today: diagnostics (log, error reports, background upload) and the database.
/// Later: the named pipe, the LAN server and the backup worker.
/// </summary>
internal sealed class ServiceHost : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private ILog _log = NullLog.Instance;
    private readonly AppPaths _paths;
    private readonly string _pipeName;
    private PipeServer _pipeServer;

    /// <summary>The single gate for every change to shop data. Null until <see cref="Start"/> has run.</summary>
    public CommandPipeline Pipeline { get; private set; }

    /// <summary>The database key store (the first-run screen reads the recovery code through it). Null until <see cref="Start"/> has run.</summary>
    public DatabaseKeyStore Keys { get; private set; }

    /// <summary>Checks a name and secret and opens a session. Null until <see cref="Start"/> has run.</summary>
    public SignInService SignIn { get; private set; }

    /// <summary>The signed-in people. Null until <see cref="Start"/> has run.</summary>
    public SessionStore Sessions { get; private set; }

    /// <summary>Creates the shop and its owner on the very first start. Null until <see cref="Start"/> has run.</summary>
    public FirstRunSetup FirstRun { get; private set; }

    private ErrorReporter _reporter;

    public ServiceHost(AppPaths paths, string pipeName)
    {
        _paths = paths;
        _pipeName = pipeName;
    }

    public void Start()
    {
        var paths = _paths;
        paths.EnsureCreated();
        StartDiagnostics(paths);
        try
        {
            var keys = new DatabaseKeyStore(paths.DataFolder, paths.DatabaseFile);
            var key = keys.LoadOrCreate();
            var database = new ShopDatabase(paths.DatabaseFile, key.Key);
            database.Migrate();

            var clock = new SystemClock();
            var settings = SecuritySettings.Default;
            var hasher = new PasswordHasher();
            Sessions = new SessionStore(database, clock, settings);
            SignIn = new SignInService(database, hasher, Sessions, clock, settings);
            FirstRun = new FirstRunSetup(database, hasher, clock, settings);
            Pipeline = new CommandPipeline(database, Permissions(), Handlers(hasher, clock, settings), clock, _reporter);
            Keys = keys;

            var deviceId = DeviceIdentity.FromInstallationId(InstallationId.LoadOrCreate(paths.InstallationIdFile));
            var dispatcher = new RpcDispatcher(Pipeline, SignIn, Sessions, FirstRun, keys, database, clock, _reporter, deviceId);
            _pipeServer = new PipeServer(_pipeName, dispatcher, _log);
            _pipeServer.Start();
            AnnounceRecoveryCode(keys, key);
            _log.Info("Service started.");
        }
        catch (Exception ex)
        {
            // Record why the service could not start, then let the failure stop it (Windows shows it as failed).
            _reporter.Report(ex, "service");
            throw;
        }
    }

    /// <summary>Who may run which command. New commands are listed here when their handler is added.</summary>
    private static CommandPermissions Permissions() => new CommandPermissions()
        .Allow(CreateUserHandler.CommandName, Role.Owner)
        .Allow(DeactivateUserHandler.CommandName, Role.Owner)
        .Allow(ChangePasswordHandler.CommandName, Role.Cashier)
        .Allow(SaveCatalogItemHandler.CommandName, Role.Manager)
        .Allow(ReceiveStockHandler.CommandName, Role.Manager)
        .Allow(AdjustStockHandler.CommandName, Role.Manager)
        .Allow(CreateCustomerHandler.CommandName, Role.Cashier)
        .Allow(UpdateCustomerHandler.CommandName, Role.Manager)
        .Allow(IssueInvoiceHandler.CommandName, Role.Cashier)
        .Allow(OpenCashSessionHandler.CommandName, Role.Manager);

    private static ICommandHandler[] Handlers(PasswordHasher hasher, IClock clock, SecuritySettings settings) => new ICommandHandler[]
    {
        new CreateUserHandler(hasher, clock, settings),
        new DeactivateUserHandler(clock),
        new ChangePasswordHandler(hasher, settings),
        new SaveCatalogItemHandler(clock),
        new ReceiveStockHandler(new StockPoster(clock, StockSettings.Default)),
        new AdjustStockHandler(new StockPoster(clock, StockSettings.Default)),
        new CreateCustomerHandler(clock),
        new UpdateCustomerHandler(clock),
        new IssueInvoiceHandler(clock, StockSettings.Default),
        new OpenCashSessionHandler(clock),
    };

    /// <summary>
    /// Tells whoever started the service that a recovery code is waiting. The code itself goes only to the console
    /// of a developer run, never to the log. In the real service the first-run screen shows it later.
    /// </summary>
    private void AnnounceRecoveryCode(DatabaseKeyStore keys, KeyResult key)
    {
        if (key.WasCreated && Environment.UserInteractive)
        {
            Console.WriteLine("New shop database created. RECOVERY CODE (write it down, it is shown only once): " + key.NewRecoveryCode);
        }

        if (keys.HasPendingRecoveryCode)
        {
            _log.Warn("The recovery code has not been confirmed as saved yet.");
        }
    }

    public void Stop()
    {
        _log.Info("Service stopping.");
        _pipeServer?.Stop();
        _stop.Cancel();
    }

    public void Dispose() => _stop.Dispose();

    private void StartDiagnostics(AppPaths paths)
    {
        var clock = new SystemClock();
        var settings = AppSettings.Load(paths.SettingsFile);
        var info = new ReporterInfo("service", Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                                    InstallationId.LoadOrCreate(paths.InstallationIdFile), settings.ShopName);
        var queue = new ReportQueue(paths.ErrorQueueFolder, clock);

        _log = new FileLog(paths.LogsFolder, "service", clock);
        _reporter = new ErrorReporter(info, queue, new BreadcrumbTrail(clock), _log, clock);
        GlobalErrorHandlers.Install(_reporter, _log);

        if (settings.CloudBaseUrl.Length > 0)
        {
            var uploader = new ReportUploader(queue, new HttpReportTransport(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, settings.CloudBaseUrl), _log);
            _ = uploader.RunAsync(_stop.Token);
        }
    }
}
