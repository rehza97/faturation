using System;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Facturation.App.Resources;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Platform.Time;

namespace Facturation.App;

/// <summary>
/// The application object. On start it builds the diagnostics (log, error reporter, uploader) so that anything that goes wrong
/// afterwards is recorded. Connecting to the service and the sign-in screen are added in phase P1.
/// </summary>
public partial class App : Application
{
    private readonly CancellationTokenSource _stopUploads = new();
    private ErrorReporter _reporter;
    private ILog _log = NullLog.Instance;

    /// <summary>Shared by every screen to record steps (<c>Breadcrumbs.Add("screen", "Invoices")</c>) for error reports.</summary>
    public static BreadcrumbTrail Breadcrumbs { get; private set; }

    /// <summary>Lets screens file a user problem report ("Signaler un problème").</summary>
    public static ErrorReporter Reporter { get; private set; }

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        StartDiagnostics();
        DispatcherUnhandledException += OnScreenThreadError;
        new MainWindow().Show();
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _stopUploads.Cancel();
        base.OnExit(e);
    }

    private void StartDiagnostics()
    {
        var paths = AppPaths.ForMachine();
        paths.EnsureCreated();
        var clock = new SystemClock();
        var settings = AppSettings.Load(paths.SettingsFile);
        var info = new ReporterInfo("desktop-app", Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                                    InstallationId.LoadOrCreate(paths.InstallationIdFile), settings.ShopName);
        var queue = new ReportQueue(paths.ErrorQueueFolder, clock);

        _log = new FileLog(paths.LogsFolder, "app", clock);
        Breadcrumbs = new BreadcrumbTrail(clock);
        _reporter = Reporter = new ErrorReporter(info, queue, Breadcrumbs, _log, clock);
        GlobalErrorHandlers.Install(_reporter, _log);

        if (settings.CloudBaseUrl.Length > 0)
        {
            var uploader = new ReportUploader(queue, new HttpReportTransport(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, settings.CloudBaseUrl), _log);
            _ = uploader.RunAsync(_stopUploads.Token);
        }
    }

    /// <summary>
    /// An error on the screen thread. We record it and tell the user in plain French, then keep the program running:
    /// a cashier in the middle of a sale must not lose the screen because of a bug in a side panel.
    /// </summary>
    private void OnScreenThreadError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _reporter.Report(e.Exception, "ui");
        MessageBox.Show(Texts.Get("Error.Unexpected.Body"), Texts.Get("Error.Unexpected.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
