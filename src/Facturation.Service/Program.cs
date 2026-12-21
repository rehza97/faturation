using System;
using System.Net.Http;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using Facturation.Data;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Platform.Time;

namespace Facturation.Service;

/// <summary>Entry point. Runs as a Windows service normally, or as a console program when started by a developer.</summary>
internal static class Program
{
    private static void Main()
    {
        if (Environment.UserInteractive)
        {
            Console.WriteLine("Facturation service (console mode). Press Enter to stop.");
            using var host = new ServiceHost();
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
    private readonly ServiceHost _host = new();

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
    private ErrorReporter _reporter;

    public void Start()
    {
        var paths = AppPaths.ForMachine();
        paths.EnsureCreated();
        StartDiagnostics(paths);
        try
        {
            // TODO(P1): replace this development key with a key protected by Windows DPAPI.
            var key = Environment.GetEnvironmentVariable("FACTURATION_DEV_KEY") ?? "dev-only-key";
            new ShopDatabase(paths.DatabaseFile, key).Migrate();
            _log.Info("Service started.");
        }
        catch (Exception ex)
        {
            // Record why the service could not start, then let the failure stop it (Windows shows it as failed).
            _reporter.Report(ex, "service");
            throw;
        }
    }

    public void Stop()
    {
        _log.Info("Service stopping.");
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
