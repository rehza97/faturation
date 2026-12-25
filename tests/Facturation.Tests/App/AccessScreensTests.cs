using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>What a person without every right finds on the screens, and the forms around passwords.</summary>
public sealed class AccessScreensTests : IDisposable
{
    private readonly FakeServiceClient _client = new();

    public void Dispose() => Access.Current = RightsCatalog.Of("Owner");

    private ShellViewModel NewShell() => new(_client, delay: _ => Task.CompletedTask);

    private void SignsInAs(string role, bool mustChange, params string[] rights) => _client.SignInResult = ClientResult<SignInInfo>.Success(new SignInInfo
    {
        Token = "t", UserId = "u-1", Username = "amine", Role = role, MustChangeSecret = mustChange, Rights = rights.ToList(),
    });

    private static async Task SignInAsync(ShellViewModel shell)
    {
        var screen = Assert.IsType<SignInViewModel>(shell.Content);
        screen.Username = "amine";
        screen.Secret = "7391";
        await screen.SignInCommand.ExecuteAsync();
    }

    [Fact]
    public async Task The_home_menu_holds_only_what_the_person_may_open()
    {
        SignsInAs("Cashier", false, RightsCatalog.Sell, RightsCatalog.Clients);
        var shell = NewShell();
        await shell.StartAsync();
        await SignInAsync(shell);

        var home = Assert.IsType<HomeViewModel>(shell.Content);
        Assert.Equal(new[] { "NewSale", "Clients" }, home.Groups.SelectMany(g => g.Entries).Where(e => e.ScreenKey != null).Select(e => e.ScreenKey));
        Assert.False(shell.CanManageUsers || shell.CanBackUp || shell.CanSeeActivity || shell.CanUseExcel);
    }

    [Fact]
    public async Task A_given_secret_must_be_replaced_before_the_home_menu()
    {
        SignsInAs("Cashier", true, RightsCatalog.Sell);
        var shell = NewShell();
        await shell.StartAsync();
        await SignInAsync(shell);

        var form = Assert.IsType<ChangeSecretViewModel>(shell.Content);
        Assert.False(shell.IsSignedIn);
        form.Proof = "7391";
        form.NewSecret = "8264";
        form.Repeated = "8265";
        await form.SaveCommand.ExecuteAsync();
        Assert.Contains("identiques", form.Message);
        Assert.Empty(_client.Commands);

        form.Repeated = "8264";
        await form.SaveCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal("ChangePassword", sent.Name);
        Assert.Equal("{\"current\":\"7391\",\"new\":\"8264\"}", sent.Secret);
        Assert.DoesNotContain("8264", sent.Payload);
        Assert.IsType<HomeViewModel>(shell.Content);
    }

    [Fact]
    public async Task Giving_up_the_forced_change_goes_back_to_the_sign_in_screen()
    {
        SignsInAs("Cashier", true);
        var shell = NewShell();
        await shell.StartAsync();
        await SignInAsync(shell);
        await ((ChangeSecretViewModel)shell.Content).CancelCommand.ExecuteAsync();
        Assert.IsType<SignInViewModel>(shell.Content);
    }

    [Fact]
    public async Task A_forgotten_password_is_replaced_with_the_recovery_code()
    {
        var shell = NewShell();
        await shell.StartAsync();
        await ((SignInViewModel)shell.Content).ForgottenCommand.ExecuteAsync();
        var form = Assert.IsType<ForgottenSecretViewModel>(shell.Content);
        Assert.False(form.SaveCommand.CanExecute(null));
        (form.Proof, form.NewSecret, form.Repeated) = ("AAAA-BBBB", "new-password-1", "new-password-1");
        Assert.True(form.SaveCommand.CanExecute(null)); // the name may be forgotten too
        form.Username = " boss ";

        var good = _client.ResetOwnerResult;
        _client.ResetOwnerResult = ClientResult<OwnerResetInfo>.Failure(RpcErrors.RecoveryRefused);
        await form.SaveCommand.ExecuteAsync();
        Assert.Contains("code de récupération", form.Message);

        _client.ResetOwnerResult = good;
        await form.SaveCommand.ExecuteAsync();
        Assert.Equal("boss", _client.OwnerResets.Last().Username);
        var signIn = Assert.IsType<SignInViewModel>(shell.Content);
        Assert.Equal("boss", signIn.Username);
        Assert.Contains("boss", signIn.Message);
    }

