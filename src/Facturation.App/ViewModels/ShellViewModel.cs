using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;

namespace Facturation.App.ViewModels;

/// <summary>
/// The main window's brain. It decides which screen is showing: waiting for the service, a version problem, activation, first-run, sign-in, the
/// recovery code, home or the users list. It keeps no business rules: it asks the service and shows the answer.
/// </summary>
public sealed class ShellViewModel : ViewModelBase
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(2);

    private readonly IServiceClient _client;
    private readonly Action<Action> _post;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Func<SignInInfo, Task> _prepare;
    private readonly Action _quit;
    private readonly LastUser _lastUser;
    private ViewModelBase _content;
    private SignInInfo _user;
    private HashSet<string> _rights;
    private bool _stopped;
    private string _statusText;
    private string _backupText = string.Empty;
    private string _licenceText = string.Empty;
    private string _updateText = string.Empty;

    /// <summary>Creates the shell.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="post">Runs an action on the screen's thread. The real App passes the WPF dispatcher; tests leave it null (run at once).</param>
    /// <param name="delay">Waits between attempts to reach the service. Tests pass an instant one.</param>
    /// <param name="prepare">Run after each sign-in, before the first screen: the real App reads the shop's settings there.</param>
    /// <param name="quit">Closes the program, for an update.</param>
    /// <param name="lastUser">Remembers the name for the next sign-in; null leaves the box empty.</param>
    public ShellViewModel(IServiceClient client, Action<Action> post = null, Func<TimeSpan, Task> delay = null, Func<SignInInfo, Task> prepare = null, Action quit = null, LastUser lastUser = null)
    {
        _client = client;
        Backups = new BackupDesk(client);
        _post = post ?? (action => action());
        _delay = delay ?? Task.Delay;
        _prepare = prepare ?? (_ => Task.CompletedTask);
        _quit = quit ?? (() => { });
        _lastUser = lastUser;
        _content = new ConnectionWaitViewModel();
        _statusText = StatusFor(client.State);
        ShowHomeCommand = new AsyncRelayCommand(_ => ShowHomeAsync(), _ => IsSignedIn);
        ShowUsersCommand = new AsyncRelayCommand(_ => ShowUsersAsync(), _ => CanManageUsers);
        ShowProductsCommand = new AsyncRelayCommand(_ => ShowProductsAsync(), _ => IsSignedIn);
        ShowCustomersCommand = new AsyncRelayCommand(_ => ShowCustomersAsync(), _ => IsSignedIn);
        ShowSaleCommand = new AsyncRelayCommand(_ => ShowSaleAsync(), _ => IsSignedIn);
        ShowInvoicesCommand = new AsyncRelayCommand(_ => ShowInvoicesAsync(), _ => IsSignedIn);
        ShowCashCommand = new AsyncRelayCommand(_ => ShowCashAsync(), _ => IsSignedIn);
        ChangeSecretCommand = new AsyncRelayCommand(_ => ShowChangeSecretAsync(), _ => IsSignedIn);
        ShowLicenceCommand = new AsyncRelayCommand(_ => ShowLicenceAsync(), _ => CanManageUsers);
        ShowUpdateCommand = new AsyncRelayCommand(_ => ShowUpdateAsync(), _ => CanManageUsers);
        SignOutCommand = new AsyncRelayCommand(_ => SignOutAsync(), _ => IsSignedIn);
        client.StateChanged += () => _post(() => StatusText = StatusFor(client.State));
        client.SessionLost += code => _post(() => OnSessionLost(code));
    }

    /// <summary>The screen currently showing (the window picks the matching view).</summary>
    public ViewModelBase Content
    {
        get => _content;
        private set
        {
            if (Set(ref _content, value))
            {
                Raise(nameof(IsScreenOpen));
            }
        }
    }

    /// <summary>True while a working screen (sale, products, customers, ...) is open over the home page: the window then offers "Fermer".</summary>
    public bool IsScreenOpen => IsSignedIn && !(_content is HomeViewModel) && !(_content is RecoveryCodeViewModel);

    /// <summary>The connection state in words, for the status bar.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    /// <summary>Makes and restores backups through the service.</summary>
    internal BackupDesk Backups { get; }

    /// <summary>For the owner: a reminder that no backup was copied away from this PC lately. Empty when all is well.</summary>
    public string BackupText
    {
        get => _backupText;
        private set => Set(ref _backupText, value);
    }

    /// <summary>What to know about the licence, or empty when it is in order.</summary>
    public string LicenceText
    {
        get => _licenceText;
        private set => Set(ref _licenceText, value);
    }

    /// <summary>For the owner: that a new version waits, or empty.</summary>
    public string UpdateText
    {
        get => _updateText;
        private set => Set(ref _updateText, value);
    }

    /// <summary>True while someone is signed in.</summary>
    public bool IsSignedIn => _user != null;

    /// <summary>"name (role)" for the status bar, or empty.</summary>
    public string UserText => _user == null ? string.Empty : Texts.Format("Shell.SignedInAs", _user.Username, RoleNames.For(_user.Role));

    /// <summary>True for the owner, who gets the users menu. (The service enforces it too; this only decides what to show.)</summary>
    public bool CanManageUsers => _user != null && _user.Role == "Owner";

    /// <summary>True for somebody who may make backups.</summary>
    public bool CanBackUp => May(RightsCatalog.Backup);

    /// <summary>True for somebody who may read who did what.</summary>
    public bool CanSeeActivity => May(RightsCatalog.ActivityLog);

    /// <summary>True for somebody who may read and write Excel files.</summary>
    public bool CanUseExcel => May(RightsCatalog.Excel);

    /// <summary>True for somebody who may bring data in from Excel: not an inspector, who only takes copies.</summary>
    public bool CanImportExcel => CanUseExcel && !IsInspector;

    /// <summary>True for somebody who has something to do in the settings window.</summary>
    public bool CanSeeSettings => !IsInspector;

    private bool IsInspector => _user?.Role == RightsCatalog.InspectorRole;

    /// <summary>The "Accueil" menu button.</summary>
    public AsyncRelayCommand ShowHomeCommand { get; }

    /// <summary>The "Produits" menu button (every signed-in role).</summary>
    public AsyncRelayCommand ShowProductsCommand { get; }

    /// <summary>The "Clients" menu button (every signed-in role).</summary>
    public AsyncRelayCommand ShowCustomersCommand { get; }

    /// <summary>The "Vente" menu button (every signed-in role).</summary>
    public AsyncRelayCommand ShowSaleCommand { get; }

    /// <summary>The "Factures" menu button (every signed-in role).</summary>
    public AsyncRelayCommand ShowInvoicesCommand { get; }

    /// <summary>The "Caisse" menu button (every signed-in role; only a manager or the owner can open the drawer).</summary>
    public AsyncRelayCommand ShowCashCommand { get; }

    /// <summary>The "Utilisateurs" menu button.</summary>
    public AsyncRelayCommand ShowUsersCommand { get; }

    /// <summary>The "Changer mon mot de passe" menu line.</summary>
    public AsyncRelayCommand ChangeSecretCommand { get; }

    /// <summary>The "Licence" menu line (owner).</summary>
    public AsyncRelayCommand ShowLicenceCommand { get; }

    /// <summary>The "Mises à jour" menu line (owner).</summary>
    public AsyncRelayCommand ShowUpdateCommand { get; }

    /// <summary>The "Se déconnecter" button.</summary>
    public AsyncRelayCommand SignOutCommand { get; }

    /// <summary>Finds the service and shows the first screen. Keeps trying, calmly, while the service is not there.</summary>
    public async Task StartAsync()
    {
        while (!_stopped)
        {
            var hello = await _client.HelloAsync();
            if (hello.Ok)
            {
                if (hello.Value.ActivationNeeded)
                {
                    await ShowActivationAsync();
                }
                else if (hello.Value.FirstRunNeeded)
                {
                    Content = new FirstRunViewModel(_client, OnSignedInAsync, StartAsync);
                }
                else
                {
                    ShowSignIn(null);
                }

                return;
            }

            if (hello.ErrorCode == RpcErrors.ClientIncompatible)
            {
                var versions = hello.BodyAs<HelloInfo>();
                Content = new IncompatibleViewModel(RpcVersion.Current, versions?.MinimumClientVersion ?? RpcVersion.Current);
                return;
            }

            Content = new ConnectionProblemViewModel();
            await _delay(RetryEvery);
        }
    }

    /// <summary>Works the reminder out again.</summary>
    public async Task RefreshBackupReminderAsync() => BackupText = CanBackUp ? await Backups.ReminderAsync() : string.Empty;

    /// <summary>After a restore: nobody is signed in any more and the shop is another one, so the program starts from the beginning.</summary>
    public Task StartAgainAsync()
    {
        EndSession();
        return StartAsync();
    }

    /// <summary>Stops the retry loop (when the window closes).</summary>
    public void Stop() => _stopped = true;

    private async Task ShowActivationAsync()
    {
        var activation = new ActivationViewModel(_client, StartAsync);
        Content = activation;
        await activation.LoadAsync();
    }

    private void ShowSignIn(string message) => ShowSignIn(message, null);

    private void ShowSignIn(string message, string username)
    {
        var screen = new SignInViewModel(_client, OnSignedInAsync, message, ShowForgottenSecret, username ?? _lastUser?.Read());
        Content = screen;
        _ = screen.LoadNamesAsync(); // the screen is usable at once; the list fills a moment later
    }

    private void ShowForgottenSecret() => Content = new ForgottenSecretViewModel(_client, ShowSignIn);

    private async Task OnSignedInAsync(SignInInfo info)
    {
        if (info.MustChangeSecret)
        {
            // Nobody counts as signed in yet: the service refuses everything but this change.
            Content = new ChangeSecretViewModel(_client, isForced: true, () => OnSecretChosenAsync(info), LeaveSecretAsync);
            return;
        }

        _user = info;
        _rights = Access.Of(info);
        if (!IsInspector)
        {
            _lastUser?.Keep(info.Username); // the inspector is a guest: the next sign-in is somebody of the shop
        }

        RaiseUserChanged();
        await _prepare(info);
        await RefreshBackupReminderAsync();
        var isUpdateUrgent = await RefreshServerNotesAsync();
        if (info.RecoveryCodePending)
        {
            await ShowRecoveryCodeAsync();
            return;
        }

        if (isUpdateUrgent)
        {
            await ShowUpdateAsync(); // shown at every sign-in until it is installed; it can be closed
            return;
        }

        await ShowHomeAsync();
    }

    private Task OnSecretChosenAsync(SignInInfo info)
    {
        info.MustChangeSecret = false;
        return OnSignedInAsync(info);
    }

    private async Task LeaveSecretAsync(string message)
    {
        await _client.SignOutAsync();
        EndSession();
        ShowSignIn(message);
    }

    private Task ShowChangeSecretAsync()
    {
        Content = new ChangeSecretViewModel(_client, isForced: false, ShowHomeAsync, message => message == null ? ShowHomeAsync() : LeaveSecretAsync(message));
        return Task.CompletedTask;
    }

    private async Task ShowRecoveryCodeAsync()
    {
        var recovery = new RecoveryCodeViewModel(_client, ShowHomeAsync);
        Content = recovery;
        await recovery.LoadAsync();
    }

    private bool May(string right) => _user != null && _rights.Contains(right);

    private async Task ShowHomeAsync()
    {
        Content = new HomeViewModel(_user.Username, _user.Role, BuildMenu());
        await RefreshServerNotesAsync();
    }

    /// <summary>Reads what the licence allows and whether an update waits.</summary>
    /// <returns>True when the update must not be put off for long.</returns>
    private async Task<bool> RefreshServerNotesAsync()
    {
        var licence = await _client.GetLicenceAsync();
        if (licence.Ok)
        {
            LicenceText = LicenceTexts.Note(licence.Value, CanManageUsers);
            Access.SaleRefusal = LicenceTexts.SaleRefusal(licence.Value);
        }

        var update = CanManageUsers ? await _client.GetUpdateAsync() : null;
        var isWaiting = update is { Ok: true } && update.Value.NewVersion != null;
        UpdateText = isWaiting ? Texts.Format("Update.Note", update.Value.NewVersion) : string.Empty;
        return isWaiting && update.Value.IsMandatory;
    }

    /// <summary>
    /// The home menu, with only what this person may open. A line without a command is not built yet and shows greyed out.
    /// </summary>
    private IReadOnlyList<NavGroup> BuildMenu() => WholeMenu()
        .Select(g => g.Only(e => e.Right == null ? e.Command != ShowUsersCommand || CanManageUsers : May(e.Right)))
        .Where(g => g.Entries.Count > 0)
        .ToList();

    private List<NavGroup> WholeMenu() => new()
    {
        new NavGroup("Menu.Sales", "#1E6FF0", new[]
        {
            new NavEntry("Nav.Sale", "Nav.Sale", null, "NewSale", RightsCatalog.Sell),
            new NavEntry("Menu.SalesHistory", "Nav.Invoices", null, "SalesHistory", RightsCatalog.SalesHistory),
            new NavEntry("Menu.CustomerReturns", "Nav.CustomerReturns", null, "ReturnChoice", RightsCatalog.CustomerReturns),
        }),
        new NavGroup("Menu.Purchases", "#FFB400", new[]
        {
            new NavEntry("Menu.NewPurchase", "Nav.NewPurchase", null, "NewPurchase", RightsCatalog.Buy),
            new NavEntry("Menu.PurchaseHistory", "Nav.PurchaseHistory", null, "PurchaseHistory", RightsCatalog.PurchaseHistory),
            new NavEntry("Menu.SupplierReturns", "Nav.SupplierReturns", null, "SupplierReturns", RightsCatalog.SupplierReturns),
        }),
        new NavGroup("Menu.Stock", "#1E9E00", new[]
        {
            new NavEntry("Menu.StockGlobal", "Nav.StockGlobal", null, "StockGlobal", RightsCatalog.Stock),
            new NavEntry("Menu.StockMovements", "Nav.StockMovements", null, "StockMovements", RightsCatalog.StockMovements),
            new NavEntry("Menu.StockCount", "Nav.StockCount", null, "StockCount", RightsCatalog.StockCount),
        }),
        new NavGroup("Menu.Records", "#C000B0", new[]
        {
            new NavEntry("Menu.Articles", "Nav.Products", null, "Articles", RightsCatalog.Articles),
            new NavEntry("Menu.PriceList", "Nav.PriceList", null, "PriceList", RightsCatalog.PriceList),
            new NavEntry("Menu.Suppliers", "Nav.Suppliers", null, "Suppliers", RightsCatalog.Suppliers),
            new NavEntry("Nav.Customers", "Nav.Customers", null, "Clients", RightsCatalog.Clients),
            new NavEntry("Menu.Payments", "Nav.Payments", null, "Payments", RightsCatalog.Payments),
            new NavEntry("Nav.Cash", "Nav.Cash", null, "Till", RightsCatalog.Till),
            new NavEntry("Menu.Expenses", "Nav.Expenses", null, "Expenses", RightsCatalog.Expenses),
            new NavEntry("Menu.Orders", "Nav.Orders", null, "Orders", RightsCatalog.Orders),
            new NavEntry("Menu.Quotes", "Nav.Quotes", null, "Quotes", RightsCatalog.Quotes),
            new NavEntry("Menu.Bank", "Nav.Bank", null, "Bank", RightsCatalog.Bank),
            new NavEntry("Menu.Overview", "Nav.Overview", null, "Overview", RightsCatalog.Overview),
            new NavEntry("Nav.Users", "Nav.Users", ShowUsersCommand),
        }),
        new NavGroup("Menu.Exit", "#E5484D", new[]
        {
            new NavEntry("Nav.SignOut", "Nav.SignOut", SignOutCommand),
        }),
    };

    private async Task ShowLicenceAsync()
    {
        var licence = new LicenceViewModel(_client, RefreshServerNotesAsync);
        Content = licence;
        await licence.LoadAsync();
    }

    private async Task ShowUpdateAsync()
    {
        var update = new UpdateViewModel(_client, _delay, _quit);
        Content = update;
        await update.LoadAsync();
    }

    private async Task ShowUsersAsync()
    {
        var users = new UsersViewModel(_client, _user.UserId, ShowRecoveryCodeAsync);
        Content = users;
        await users.LoadAsync();
    }

    private async Task ShowProductsAsync()
    {
        var products = new ProductsViewModel(_client, _user.Role);
        Content = products;
        await products.LoadAsync();
    }

    private async Task ShowCustomersAsync()
    {
        var customers = new CustomersViewModel(_client, _user.Role);
        Content = customers;
        await customers.LoadAsync();
    }

    private async Task ShowSaleAsync()
    {
        var sale = new SaleViewModel(_client);
        Content = sale;
        await sale.LoadAsync();
    }

    private async Task ShowInvoicesAsync()
    {
        var invoices = new InvoicesViewModel(_client);
        Content = invoices;
        await invoices.LoadAsync();
    }

    private async Task ShowCashAsync()
    {
        var cash = new CashSessionViewModel(_client, _user.Role);
        Content = cash;
        await cash.LoadAsync();
    }

    private async Task SignOutAsync()
    {
        await _client.SignOutAsync();
        EndSession();
        ShowSignIn(null);
    }

    private void OnSessionLost(string code)
    {
        if (_user == null)
        {
            return;
        }

        EndSession();
        ShowSignIn(ErrorTexts.For(code));
    }

    private void EndSession()
    {
        _user = null;
        BackupText = string.Empty;
        LicenceText = string.Empty;
        UpdateText = string.Empty;
        Access.SaleRefusal = null;
        RaiseUserChanged();
    }

    private void RaiseUserChanged()
    {
        Raise(nameof(IsSignedIn));
        Raise(nameof(UserText));
        Raise(nameof(CanManageUsers));
        Raise(nameof(CanBackUp));
        Raise(nameof(CanSeeActivity));
        Raise(nameof(CanUseExcel));
        Raise(nameof(CanImportExcel));
        Raise(nameof(CanSeeSettings));
        Raise(nameof(IsScreenOpen));
        ShowHomeCommand.Refresh();
        ShowUsersCommand.Refresh();
        ShowProductsCommand.Refresh();
        ShowCustomersCommand.Refresh();
        ShowSaleCommand.Refresh();
        ShowInvoicesCommand.Refresh();
        ShowCashCommand.Refresh();
        ChangeSecretCommand.Refresh();
        ShowLicenceCommand.Refresh();
        ShowUpdateCommand.Refresh();
        SignOutCommand.Refresh();
    }

    private static string StatusFor(ConnectionState state) => Texts.Get("Status." + state);
}

/// <summary>The very first screen, shown for an instant while the App asks the service for its greeting.</summary>
public sealed class ConnectionWaitViewModel : ViewModelBase
{
    /// <summary>"Connexion au service Facturation…".</summary>
    public string Text => Texts.Get("Connect.Waiting");
}
