using System;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

public class SignInViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private SignInViewModel New(Func<SignInInfo, Task> next = null) => new(_client, next ?? (_ => Task.CompletedTask));

    [Fact]
    public void The_button_needs_both_a_name_and_a_secret()
    {
        var vm = New();
        Assert.False(vm.SignInCommand.CanExecute(null));
        vm.Username = "boss";
        Assert.False(vm.SignInCommand.CanExecute(null));
        vm.Secret = "x";
        Assert.True(vm.SignInCommand.CanExecute(null));
        vm.Username = "   ";
        Assert.False(vm.SignInCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("invalid_credentials", 0, "incorrect")]
    [InlineData("account_disabled", 0, "désactivé")]
    [InlineData("account_locked", 7, "7 minute")]
    [InlineData("client_incompatible", 0, "Mettez-la à jour")]
    [InlineData("service_unreachable", 0, "Rien n'a été modifié")]
    [InlineData("some_future_code", 0, "erreur est survenue")]
    public async Task Each_failure_shows_its_own_french_message_and_empties_the_secret(string code, int minutes, string expected)
    {
        _client.SignInResult = ClientResult<SignInInfo>.Failure(code, minutes);
        var cleared = 0;
        var vm = New();
        vm.ClearSecretRequested += () => cleared++;
        vm.Username = "boss";
        vm.Secret = "typed-secret";

        await vm.SignInCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.Equal(string.Empty, vm.Secret);
        Assert.Equal(1, cleared);
        Assert.DoesNotContain(code, vm.Message); // the person never sees a code
    }

    [Fact]
    public async Task The_button_is_off_while_a_request_runs_so_a_double_click_sends_once()
    {
        _client.HoldSignIn = new TaskCompletionSource<bool>();
        var vm = New();
        vm.Username = "boss";
        vm.Secret = "x";

        var first = vm.SignInCommand.ExecuteAsync();
        Assert.False(vm.SignInCommand.CanExecute(null));
        await vm.SignInCommand.ExecuteAsync(); // the second click does nothing
        _client.HoldSignIn.SetResult(true);
        await first;

        Assert.Equal(1, _client.SignInCalls);
    }

    [Fact]
    public async Task The_name_is_trimmed_and_the_secret_is_sent_exactly_as_typed()
    {
        var vm = New();
        vm.Username = "  boss ";
        vm.Secret = " pass word ";
        await vm.SignInCommand.ExecuteAsync();
        Assert.Equal("boss/ pass word ", _client.SignInAttempts.Single());
    }

    [Fact]
    public async Task The_names_of_the_users_are_offered_and_the_one_filled_in_stays()
    {
        _client.SignInNamesResult = ClientResult<SignInNamesInfo>.Success(new SignInNamesInfo { Names = { "amel", "boss" } });
        var vm = new SignInViewModel(_client, _ => Task.CompletedTask, username: "boss");

        await vm.LoadNamesAsync();
        await vm.LoadNamesAsync();

        Assert.Equal(new[] { "amel", "boss" }, vm.Names);
        Assert.Equal("boss", vm.Username);
    }

    [Fact]
    public void A_first_message_such_as_session_expired_is_shown()
    {
        var vm = new SignInViewModel(_client, _ => Task.CompletedTask, "hello");
        Assert.Equal("hello", vm.Message);
    }
}

public class FirstRunViewModelTests
{
    private readonly FakeServiceClient _client = new();
    private SignInInfo _signedIn;
    private int _alreadySetUp;

    private FirstRunViewModel New() => new(_client, info => { _signedIn = info; return Task.CompletedTask; }, () => { _alreadySetUp++; return Task.CompletedTask; })
    {
        ShopName = "Epicerie",
        OwnerUsername = "boss",
        Password = "a-good-password",
        PasswordConfirm = "a-good-password",
    };

    [Fact]
    public async Task Mismatching_passwords_are_caught_on_the_screen_and_nothing_is_sent()
    {
        var vm = New();
        vm.PasswordConfirm = "different";

        await vm.CreateCommand.ExecuteAsync();

        Assert.Contains("pas identiques", vm.Message);
        Assert.Null(_client.FirstRunArgs);
    }

    [Theory]
    [InlineData("shop_name_required", "nom du commerce")]
    [InlineData("invalid_username", "3 à 32")]
    [InlineData("password_too_short", "8 caractères")]
    public async Task The_service_s_validation_codes_become_french_sentences(string code, string expected)
    {
        _client.FirstRunResult = ClientResult.Failure(code);
        var vm = New();

        await vm.CreateCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.Equal(0, _client.SignInCalls);
        Assert.Null(_signedIn);
    }