    [Fact]
    public async Task The_users_screen_offers_each_person_what_fits()
    {
        _client.UsersResult = ClientResult<UsersInfo>.Success(new UsersInfo
        {
            Users =
            {
                new UserSummary { Id = "u-boss", Username = "boss", Role = "Owner", Active = true },
                new UserSummary { Id = "u-1", Username = "amine", Role = "Cashier", Active = true, LockedMinutes = 4 },
                new UserSummary { Id = "u-2", Username = "old", Role = "Cashier" },
            },
        });
        var vm = new UsersViewModel(_client, "u-boss");
        await vm.LoadAsync();
        var (boss, amine, old) = (vm.Users[0], vm.Users[1], vm.Users[2]);

        Assert.False(boss.ResetCommand.CanExecute(null) || boss.HasRights);
        Assert.True(amine.UnlockCommand.CanExecute(null) && amine.HasRights);
        Assert.Contains("4", amine.StatusText);
        Assert.True(old.ReactivateCommand.CanExecute(null));
        Assert.False(old.ResetCommand.CanExecute(null) || old.UnlockCommand.CanExecute(null));

        await amine.ResetCommand.ExecuteAsync();
        Assert.True(vm.IsResetting);
        vm.NewSecret = "8264";
        await vm.AddCommand.ExecuteAsync();

        var sent = _client.Commands.Single();
        Assert.Equal(("ResetUserSecret", "{\"userId\":\"u-1\"}", "8264"), (sent.Name, sent.Payload, sent.Secret));
        Assert.True(vm.IsAdding);
        Assert.Contains("amine", vm.Message);
    }

    [Fact]
    public async Task A_new_recovery_code_is_shown_only_after_the_right_password()
    {
        var shown = 0;
        var vm = new UsersViewModel(_client, "u-boss", () =>
        {
            shown++;
            return Task.CompletedTask;
        });
        _client.RecoveryResult = ClientResult<RecoveryCodeInfo>.Failure(RpcErrors.InvalidCredentials);
        await vm.RenewRecoveryAsync("wrong");
        Assert.Equal(0, shown);
        Assert.True(vm.MessageIsError);

        _client.RecoveryResult = ClientResult<RecoveryCodeInfo>.Success(new RecoveryCodeInfo { Code = "AAAA", IsRenewal = true });
        await vm.RenewRecoveryAsync("right");
        Assert.Equal(1, shown);
    }

    [Fact]
    public void Lists_leave_out_costs_and_buttons_without_the_right()
    {
        var whole = Shape();
        Access.Current = new HashSet<string> { RightsCatalog.Articles, RightsCatalog.Till };
        var reduced = Shape();

        Assert.Contains("Add", whole.Buttons);
        Assert.DoesNotContain("Add", reduced.Buttons);
        Assert.DoesNotContain("Edit", reduced.Buttons);
        Assert.Contains("Sheet", reduced.Buttons);
        Assert.Equal(whole.Columns - 1, reduced.Columns);
        Assert.Equal(4, TillLists.All().Length);
        Assert.Equal(2, AccountLists.All().Length);
    }

    private static (List<string> Buttons, int Columns) Shape()
    {
        var list = (Facturation.App.Views.Replica.Lists.RecordListDefinition<Facturation.App.Views.Replica.ShopArticle>)ArticleLists.Dictionary();
        return (list.Actions.Select(a => a.Key).ToList(), list.Columns.Count);
    }
}
