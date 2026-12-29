using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

public class ShellViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private ShellViewModel NewShell() => new(_client, delay: _ => Task.CompletedTask);

    private static ClientResult<HelloInfo> Hello(bool firstRun) =>
        ClientResult<HelloInfo>.Success(new HelloInfo { RpcVersion = 1, MinimumClientVersion = 1, FirstRunNeeded = firstRun });

    private static ClientResult<SignInInfo> SignedIn(string name, string role, bool recoveryPending = false) =>
        ClientResult<SignInInfo>.Success(new SignInInfo { Token = "t", UserId = "u-" + name, Username = name, Role = role, RecoveryCodePending = recoveryPending });

    [Fact]
    public async Task A_normal_start_shows_the_sign_in_screen()
    {
        var shell = NewShell();
        Assert.IsType<ConnectionWaitViewModel>(shell.Content);

        await shell.StartAsync();

        Assert.IsType<SignInViewModel>(shell.Content);
        Assert.False(shell.IsSignedIn);
    }

    [Fact]
    public async Task A_new_installation_shows_first_run()
    {
        _client.DefaultHello = Hello(firstRun: true);
        var shell = NewShell();
        await shell.StartAsync();
        Assert.IsType<FirstRunViewModel>(shell.Content);
    }

    [Fact]
    public async Task A_new_installation_is_activated_before_anything_else()
    {
        _client.Hellos.Enqueue(ClientResult<HelloInfo>.Success(new HelloInfo { RpcVersion = 1, MinimumClientVersion = 1, FirstRunNeeded = true, ActivationNeeded = true }));
        _client.DefaultHello = Hello(firstRun: true);
        _client.LicenceResult = ClientResult<LicenceInfo>.Success(new LicenceInfo { Phase = "Trial", Block = "None", ServerAddress = "https://cloud.test" });
        _client.LicenceActionResult = ClientResult<LicenceInfo>.Failure(LicenceErrors.KeyInvalid);
        var shell = NewShell();
        await shell.StartAsync();

        var screen = Assert.IsType<ActivationViewModel>(shell.Content);
        screen.Licence.Key = "a key";
        await screen.Licence.ActivateCommand.ExecuteAsync();
        Assert.Same(screen, shell.Content);
        Assert.NotNull(screen.Licence.Message);

        _client.LicenceActionResult = ClientResult<LicenceInfo>.Success(new LicenceInfo { Phase = "Active", Block = "None", IsActivated = true, ServerAddress = "https://cloud.test" });
        await screen.Licence.ActivateCommand.ExecuteAsync();
        Assert.IsType<FirstRunViewModel>(shell.Content);
    }

    [Fact]
    public async Task While_the_service_is_not_there_the_shell_waits_and_retries_by_itself_then_continues()
    {
        _client.Hellos.Enqueue(ClientResult<HelloInfo>.Failure(ClientErrors.ServiceUnreachable));
        _client.Hellos.Enqueue(ClientResult<HelloInfo>.Failure(ClientErrors.ServiceUnreachable));
        ViewModelBase seenWhileWaiting = null;
        var shell = new ShellViewModel(_client, delay: _ => Task.CompletedTask);
        shell.PropertyChanged += (_, e) => seenWhileWaiting ??= shell.Content as ConnectionProblemViewModel;

        await shell.StartAsync();

        Assert.Equal(3, _client.HelloCalls);
        Assert.NotNull(seenWhileWaiting);
        Assert.IsType<SignInViewModel>(shell.Content);
    }

    [Fact]
    public async Task Stopping_ends_the_retry_loop()
    {
        _client.DefaultHello = ClientResult<HelloInfo>.Failure(ClientErrors.ServiceUnreachable);
        ShellViewModel shell = null;
        shell = new ShellViewModel(_client, delay: _ =>
        {
            shell.Stop();
            return Task.CompletedTask;
        });

        await shell.StartAsync();

        Assert.Equal(1, _client.HelloCalls);
        Assert.IsType<ConnectionProblemViewModel>(shell.Content);
    }

    [Fact]
    public async Task E63_E128_an_incompatible_version_shows_the_update_screen_with_both_versions_and_does_not_retry()
    {
        _client.DefaultHello = ClientResult<HelloInfo>.Failure(RpcErrors.ClientIncompatible, rawBody: "{\"RpcVersion\":7,\"MinimumClientVersion\":7}");
        var shell = NewShell();

        await shell.StartAsync();

        var screen = Assert.IsType<IncompatibleViewModel>(shell.Content);
        Assert.Contains("7", screen.Body);
        Assert.Contains(RpcVersion.Current.ToString(), screen.Body);
        Assert.Equal(1, _client.HelloCalls);
    }

    [Fact]
    public async Task Signing_in_as_a_cashier_shows_home_without_the_users_menu()
    {
        _client.SignInResult = SignedIn("amine", "Cashier");
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "amine";
        signIn.Secret = "4829";

        await signIn.SignInCommand.ExecuteAsync();

        var home = Assert.IsType<HomeViewModel>(shell.Content);
        Assert.Contains("amine", home.Welcome);
        Assert.Contains("Caissier", home.RoleLine);
        Assert.True(shell.IsSignedIn);
        Assert.False(shell.CanManageUsers);
        Assert.False(shell.ShowUsersCommand.CanExecute(null));
        Assert.Equal("amine (Caissier)", shell.UserText);
    }

    [Fact]
    public async Task The_owner_gets_the_users_menu_and_can_open_it()
    {
        _client.SignInResult = SignedIn("boss", "Owner");
        _client.UsersResult = ClientResult<UsersInfo>.Success(new UsersInfo { Users = { new UserSummary { Id = "u-boss", Username = "boss", Role = "Owner", Active = true } } });
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "owner-password-1";
        await signIn.SignInCommand.ExecuteAsync();

        Assert.True(shell.CanManageUsers);
        await shell.ShowUsersCommand.ExecuteAsync();

        var users = Assert.IsType<UsersViewModel>(shell.Content);
        Assert.Single(users.Users);
        await shell.ShowHomeCommand.ExecuteAsync();
        Assert.IsType<HomeViewModel>(shell.Content);
    }

    [Fact]
    public async Task The_home_menu_lists_every_planned_screen_and_greys_out_the_ones_not_built()
    {
        _client.SignInResult = SignedIn("boss", "Owner");
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "owner-password-1";
        await signIn.SignInCommand.ExecuteAsync();

        var home = Assert.IsType<HomeViewModel>(shell.Content);
        var entries = home.Groups.SelectMany(g => g.Entries).ToList();

        Assert.Equal(5, home.Groups.Count);
        Assert.Contains(entries, e => e.AutomationId == "Nav.Sale" && e.IsBuilt && e.Hint == null);
        Assert.Contains(entries, e => e.AutomationId == "Nav.NewPurchase" && e.IsBuilt && e.Hint == null);
        Assert.All(entries, e => Assert.True(e.IsBuilt, e.AutomationId));
        Assert.NotNull(new NavEntry("Menu.Bank", "Nav.Example", null).Hint);
        Assert.Equal(entries.Count, entries.Select(e => e.AutomationId).Distinct().Count());
        Assert.StartsWith("Jeudi", new HomeViewModel("a", "Owner", null, () => new System.DateTime(2026, 12, 24, 9, 5, 0)).ClockText);
        Assert.Equal("Jeudi 24/12/2026 09:05", new HomeViewModel("a", "Owner", null, () => new System.DateTime(2026, 12, 24, 9, 5, 0)).ClockText);
    }

    [Fact]
    public async Task Fermer_is_offered_only_while_a_working_screen_is_open_over_the_home_page()
    {
        _client.SignInResult = SignedIn("boss", "Owner");
        var shell = NewShell();
        await shell.StartAsync();
        Assert.False(shell.IsScreenOpen);
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "owner-password-1";
        await signIn.SignInCommand.ExecuteAsync();
        Assert.False(shell.IsScreenOpen);

        await shell.ShowProductsCommand.ExecuteAsync();
        Assert.True(shell.IsScreenOpen);

        await shell.ShowHomeCommand.ExecuteAsync();
        Assert.False(shell.IsScreenOpen);
    }

    [Fact]
    public async Task An_owner_with_an_unconfirmed_recovery_code_sees_it_before_anything_else_and_cannot_skip_it()
    {
        _client.SignInResult = SignedIn("boss", "Owner", recoveryPending: true);
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "x";
        await signIn.SignInCommand.ExecuteAsync();

        var recovery = Assert.IsType<RecoveryCodeViewModel>(shell.Content);
        Assert.Equal("AAAA-BBBB", recovery.Code);
        Assert.False(recovery.ContinueCommand.CanExecute(null));

        recovery.Confirmed = true;
        Assert.True(recovery.ContinueCommand.CanExecute(null));
        await recovery.ContinueCommand.ExecuteAsync();

        Assert.Equal(1, _client.ConfirmCalls);
        Assert.IsType<HomeViewModel>(shell.Content);
        Assert.Equal(string.Empty, recovery.Code);
    }

    [Fact]
    public async Task Signing_out_returns_to_sign_in_and_forgets_the_user()
    {
        _client.SignInResult = SignedIn("boss", "Owner");
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "x";
        await signIn.SignInCommand.ExecuteAsync();

        await shell.SignOutCommand.ExecuteAsync();

        Assert.Equal(1, _client.SignOutCalls);
        Assert.IsType<SignInViewModel>(shell.Content);
        Assert.False(shell.IsSignedIn);
        Assert.Equal(string.Empty, shell.UserText);
        Assert.False(shell.SignOutCommand.CanExecute(null));
    }

    [Fact]
    public async Task When_the_service_ends_the_session_the_person_is_taken_back_to_sign_in_with_the_reason()
    {
        _client.SignInResult = SignedIn("boss", "Owner");
        var shell = NewShell();
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "boss";
        signIn.Secret = "x";
        await signIn.SignInCommand.ExecuteAsync();

        _client.RaiseSessionLost(RpcErrors.SessionExpired);

        var again = Assert.IsType<SignInViewModel>(shell.Content);
        Assert.Contains("inactivité", again.Message);
        Assert.False(shell.IsSignedIn);
    }

    [Fact]
    public async Task The_status_bar_follows_the_connection_state_in_french()
    {
        var shell = NewShell();
        _client.ChangeState(ConnectionState.Disconnected);
        Assert.Equal("Service injoignable", shell.StatusText);
        _client.ChangeState(ConnectionState.OutcomeUnknown);
        Assert.Contains("Résultat inconnu", shell.StatusText);
        _client.ChangeState(ConnectionState.Connected);
        Assert.Equal("Connecté au service", shell.StatusText);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task First_run_finishes_by_signing_the_owner_in_and_showing_the_recovery_code()
    {
        _client.DefaultHello = Hello(firstRun: true);
        _client.SignInResult = SignedIn("boss", "Owner", recoveryPending: true);
        var shell = NewShell();
        await shell.StartAsync();
        var firstRun = (FirstRunViewModel)shell.Content;
        firstRun.ShopName = "Epicerie";
        firstRun.OwnerUsername = "boss";
        firstRun.Password = "a-good-password";
        firstRun.PasswordConfirm = "a-good-password";

        await firstRun.CreateCommand.ExecuteAsync();

        Assert.Equal(("boss", "a-good-password", "Epicerie"), _client.FirstRunArgs.Value);
        Assert.IsType<RecoveryCodeViewModel>(shell.Content);
    }

    [Fact]
    public async Task The_menu_opens_the_sale_invoices_and_cash_screens_for_every_role_only_once_signed_in()
    {
        var shell = NewShell();
        await shell.StartAsync();
        Assert.False(shell.ShowSaleCommand.CanExecute(null));
        Assert.False(shell.ShowInvoicesCommand.CanExecute(null));
        Assert.False(shell.ShowCashCommand.CanExecute(null));

        _client.SignInResult = SignedIn("amine", "Cashier");
        var signIn = (SignInViewModel)shell.Content;
        signIn.Username = "amine";
        signIn.Secret = "4829";
        await signIn.SignInCommand.ExecuteAsync();

        await shell.ShowSaleCommand.ExecuteAsync(null);
        Assert.IsType<SaleViewModel>(shell.Content);
        await shell.ShowInvoicesCommand.ExecuteAsync(null);
        Assert.IsType<InvoicesViewModel>(shell.Content);
        await shell.ShowCashCommand.ExecuteAsync(null);
        var cash = Assert.IsType<CashSessionViewModel>(shell.Content);
        Assert.False(cash.CanOpen);
    }
}
