using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>
/// The main window's brain. It decides which screen is showing: waiting for the service, a version problem, first-run, sign-in, the
/// recovery code, home or the users list. It keeps no business rules: it asks the service and shows the answer.
/// </summary>
public sealed class ShellViewModel : ViewModelBase
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(2);

    private readonly IServiceClient _client;
    private readonly Action<Action> _post;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Func<SignInInfo, Task> _prepare;
    private ViewModelBase _content;
    private SignInInfo _user;
    private bool _stopped;
    private string _statusText;
    private string _backupText = string.Empty;

    /// <summary>Creates the shell.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="post">Runs an action on the screen's thread. The real App passes the WPF dispatcher; tests leave it null (run at once).</param>
    /// <param name="delay">Waits between attempts to reach the service. Tests pass an instant one.</param>
    /// <param name="prepare">Run after each sign-in, before the first screen: the real App reads the shop's settings there.</param>
    public ShellViewModel(IServiceClient client, Action<Action> post = null, Func<TimeSpan, Task> delay = null, Func<SignInInfo, Task> prepare = null)
    {
        _client = client;
        Backups = new BackupDesk(client);
        _post = post ?? (action => action());
        _delay = delay ?? Task.Delay;
        _prepare = prepare ?? (_ => Task.CompletedTask);
        _content = new ConnectionWaitViewModel();
        _statusText = StatusFor(client.State);
        ShowHomeCommand = new AsyncRelayCommand(_ => ShowHomeAsync(), _ => IsSignedIn);
        ShowUsersCommand = new AsyncRelayCommand(_ => ShowUsersAsync(), _ => CanManageUsers);
        ShowProductsCommand = new AsyncRelayCommand(_ => ShowProductsAsync(), _ => IsSignedIn);
        ShowCustomersCommand = new AsyncRelayCommand(_ => ShowCustomersAsync(), _ => IsSignedIn);
        ShowSaleCommand = new AsyncRelayCommand(_ => ShowSaleAsync(), _ => IsSignedIn);
        ShowInvoicesCommand = new AsyncRelayCommand(_ => ShowInvoicesAsync(), _ => IsSignedIn);
        ShowCashCommand = new AsyncRelayCommand(_ => ShowCashAsync(), _ => IsSignedIn);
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

    /// <summary>True while someone is signed in.</summary>
    public bool IsSignedIn => _user != null;

    /// <summary>"name (role)" for the status bar, or empty.</summary>
    public string UserText => _user == null ? string.Empty : Texts.Format("Shell.SignedInAs", _user.Username, RoleNames.For(_user.Role));

    /// <summary>True for the owner, who gets the users menu. (The service enforces it too; this only decides what to show.)</summary>
    public bool CanManageUsers => _user != null && _user.Role == "Owner";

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
                if (hello.Value.FirstRunNeeded)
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
    public async Task RefreshBackupReminderAsync() => BackupText = CanManageUsers ? await Backups.ReminderAsync() : string.Empty;

    /// <summary>After a restore: nobody is signed in any more and the shop is another one, so the program starts from the beginning.</summary>
    public Task StartAgainAsync()
    {
        EndSession();
        return StartAsync();
    }

    /// <summary>Stops the retry loop (when the window closes).</summary>
    public void Stop() => _stopped = true;

    private void ShowSignIn(string message) => Content = new SignInViewModel(_client, OnSignedInAsync, message);

    private async Task OnSignedInAsync(SignInInfo info)
    {
        _user = info;
        RaiseUserChanged();
        await _prepare(info);
        await RefreshBackupReminderAsync();
        if (info.RecoveryCodePending)
        {
            var recovery = new RecoveryCodeViewModel(_client, ShowHomeAsync);
            Content = recovery;
            await recovery.LoadAsync();
            return;
        }

        await ShowHomeAsync();
    }

    private Task ShowHomeAsync()
    {
        Content = new HomeViewModel(_user.Username, _user.Role, BuildMenu());
        return Task.CompletedTask;
    }

    /// <summary>
    /// The home menu. Every screen the owner plans is listed; one without a command is not built yet and shows greyed out.
    /// </summary>
    private IReadOnlyList<NavGroup> BuildMenu() => new List<NavGroup>
    {
        new NavGroup("Menu.Sales", "#1E6FF0", new[]
        {
            new NavEntry("Nav.Sale", "Nav.Sale", null, "NewSale"),
            new NavEntry("Menu.SalesHistory", "Nav.Invoices", null, "SalesHistory"),
            new NavEntry("Menu.CustomerReturns", "Nav.CustomerReturns", null, "ReturnChoice"),
        }),
        new NavGroup("Menu.Purchases", "#FFB400", new[]
        {
            new NavEntry("Menu.NewPurchase", "Nav.NewPurchase", null, "NewPurchase"),
            new NavEntry("Menu.PurchaseHistory", "Nav.PurchaseHistory", null, "PurchaseHistory"),
            new NavEntry("Menu.SupplierReturns", "Nav.SupplierReturns", null, "SupplierReturns"),
        }),
        new NavGroup("Menu.Stock", "#1E9E00", new[]
        {
            new NavEntry("Menu.StockGlobal", "Nav.StockGlobal", null, "StockGlobal"),
            new NavEntry("Menu.StockMovements", "Nav.StockMovements", null, "StockMovements"),
            new NavEntry("Menu.StockCount", "Nav.StockCount", null, "StockCount"),
        }),
        new NavGroup("Menu.Records", "#C000B0", new[]
        {
            new NavEntry("Menu.Articles", "Nav.Products", null, "Articles"),
            new NavEntry("Menu.PriceList", "Nav.PriceList", null, "PriceList"),
            new NavEntry("Menu.Suppliers", "Nav.Suppliers", null, "Suppliers"),
            new NavEntry("Nav.Customers", "Nav.Customers", null, "Clients"),
            new NavEntry("Menu.Payments", "Nav.Payments", null, "Payments"),
            new NavEntry("Nav.Cash", "Nav.Cash", null, "Till"),
            new NavEntry("Menu.Expenses", "Nav.Expenses", null, "Expenses"),
            new NavEntry("Menu.Orders", "Nav.Orders", null, "Orders"),
            new NavEntry("Menu.Quotes", "Nav.Quotes", null, "Quotes"),
            new NavEntry("Menu.Bank", "Nav.Bank", null, "Bank"),
            new NavEntry("Nav.Users", "Nav.Users", ShowUsersCommand),
        }),
        new NavGroup("Menu.Exit", "#E5484D", new[]
        {
            new NavEntry("Nav.SignOut", "Nav.SignOut", SignOutCommand),
        }),
    };

    private async Task ShowUsersAsync()
    {
        var users = new UsersViewModel(_client, _user.UserId);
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
        RaiseUserChanged();
    }

    private void RaiseUserChanged()
    {
        Raise(nameof(IsSignedIn));
        Raise(nameof(UserText));
        Raise(nameof(CanManageUsers));
        Raise(nameof(IsScreenOpen));
        ShowHomeCommand.Refresh();
        ShowUsersCommand.Refresh();
        ShowProductsCommand.Refresh();
        ShowCustomersCommand.Refresh();
        ShowSaleCommand.Refresh();
        ShowInvoicesCommand.Refresh();
        ShowCashCommand.Refresh();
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