    [Fact]
    public async Task Success_signs_the_owner_in_and_wipes_the_typed_passwords()
    {
        var vm = New();
        var cleared = 0;
        vm.ClearSecretsRequested += () => cleared++;

        await vm.CreateCommand.ExecuteAsync();

        Assert.Equal("boss/a-good-password", _client.SignInAttempts.Single());
        Assert.True(_client.FirstRunIsSmallShop); // the first choice on the screen
        Assert.NotNull(_signedIn);
        Assert.Equal(string.Empty, vm.Password);
        Assert.Equal(string.Empty, vm.PasswordConfirm);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public async Task If_the_shop_already_exists_the_screen_hands_back_to_the_normal_start()
    {
        _client.FirstRunResult = ClientResult.Failure("already_set_up");
        var vm = New();
        await vm.CreateCommand.ExecuteAsync();
        Assert.Equal(1, _alreadySetUp);
        Assert.Null(_signedIn);
    }

    [Fact]
    public void The_button_needs_the_basic_fields()
    {
        var vm = new FirstRunViewModel(_client, _ => Task.CompletedTask, () => Task.CompletedTask);
        Assert.False(vm.CreateCommand.CanExecute(null));
        vm.ShopName = "a";
        vm.OwnerUsername = "b";
        vm.Password = "c";
        Assert.True(vm.CreateCommand.CanExecute(null));
    }
}

public class RecoveryCodeViewModelTests
{
    private readonly FakeServiceClient _client = new();

    [Fact]
    public async Task Continue_stays_off_until_the_code_is_loaded_and_the_tick_box_is_ticked()
    {
        var vm = new RecoveryCodeViewModel(_client, () => Task.CompletedTask);
        vm.Confirmed = true;
        Assert.False(vm.ContinueCommand.CanExecute(null)); // nothing loaded yet
        await vm.LoadAsync();
        Assert.True(vm.ContinueCommand.CanExecute(null));
        vm.Confirmed = false;
        Assert.False(vm.ContinueCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_failed_confirmation_keeps_the_screen_and_the_code_so_the_owner_can_try_again()
    {
        var done = 0;
        var vm = new RecoveryCodeViewModel(_client, () => { done++; return Task.CompletedTask; });
        await vm.LoadAsync();
        vm.Confirmed = true;
        _client.ConfirmResult = ClientResult.Failure(ClientErrors.ServiceUnreachable);

        await vm.ContinueCommand.ExecuteAsync();

        Assert.Equal(0, done);
        Assert.Equal("AAAA-BBBB", vm.Code);
        Assert.NotNull(vm.Message);
    }

    [Fact]
    public async Task If_nothing_is_pending_any_more_the_screen_just_moves_on()
    {
        var done = 0;
        _client.RecoveryResult = ClientResult<RecoveryCodeInfo>.Failure("no_recovery_code_pending");
        var vm = new RecoveryCodeViewModel(_client, () => { done++; return Task.CompletedTask; });
        await vm.LoadAsync();
        Assert.Equal(1, done);
    }
}

public class UsersViewModelTests
{
    private readonly FakeServiceClient _client = new();

    private UsersViewModel New()
    {
        _client.UsersResult = ClientResult<UsersInfo>.Success(new UsersInfo
        {
            Users =
            {
                new UserSummary { Id = "u-boss", Username = "boss", Role = "Owner", Active = true },
                new UserSummary { Id = "u-1", Username = "amine", Role = "Cashier", Active = true },
                new UserSummary { Id = "u-2", Username = "old", Role = "Cashier", Active = false },
            },
        });
        return new UsersViewModel(_client, "u-boss");
    }

    [Fact]
    public async Task The_list_shows_roles_and_status_in_french_and_protects_the_signed_in_owner()
    {
        var vm = New();
        await vm.LoadAsync();

        Assert.Equal(new[] { "boss (vous)", "amine", "old" }, vm.Users.Select(u => u.Username).ToArray());
        Assert.Equal("Propriétaire", vm.Users[0].RoleText);
        Assert.Equal("Désactivé", vm.Users[2].StatusText);
        Assert.False(vm.Users[0].DeactivateCommand.CanExecute(null), "you cannot deactivate yourself");
        Assert.True(vm.Users[1].DeactivateCommand.CanExecute(null));
        Assert.False(vm.Users[2].DeactivateCommand.CanExecute(null), "already inactive");
    }

    [Fact]
    public async Task Adding_a_cashier_sends_the_command_with_the_pin_as_a_secret_not_in_the_payload_then_reloads_and_clears_the_form()
    {
        var vm = New();
        await vm.LoadAsync();
        vm.NewUsername = " nadia ";
        vm.NewSecret = "4829";
        var cleared = 0;
        vm.ClearSecretRequested += () => cleared++;

        await vm.AddCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("CreateUser", sent.Name);
        Assert.Equal("{\"username\":\"nadia\",\"role\":\"Cashier\"}", sent.Payload);
        Assert.Equal("4829", sent.Secret);
        Assert.DoesNotContain("4829", sent.Payload);
        Assert.Contains("nadia", vm.Message);
        Assert.Equal(string.Empty, vm.NewUsername);
        Assert.Equal(string.Empty, vm.NewSecret);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public void The_secret_label_follows_the_role()
    {
        var vm = New();
        Assert.Contains("PIN", vm.SecretLabel);
        vm.NewRole = vm.RoleChoices.Single(r => r.Value == "Manager");
        Assert.Contains("Mot de passe", vm.SecretLabel);
    }

    [Theory]
    [InlineData("username_taken", "existe déjà")]
    [InlineData("pin_too_easy", "trop facile")]
    [InlineData("permission_denied", "pas le droit")]
    [InlineData("session_expired", "inactivité")]
    public async Task Refusals_become_messages_and_the_form_keeps_what_was_typed(string code, string expected)
    {
        var vm = New();
        vm.NewUsername = "nadia";
        vm.NewSecret = "4829";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(code));

        await vm.AddCommand.ExecuteAsync();

        Assert.Contains(expected, vm.Message);
        Assert.Equal("nadia", vm.NewUsername);
        Assert.False(vm.IsUnresolved);
    }

    [Fact]
    public async Task E121_E122_a_lost_answer_locks_the_form_and_verify_resends_the_same_command_id()
    {
        var vm = New();
        vm.NewUsername = "nadia";
        vm.NewSecret = "4829";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));
        await vm.LoadAsync();

        await vm.AddCommand.ExecuteAsync();

        Assert.True(vm.IsUnresolved);
        Assert.False(vm.IsFormEnabled);
        Assert.Equal("Vérifier", vm.AddButtonText);
        Assert.Contains("résultat est inconnu", vm.Message);
        Assert.False(vm.Users[1].DeactivateCommand.CanExecute(null));

        await vm.AddCommand.ExecuteAsync(); // "Vérifier"

        Assert.Equal(2, _client.Commands.Count);
        Assert.Equal(_client.Commands[0].Id, _client.Commands[1].Id);
        Assert.Equal(_client.Commands[0].Payload, _client.Commands[1].Payload);
        Assert.Equal("4829", _client.Commands[1].Secret);
        Assert.False(vm.IsUnresolved);
        Assert.True(vm.IsFormEnabled);
        Assert.Equal("Ajouter", vm.AddButtonText);
        Assert.Contains("nadia", vm.Message);
    }

