using System;
using System.IO;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Service.Handlers;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Creating, deactivating and changing users through the same safe-save gate as every other change.</summary>
public class UserCommandTests
{
    private readonly SecurityHarness _h = new();

    private CommandOutcome Create(ActorContext actor, string username, Role role, string secret, Guid? id = null) =>
        _h.Run(actor, "CreateUser", "{\"username\":\"" + username + "\",\"role\":\"" + role + "\"}", secret, id);

    [Fact]
    public void The_owner_creates_a_cashier_who_can_then_sign_in_with_the_pin()
    {
        var outcome = Create(_h.Owner, "amine", Role.Cashier, "7391");

        Assert.True(outcome.Succeeded);
        var result = _h.SignIn.SignIn("amine", "7391");
        Assert.True(result.Succeeded);
        Assert.Equal(Role.Cashier, result.Role);
    }

    [Fact]
    public void E117_a_cashier_and_a_manager_cannot_create_users()
    {
        var cashier = new ActorContext(_h.AddUser("amine", Role.Cashier, "7391"), Role.Cashier);
        var manager = new ActorContext(_h.AddUser("sara", Role.Manager, "manager-pass-1"), Role.Manager);

        Assert.Equal(CommandErrors.PermissionDenied, Create(cashier, "x-user", Role.Cashier, "7391").ErrorCode);
        Assert.Equal(CommandErrors.PermissionDenied, Create(manager, "x-user", Role.Cashier, "7391").ErrorCode);
        Assert.Equal(2, _h.Count("audit_event WHERE outcome='rejected' AND reason='permission_denied' AND action='CreateUser'"));
        Assert.Equal(0, _h.Count("app_user WHERE username='x-user'"));
    }

    [Fact]
    public void A_username_already_taken_is_refused_whatever_the_letter_case()
    {
        _h.AddUser("amine", Role.Cashier, "7391");

        Assert.Equal(CreateUserHandler.UsernameTaken, Create(_h.Owner, "AMINE", Role.Cashier, "8264").ErrorCode);
        Assert.Equal(CreateUserHandler.UsernameTaken, Create(_h.Owner, "Boss", Role.Manager, "manager-pass-1").ErrorCode);
    }

