using System;
using System.Net.Http;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Platform.Ipc;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Platform.Time;
using Facturation.Service.Backup;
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
/// It also makes the backup of the day, and one before a new version changes the database.
/// </summary>
internal sealed class ServiceHost : IDisposable
{
    private static readonly TimeSpan FirstBackupCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan BackupCheckEvery = TimeSpan.FromMinutes(15);

    private readonly CancellationTokenSource _stop = new();
    private Timer _dailyBackup;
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
            var clock = new SystemClock();
            var settings = SecuritySettings.Default;
            var hasher = new PasswordHasher();
            Sessions = new SessionStore(database, clock, settings);
            var backups = new BackupService(paths, database, key.Key, keys, Sessions, clock, _reporter);
            if (database.NeedsUpgrade())
            {
                backups.CreateNow(BackupKinds.BeforeUpgrade); // if this fails the service stops here, with the database untouched
            }

            database.Migrate();
            SignIn = new SignInService(database, hasher, Sessions, clock, settings);
            FirstRun = new FirstRunSetup(database, hasher, clock, settings);
            Pipeline = CommandSetup.CreatePipeline(database, hasher, clock, settings, _reporter);
            Keys = keys;

            var deviceId = DeviceIdentity.FromInstallationId(InstallationId.LoadOrCreate(paths.InstallationIdFile));
            var dispatcher = new RpcDispatcher(Pipeline, SignIn, Sessions, FirstRun, keys, database, clock, _reporter, deviceId, backups);
            _pipeServer = new PipeServer(_pipeName, dispatcher, _log);
            _pipeServer.Start();
            _dailyBackup = new Timer(_ => RunDailyBackup(backups), null, FirstBackupCheck, BackupCheckEvery);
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

    /// <summary>A timer must never throw: that would end the whole service.</summary>
    private void RunDailyBackup(BackupService backups)
    {
        try
        {
            backups.MakeDailyBackup();
        }
        catch (Exception ex)
        {
            _reporter.Report(ex, "backup");
        }
    }

    public void Stop()
    {
        _log.Info("Service stopping.");
        _dailyBackup?.Dispose();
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