    [Fact]
    public async Task While_the_service_stays_unreachable_after_an_unknown_outcome_the_change_stays_unresolved()
    {
        var vm = New();
        vm.NewUsername = "nadia";
        vm.NewSecret = "4829";
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));
        _client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.ServiceUnreachable));
        await vm.AddCommand.ExecuteAsync();

        await vm.AddCommand.ExecuteAsync();

        Assert.True(vm.IsUnresolved, "the first try may have been saved, so it must not be forgotten");
        Assert.Contains("résultat est inconnu", vm.Message);
    }

    [Fact]
    public async Task Deactivating_sends_the_user_id_and_reloads()
    {
        var vm = New();
        await vm.LoadAsync();

        await vm.Users[1].DeactivateCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("DeactivateUser", sent.Name);
        Assert.Equal("{\"userId\":\"u-1\"}", sent.Payload);
        Assert.Contains("amine", vm.Message);
    }

    [Fact]
    public async Task A_double_click_on_add_sends_one_command()
    {
        var vm = New();
        vm.NewUsername = "nadia";
        vm.NewSecret = "4829";
        var first = vm.AddCommand.ExecuteAsync();
        var second = vm.AddCommand.ExecuteAsync();
        await Task.WhenAll(first, second);
        Assert.Single(_client.Commands);
    }
}

public class SafeCommandSenderTests
{
    [Fact]
    public async Task A_different_change_cannot_be_sent_while_one_is_unresolved()
    {
        var client = new FakeServiceClient();
        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure(ClientErrors.OutcomeUnknown));
        var sender = new SafeCommandSender(client);
        await sender.SendAsync("CreateUser", "{\"a\":1}", "s");

        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync("CreateUser", "{\"a\":2}", "s"));
    }

    [Fact]
    public async Task A_settled_change_gets_a_new_id_next_time()
    {
        var client = new FakeServiceClient();
        var sender = new SafeCommandSender(client);
        await sender.SendAsync("CreateUser", "{}", "s");
        await sender.SendAsync("CreateUser", "{}", "s");
        Assert.NotEqual(client.Commands[0].Id, client.Commands[1].Id);
    }
}

public class UsersMessageColourTests
{
    [Fact]
    public async Task A_confirmation_is_not_flagged_as_an_error_but_a_refusal_is()
    {
        var client = new FakeServiceClient();
        var vm = new UsersViewModel(client, "u-boss") { NewUsername = "nadia", NewSecret = "4829" };
        await vm.AddCommand.ExecuteAsync();
        Assert.False(vm.MessageIsError);

        client.CommandResults.Enqueue(ClientResult<CommandInfo>.Failure("username_taken"));
        vm.NewUsername = "nadia";
        vm.NewSecret = "4829";
        await vm.AddCommand.ExecuteAsync();
        Assert.True(vm.MessageIsError);
    }
}