    [Theory]
    [InlineData("amine", "Cashier", "12", CredentialPolicy.PinMustBeDigits)]
    [InlineData("amine", "Cashier", "1234", CredentialPolicy.PinTooEasy)]
    [InlineData("amine", "Manager", "1234", CredentialPolicy.TooShort)]
    [InlineData("a", "Cashier", "7391", CredentialPolicy.InvalidUsername)]
    [InlineData("amine", "Boss", "7391", CreateUserHandler.InvalidRole)]
    public void A_weak_secret_a_bad_name_or_a_bad_role_is_refused_and_nothing_is_created(string username, string role, string secret, string expected)
    {
        var outcome = _h.Run(_h.Owner, "CreateUser", "{\"username\":\"" + username + "\",\"role\":\"" + role + "\"}", secret);

        Assert.Equal(expected, outcome.ErrorCode);
        Assert.Equal(2, _h.Count("app_user")); // only the owner and the inspector
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"username\":5,\"role\":\"Cashier\"}")]
    public void A_damaged_payload_is_a_refusal_not_a_program_error(string payload)
    {
        var outcome = _h.Run(_h.Owner, "CreateUser", payload, "7391");

        Assert.Equal(CommandPayload.Invalid, outcome.ErrorCode);
        Assert.False(Directory.Exists(_h.ReportFolder) && Directory.GetFiles(_h.ReportFolder).Length > 0, "no error report must be filed for a bad message");
    }

    [Fact]
    public void A_retry_of_the_same_create_command_is_answered_from_memory_and_creates_one_user()
    {
        var id = Guid.NewGuid();
        var first = Create(_h.Owner, "amine", Role.Cashier, "7391", id);
        var retry = Create(_h.Owner, "amine", Role.Cashier, "7391", id);

        Assert.True(retry.IsReplay);
        Assert.Equal(first.ResultRef, retry.ResultRef);
        Assert.Equal(3, _h.Count("app_user"));
    }

    [Fact]
    public void A_secret_sent_with_a_command_is_never_stored_audited_or_reported()
    {
        Create(_h.Owner, "sara", Role.Manager, "Unique-Manager-Secret-XYZ");
        _h.Run(_h.Owner, "CreateUser", "not json", "Unique-Rejected-Secret-ABC");

        var everything = _h.AllStoredText();

        Assert.DoesNotContain("Unique-Manager-Secret-XYZ", everything);
        Assert.DoesNotContain("Unique-Rejected-Secret-ABC", everything);
        Assert.Equal(0, _h.Count("app_user WHERE password_hash LIKE '%Unique-Manager-Secret-XYZ%'"));
    }

    [Fact]
    public void The_last_active_owner_cannot_be_deactivated_but_another_owner_can_once_there_are_two()
    {
        var refused = _h.Run(_h.Owner, "DeactivateUser", "{\"userId\":\"" + _h.OwnerId + "\"}");
        Assert.Equal(DeactivateUserHandler.LastOwner, refused.ErrorCode);

        var secondOwner = _h.AddUser("owner2", Role.Owner, "second-owner-pass");
        var allowed = _h.Run(_h.Owner, "DeactivateUser", "{\"userId\":\"" + secondOwner + "\"}");
        Assert.True(allowed.Succeeded);
        Assert.Equal(1, _h.Count("app_user WHERE role='Owner' AND active=1"));
    }

    [Fact]
    public void Deactivating_an_unknown_user_is_refused_and_a_cashier_cannot_deactivate_anyone()
    {
        Assert.Equal(DeactivateUserHandler.UserNotFound, _h.Run(_h.Owner, "DeactivateUser", "{\"userId\":\"" + Guid.NewGuid() + "\"}").ErrorCode);
        Assert.Equal(DeactivateUserHandler.UserNotFound, _h.Run(_h.Owner, "DeactivateUser", "{\"userId\":\"not-a-guid\"}").ErrorCode);

        var cashier = new ActorContext(_h.AddUser("amine", Role.Cashier, "7391"), Role.Cashier);
        Assert.Equal(CommandErrors.PermissionDenied, _h.Run(cashier, "DeactivateUser", "{\"userId\":\"" + _h.OwnerId + "\"}").ErrorCode);
        Assert.Equal(1, _h.Count("app_user WHERE id='" + _h.OwnerId + "' AND active=1"));
    }

    [Fact]
    public void A_cashier_changes_their_own_pin_with_the_right_current_one()
    {
        var cashier = new ActorContext(_h.AddUser("amine", Role.Cashier, "7391"), Role.Cashier);

        var outcome = _h.Run(cashier, "ChangePassword", "{}", "{\"current\":\"7391\",\"new\":\"8264\"}");

        Assert.True(outcome.Succeeded);
        Assert.False(_h.SignIn.SignIn("amine", "7391").Succeeded);
        Assert.True(_h.SignIn.SignIn("amine", "8264").Succeeded);
    }

    [Fact]
    public void Changing_a_pin_needs_the_current_one_and_a_new_one_that_passes_the_rules()
    {
        var cashier = new ActorContext(_h.AddUser("amine", Role.Cashier, "7391"), Role.Cashier);

        Assert.Equal(SignInResult.InvalidCredentials, _h.Run(cashier, "ChangePassword", "{}", "{\"current\":\"0000\",\"new\":\"8264\"}").ErrorCode);
        Assert.Equal(CredentialPolicy.PinTooEasy, _h.Run(cashier, "ChangePassword", "{}", "{\"current\":\"7391\",\"new\":\"1234\"}").ErrorCode);
        Assert.Equal(CommandPayload.Invalid, _h.Run(cashier, "ChangePassword", "{}", "garbage").ErrorCode);
        Assert.Equal(CommandPayload.Invalid, _h.Run(cashier, "ChangePassword", "{}", null).ErrorCode);
        Assert.True(_h.SignIn.SignIn("amine", "7391").Succeeded);
    }

    [Fact]
    public void An_owner_changes_their_own_password_and_a_short_new_password_is_refused()
    {
        Assert.Equal(CredentialPolicy.TooShort, _h.Run(_h.Owner, "ChangePassword", "{}", "{\"current\":\"" + SecurityHarness.OwnerPassword + "\",\"new\":\"short\"}").ErrorCode);

        var changed = _h.Run(_h.Owner, "ChangePassword", "{}", "{\"current\":\"" + SecurityHarness.OwnerPassword + "\",\"new\":\"a-new-long-password\"}");

        Assert.True(changed.Succeeded);
        Assert.True(_h.SignIn.SignIn(SecurityHarness.OwnerName, "a-new-long-password").Succeeded);
    }

    [Fact]
    public void The_owner_command_rights_come_from_the_permission_table_not_from_the_screen()
    {
        // A request claiming to be the owner but carrying a cashier role (as a screen could try to forge) is judged by the role it carries.
        var forged = new ActorContext(_h.OwnerId, Role.Cashier);

        Assert.Equal(CommandErrors.PermissionDenied, Create(forged, "x-user", Role.Cashier, "7391").ErrorCode);
    }
}
