using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Core;
using Facturation.Platform.Ipc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Rpc;

/// <summary>Users, rights and the recovery code through the real pipe, as a screen would use them.</summary>
public sealed class UserPipeTests : IDisposable
{
    private const string NewPassword = "brand-new-pass-1";
    private readonly RpcHarness _h = new();

    public void Dispose() => _h.Dispose();

    private string Owner(string secret = SecurityHarness.OwnerPassword) => _h.SignInToken(SecurityHarness.OwnerName, secret);

    private RpcResponse Command(string token, string name, object payload, string secret = null) =>
        _h.Raw(RpcOperations.Command, new CommandBody { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload), Secret = secret }, token);

    private RpcResponse Reset(string code, string name = SecurityHarness.OwnerName, string secret = NewPassword) =>
        _h.Raw(RpcOperations.ResetOwnerSecret, new ResetOwnerSecretBody { RecoveryCode = code, Username = name, NewSecret = secret });

    private string FirstCode(string owner)
    {
        var code = WireJson.Read<RecoveryCodeInfo>(_h.Raw(RpcOperations.GetRecoveryCode, token: owner).Body);
        Assert.False(code.IsRenewal);
        Assert.True(_h.Raw(RpcOperations.ConfirmRecoverySaved, token: owner).Ok);
        return code.Code;
    }

    [Fact]
    public void The_sign_in_screen_gets_the_active_names_and_nothing_else()
    {
        var id = _h.Service.AddUser("amine", Role.Cashier, "7391");
        _h.Service.AddUser("sara", Role.Manager, "manager-pass-1");
        List<string> Names() => WireJson.Read<SignInNamesInfo>(_h.Raw(RpcOperations.ListSignInNames).Body).Names;
        Assert.Equal(new[] { "amine", SecurityHarness.OwnerName, "sara" }.OrderBy(n => n, StringComparer.Ordinal), Names());

        Assert.True(Command(Owner(), "DeactivateUser", new { userId = id }).Ok);

        Assert.DoesNotContain("amine", Names());
        Assert.DoesNotContain("Cashier", _h.Raw(RpcOperations.ListSignInNames).Body);
        Assert.DoesNotContain("Owner", _h.Raw(RpcOperations.ListSignInNames).Body);
    }

    [Fact]
    public void Somebody_with_a_given_secret_can_do_nothing_but_choose_another_one()
    {
        _h.Service.AddUser("amine", Role.Cashier, "7391", mustChange: true);
        var info = WireJson.Read<SignInInfo>(_h.Raw(RpcOperations.SignIn, new SignInBody { Username = "amine", Secret = "7391" }).Body);
        Assert.True(info.MustChangeSecret);

        Assert.Equal(RpcErrors.SecretChangeNeeded, _h.Raw(RpcOperations.ListProducts, token: info.Token).ErrorCode);
        Assert.Equal(RpcErrors.SecretChangeNeeded, Command(info.Token, "SaveParties", new { }).ErrorCode);

        Assert.True(Command(info.Token, "ChangePassword", new { }, "{\"current\":\"7391\",\"new\":\"8264\"}").Ok);
        Assert.True(_h.Raw(RpcOperations.GetSettings, token: info.Token).Ok);
    }

    [Fact]
    public void Wrong_current_secrets_inside_a_session_lock_the_account_and_end_the_session()
    {
        _h.Service.AddUser("amine", Role.Cashier, "7391");
        var token = _h.SignInToken("amine", "7391");

        var answers = Enumerable.Range(0, 5).Select(_ => Command(token, "ChangePassword", new { }, "{\"current\":\"0000\",\"new\":\"8264\"}").ErrorCode).ToList();

        Assert.Equal(RpcErrors.InvalidCredentials, answers.First());
        Assert.Equal(RpcErrors.AccountLocked, answers.Last());
        Assert.Equal(RpcErrors.SessionInvalid, _h.Raw(RpcOperations.GetSettings, token: token).ErrorCode);
    }

    [Fact]
    public void A_change_of_rights_counts_at_the_next_request_of_an_open_session()
    {
        var id = _h.Service.AddUser("amine", Role.Cashier, "7391");
        var token = _h.SignInToken("amine", "7391");
        Assert.Equal(RpcErrors.PermissionDenied, _h.Raw(RpcOperations.GetBackups, token: token).ErrorCode);

        Assert.True(Command(Owner(), "SaveUserRights", new { userId = id, rights = new[] { RightsCatalog.Backup }, refusedFamilies = new string[0] }).Ok);

        Assert.True(_h.Raw(RpcOperations.GetBackups, token: token).Ok);
        Assert.Equal(RpcErrors.PermissionDenied, _h.Raw(RpcOperations.StartRestore, new { }, token).ErrorCode);
    }

    [Fact]
    public void An_owner_who_forgot_the_name_too_gets_it_back_with_the_code()
    {
        var code = FirstCode(Owner());
        Assert.Equal(RpcErrors.RecoveryRefused, Reset("AAAA-BBBB-CCCC", string.Empty).ErrorCode);

        var done = Reset(code, string.Empty);
        Assert.True(done.Ok, done.ErrorCode);
        Assert.Equal(SecurityHarness.OwnerName, WireJson.Read<OwnerResetInfo>(done.Body).Username);
        Assert.NotNull(Owner(NewPassword));
    }

    [Fact]
    public void With_several_owners_the_name_must_be_typed()
    {
        var code = FirstCode(Owner());
        _h.Service.AddUser("second", Role.Owner, "another-password-1");
        Assert.Equal(RpcErrors.OwnerNameNeeded, Reset(code, string.Empty).ErrorCode);
        Assert.Equal(RpcErrors.RecoveryRefused, Reset("AAAA-BBBB-CCCC", string.Empty).ErrorCode); // the wrong code learns nothing
        Assert.True(Reset(code).Ok);
    }

    [Fact]
    public void The_recovery_code_gives_the_owner_another_password()
    {
        var code = FirstCode(Owner());

        Assert.Equal(RpcErrors.RecoveryRefused, Reset("AAAA-BBBB-CCCC").ErrorCode);
        Assert.Equal(RpcErrors.RecoveryRefused, Reset(code, "somebody").ErrorCode);
        Assert.Equal("password_too_short", Reset(code, secret: "short").ErrorCode);
        Assert.True(Reset(code).Ok);

        Assert.Equal(RpcErrors.InvalidCredentials, _h.Raw(RpcOperations.SignIn, new SignInBody { Username = SecurityHarness.OwnerName, Secret = SecurityHarness.OwnerPassword }).ErrorCode);
        Assert.NotNull(Owner(NewPassword));
    }

    [Fact]
    public void The_recovery_code_does_not_help_a_cashier()
    {
        var code = FirstCode(Owner());
        _h.Service.AddUser("amine", Role.Cashier, "7391");
        Assert.Equal(RpcErrors.RecoveryRefused, Reset(code, "amine", "8264").ErrorCode);
    }

    [Fact]
    public void A_new_recovery_code_needs_the_password_and_replaces_the_old_one_only_once_confirmed()
    {
        var owner = Owner();
        var old = FirstCode(owner);

        Assert.Equal(RpcErrors.InvalidCredentials, _h.Raw(RpcOperations.RenewRecoveryCode, new RenewRecoveryBody { Secret = "wrong" }, owner).ErrorCode);
        var renewed = WireJson.Read<RecoveryCodeInfo>(_h.Raw(RpcOperations.RenewRecoveryCode, new RenewRecoveryBody { Secret = SecurityHarness.OwnerPassword }, owner).Body);
        Assert.True(renewed.IsRenewal);
        Assert.NotEqual(old, renewed.Code);
        Assert.True(Reset(old).Ok, "the old code counts until the new one is written down");

        Assert.True(_h.Raw(RpcOperations.ConfirmRecoverySaved, token: Owner(NewPassword)).Ok);
        Assert.Equal(RpcErrors.RecoveryRefused, Reset(old, secret: "third-password-1").ErrorCode);
        Assert.True(Reset(renewed.Code, secret: "third-password-1").Ok);
    }

    [Fact]
    public void Only_the_owner_gets_a_new_recovery_code()
    {
        _h.Service.AddUser("sara", Role.Manager, "manager-pass-1");
        var token = _h.SignInToken("sara", "manager-pass-1");
        Assert.Equal(RpcErrors.PermissionDenied, _h.Raw(RpcOperations.RenewRecoveryCode, new RenewRecoveryBody { Secret = "manager-pass-1" }, token).ErrorCode);
    }
}
