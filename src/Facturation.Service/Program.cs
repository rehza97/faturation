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
using Facturation.Service.Licensing;
using Facturation.Service.Rpc;
using Facturation.Service.Security;
using Facturation.Service.Updating;

namespace Facturation.Service;

/// <summary>Entry point. Runs as a Windows service normally, or as a console program when started by a developer.</summary>
internal static class Program
{
    private static void Main()
    {
        if (Environment.UserInteractive)
        {
            Console.WriteLine("Facturation service (console mode). Press Enter to stop.");
            using var host = new ServiceHost(AppPaths.FromEnvironmentOrMachine(), PipeNames.FromEnvironmentOrDefault());
            host.Start();
            Console.ReadLine();
            host.Stop();
        }
        else
        {
            ServiceBase.Run(new FacturationWindowsService());
        }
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
    private static readonly TimeSpan FirstServerCheck = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ServerCheckEvery = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FirstOnlineBackup = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan OnlineBackupEvery = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LongestUpload = TimeSpan.FromHours(2);

    private readonly CancellationTokenSource _stop = new();
    private Timer _dailyBackup;
    private Timer _serverCheck;
    private Timer _onlineBackup;
    private LicenceKeeper _licence;
    private ReportQueue _reports;
    private int _uploading;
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
            var installationId = InstallationId.LoadOrCreate(paths.InstallationIdFile);
            var address = new ServerAddress(paths.SettingsFile);
            var server = new ServerLink(new HttpClient { Timeout = LongestAnswer }, address);
            var licence = new LicenceKeeper(new LicenceFile(paths.LicenceFile), database, server, address, clock, installationId, LicenceKeeper.KeyOfThisBuild,
                LicenceKeeper.TestersUntilOfThisBuild);
            _licence = licence;
            var online = new OnlineBackup(paths, backups, database, licence, new ServerLink(new HttpClient { Timeout = LongestUpload }, address), clock);
            licence.IsBackupOff = () => !online.IsWanted();
            var updates = new UpdateService(paths.UpdatesFolder, installationId, licence, server, () => backups.CreateNow(BackupKinds.BeforeUpgrade), new InstallerRunner(paths.DataFolder), _reporter);
            address.Saved += () => StartUploads(address.Value);
            StartUploads(address.Value);
            SignIn = new SignInService(database, hasher, Sessions, clock, settings);
            var inspector = new InspectorAccount(database, clock, InspectorAccount.HashOfThisBuild);
            inspector.AddToOlderShop();
            backups.Restored += inspector.AddToOlderShop;
            FirstRun = new FirstRunSetup(database, hasher, clock, settings, inspector);
            Pipeline = CommandSetup.CreatePipeline(database, hasher, clock, settings, _reporter, licence: request => LicenceGate.Refusal(licence.State().Block, request));
            Keys = keys;

            var deviceId = DeviceIdentity.FromInstallationId(installationId);
            var dispatcher = new RpcDispatcher(Pipeline, SignIn, Sessions, FirstRun, keys, database, clock, _reporter, deviceId, backups, licence, updates, online);
            _pipeServer = new PipeServer(_pipeName, dispatcher, _log);
            updates.FinishLast();
            _pipeServer.Start();
            _dailyBackup = new Timer(_ => RunDailyBackup(backups), null, FirstBackupCheck, BackupCheckEvery);
            _serverCheck = new Timer(_ => CheckWithServer(licence, updates), null, FirstServerCheck, ServerCheckEvery);
            _onlineBackup = new Timer(_ => SendBackup(online), null, FirstOnlineBackup, OnlineBackupEvery);
            licence.Activated += HurryChecks;
            FirstRun.Created += HurryChecks;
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

    /// <summary>
    /// After an activation the server learns the version without waiting for the next round. The shop is created later, so its creation starts
    /// the count again: the first backup needs a shop.
    /// </summary>
    private void HurryChecks()
    {
        _serverCheck.Change(FirstServerCheck, ServerCheckEvery);
        _dailyBackup.Change(FirstBackupCheck, BackupCheckEvery);
        _onlineBackup.Change(FirstOnlineBackup, OnlineBackupEvery);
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

    /// <summary>Has its own timer: a slow line may need an hour, and the licence must not wait for it.</summary>
    private void SendBackup(OnlineBackup online)
    {
        try
        {
            online.Send();
        }
        catch (Exception ex)
        {
            _reporter.Report(ex, "online-backup");
        }
    }

    /// <summary>The licence is confirmed and a newer version is looked for. Being offline is normal and leaves everything as it is.</summary>
    private void CheckWithServer(LicenceKeeper licence, UpdateService updates)
    {
        try
        {
            if (licence.Tend())
            {
                updates.Check();
            }
        }
        catch (Exception ex)
        {
            _reporter.Report(ex, "server-check");
        }
    }

    public void Stop()
    {
        _log.Info("Service stopping.");
        _serverCheck?.Dispose();
        _onlineBackup?.Dispose();
        _dailyBackup?.Dispose();
        _pipeServer?.Stop();
        _stop.Cancel();
    }

    public void Dispose() => _stop.Dispose();

    /// <summary>Starts to send the waiting error reports, once, as soon as the server is known.</summary>
    private void StartUploads(string address)
    {
        if (address != null && Interlocked.Exchange(ref _uploading, 1) == 0)
        {
            var uploader = new ReportUploader(_reports, new HttpReportTransport(new HttpClient { Timeout = LongestAnswer }, address, () => _licence.Device?.Headers), _log);
            _ = uploader.RunAsync(_stop.Token);
        }
    }

    private void StartDiagnostics(AppPaths paths)
    {
        var clock = new SystemClock();
        var settings = AppSettings.Load(paths.SettingsFile);
        var info = new ReporterInfo("service", Assembly.GetExecutingAssembly().GetName().Version.ToString(3),
                                    InstallationId.LoadOrCreate(paths.InstallationIdFile), settings.ShopName);
        _reports = new ReportQueue(paths.ErrorQueueFolder, clock);

        _log = new FileLog(paths.LogsFolder, "service", clock);
        _reporter = new ErrorReporter(info, _reports, new BreadcrumbTrail(clock), _log, clock);
        GlobalErrorHandlers.Install(_reporter, _log);
    }
}
