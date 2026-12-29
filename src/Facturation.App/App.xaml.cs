using System;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Baskets;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Platform.Ipc;
using Facturation.Platform.Logging;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Settings;
using Facturation.Platform.Time;

namespace Facturation.App;

/// <summary>
/// The application object. On start it builds the diagnostics (log, error reporter, uploader) so that anything that goes wrong
/// afterwards is recorded, then opens the window; the window finds the service and shows first-run or sign-in.
/// </summary>
public partial class App : Application
{
    private readonly CancellationTokenSource _stopUploads = new();
    private ErrorReporter _reporter;
    private ILog _log = NullLog.Instance;
    private PipeServiceClient _client;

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

        var client = new PipeServiceClient(PipeNames.FromEnvironmentOrDefault());
        _client = client;
        var shell = new ShellViewModel(client, action => Dispatcher.BeginInvoke(action), prepare: info => PrepareScreensAsync(client, info), quit: Shutdown, lastUser: LastUser.OfThisAccount(_log));
        new ShellWindow(shell).Show();
        _ = shell.StartAsync();
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _stopUploads.Cancel();
        _client?.Dispose();
        base.OnExit(e);
    }

    /// <summary>After a sign-in: the screens take the person's name, the shop's settings and the saved shop. If something cannot be read, the person is told.</summary>
    private static async Task PrepareScreensAsync(IServiceClient client, SignInInfo info)
    {
        ShopBook.User = info.Username;
        Access.Current = Access.Of(info);
        Access.IsReadOnly = info.Role == RightsCatalog.InspectorRole;
        RightsDesk.Current = new RightsDesk(client);
        SettingsStore.Current = new SettingsStore(client, info.Role);
        ShopStore.Current = new ShopStore(client);
        var problem = await SettingsStore.Current.LoadAsync();
        if (problem != null)
        {
            ScreenCatalog.Notify(Current.MainWindow, Texts.Get("Settings.NotLoaded") + "\n" + problem);
        }

        problem = await ShopStore.Current.LoadAsync();
        if (problem != null)
        {
            ScreenCatalog.Notify(Current.MainWindow, Texts.Get("Shop.NotLoaded") + "\n" + problem);
        }
    }

    /// <summary>The service can prove which PC reports; this program cannot. It only sends what the service left behind, for example because it does not start.</summary>
    private static readonly TimeSpan LeftToTheService = TimeSpan.FromHours(1);

    private void StartDiagnostics()
    {
        var paths = AppPaths.FromEnvironmentOrMachine();
        paths.EnsureCreated();
        var clock = new SystemClock();
        var settings = AppSettings.Load(paths.SettingsFile);
        var info = new ReporterInfo("desktop-app", Assembly.GetExecutingAssembly().GetName().Version.ToString(3),
                                    InstallationId.LoadOrCreate(paths.InstallationIdFile), settings.ShopName);
        var queue = new ReportQueue(paths.ErrorQueueFolder, clock);

        _log = new FileLog(paths.LogsFolder, "app", clock);
        BasketFile.Current = new BasketFile(paths.BasketsFolder, _log);
        Breadcrumbs = new BreadcrumbTrail(clock);
        _reporter = Reporter = new ErrorReporter(info, queue, Breadcrumbs, _log, clock);
        GlobalErrorHandlers.Install(_reporter, _log);

        if (settings.CloudBaseUrl.Length > 0)
        {
            var uploader = new ReportUploader(queue, new HttpReportTransport(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, settings.CloudBaseUrl), _log, LeftToTheService);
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
