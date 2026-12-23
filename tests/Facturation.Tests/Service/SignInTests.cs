using System;
using Facturation.Core;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Sign-in, lockout (E05) and what happens to a session when the user changes (E09).</summary>
public class SignInTests
{
    private readonly SecurityHarness _h = new();

    private SignInResult Wrong(string name = SecurityHarness.OwnerName) => _h.SignIn.SignIn(name, "wrong-guess");

    private SignInResult Right() => _h.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

    /// <summary>Gets the owner locked out, lets the lock run out, and returns how many minutes the lock lasted.</summary>
    private int LockOutOnce()
    {
        SignInResult last = null;
        for (var i = 0; i < 5; i++)
        {
            last = Wrong();
        }

        Assert.Equal(SignInResult.AccountLocked, last.ErrorCode);
        _h.Clock.Advance(TimeSpan.FromMinutes(last.RetryAfterMinutes) + TimeSpan.FromSeconds(1));
        return last.RetryAfterMinutes;
    }

    [Fact]
    public void The_right_name_and_secret_sign_in_and_the_name_ignores_letter_case()
    {
        var result = _h.SignIn.SignIn("BOSS", SecurityHarness.OwnerPassword);

        Assert.True(result.Succeeded);
        Assert.Equal(Role.Owner, result.Role);
        Assert.Equal(_h.OwnerId, result.UserId);
        Assert.True(_h.Sessions.ActorFor(result.Token).Ok);
    }

    [Fact]
    public void E05_the_fifth_wrong_answer_locks_the_account_and_even_the_right_secret_is_then_refused()
    {
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(SignInResult.InvalidCredentials, Wrong().ErrorCode);
        }

        var fifth = Wrong();
        Assert.Equal(SignInResult.AccountLocked, fifth.ErrorCode);
        Assert.Equal(5, fifth.RetryAfterMinutes);

        var rightButLocked = Right();
        Assert.Equal(SignInResult.AccountLocked, rightButLocked.ErrorCode);
        Assert.Null(rightButLocked.Token);
    }

    [Fact]
    public void E05_the_account_opens_again_when_the_lock_has_run_out()
    {
        for (var i = 0; i < 5; i++)
        {
            Wrong();
        }

        _h.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(SignInResult.AccountLocked, Right().ErrorCode);

        _h.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.True(Right().Succeeded);
    }

    [Fact]
    public void E05_each_new_lockout_lasts_twice_as_long_up_to_one_hour()
    {
        var minutes = new[] { LockOutOnce(), LockOutOnce(), LockOutOnce(), LockOutOnce(), LockOutOnce(), LockOutOnce() };

        Assert.Equal(new[] { 5, 10, 20, 40, 60, 60 }, minutes);
    }

    [Fact]
    public void A_right_answer_resets_the_count_of_wrong_ones()
    {
        for (var i = 0; i < 4; i++)
        {
            Wrong();
        }

        Assert.True(Right().Succeeded);

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(SignInResult.InvalidCredentials, Wrong().ErrorCode);
        }

        Assert.True(Right().Succeeded);
    }

    [Fact]
    public void E05_a_lockout_survives_a_restart_of_the_service()
    {
        for (var i = 0; i < 5; i++)
        {
            Wrong();
        }

        _h.Rebuild(); // new objects, same database: like restarting the service

        Assert.Equal(SignInResult.AccountLocked, Right().ErrorCode);
    }

    [Fact]
    public void An_unknown_name_gets_the_same_answer_as_a_wrong_secret()
    {
        Assert.Equal(Wrong().ErrorCode, Wrong("nobody-by-this-name").ErrorCode);
        Assert.Equal(SignInResult.InvalidCredentials, _h.SignIn.SignIn(null, null).ErrorCode);
        Assert.Equal(SignInResult.InvalidCredentials, _h.SignIn.SignIn("   ", "x").ErrorCode);
    }

    [Fact]
    public void E05_what_was_typed_is_never_stored_or_reported()
    {
        _h.SignIn.SignIn(SecurityHarness.OwnerName, "TypedSecret-Guess-777");
        _h.SignIn.SignIn("TypedNameThatIsReallyAPassword-888", "x");

        var everything = _h.AllStoredText();

        Assert.DoesNotContain("TypedSecret-Guess-777", everything);
        Assert.DoesNotContain("TypedNameThatIsReallyAPassword-888", everything);
        Assert.DoesNotContain(SecurityHarness.OwnerPassword, everything);
    }

    [Fact]
    public void Every_outcome_is_audited_with_who_and_what()
    {
        Wrong();
        Right();
        Wrong("nobody-by-this-name");

        Assert.Equal(1, _h.Count("audit_event WHERE action='SignIn' AND outcome='succeeded' AND actor_id='" + _h.OwnerId + "'"));
        Assert.Equal(1, _h.Count("audit_event WHERE action='SignIn' AND outcome='rejected' AND actor_id='" + _h.OwnerId + "'"));
        Assert.Equal(1, _h.Count("audit_event WHERE action='SignIn' AND outcome='rejected' AND actor_id IS NULL AND target_id='unknown'"));
    }

    [Fact]
    public void A_deactivated_user_cannot_sign_in()
    {
        var cashierId = _h.AddUser("amine", Role.Cashier, "7391");
        Deactivate(cashierId);

        Assert.Equal(SignInResult.AccountDisabled, _h.SignIn.SignIn("amine", "7391").ErrorCode);
    }

    [Fact]
    public void Sessions_get_a_long_random_token_each()
    {
        var one = Right().Token;
        var two = Right().Token;

        Assert.NotEqual(one, two);
        Assert.True(one.Length >= 43);
        Assert.DoesNotContain(one, _h.AllStoredText());
    }

    [Fact]
    public void E09_a_user_deactivated_during_a_session_is_refused_at_the_next_request_and_their_history_stays()
    {
        var cashierId = _h.AddUser("amine", Role.Cashier, "7391");
        var token = _h.SignIn.SignIn("amine", "7391").Token;
        Assert.True(_h.Sessions.ActorFor(token).Ok);

        Deactivate(cashierId);

        Assert.Equal(SessionLookup.UserDisabled, _h.Sessions.ActorFor(token).ErrorCode);
        Assert.Equal(SessionLookup.Invalid, _h.Sessions.ActorFor(token).ErrorCode); // the session is gone, not just refused once
        Assert.Equal(1, _h.Count("app_user WHERE id='" + cashierId + "' AND active=0 AND deactivated_at IS NOT NULL"));
        Assert.Equal(1, _h.Count("audit_event WHERE action='SignIn' AND outcome='succeeded' AND actor_id='" + cashierId + "'"));
    }

    [Fact]
    public void E09_a_user_who_loses_rights_during_a_session_has_the_new_rights_at_the_next_request()
    {
        var managerId = _h.AddUser("sara", Role.Manager, "manager-pass-1");
        var token = _h.SignIn.SignIn("sara", "manager-pass-1").Token;
        Assert.Equal(Role.Manager, _h.Sessions.ActorFor(token).Actor.Role);

        using (var unit = new UnitOfWork(_h.Database))
        {
            new UserRepository().SetRole(unit, managerId, Role.Cashier);
            unit.Commit();
        }

        Assert.Equal(Role.Cashier, _h.Sessions.ActorFor(token).Actor.Role);
    }

    private void Deactivate(Guid userId)
    {
        var outcome = _h.Run(_h.Owner, "DeactivateUser", "{\"userId\":\"" + userId + "\"}");
        Assert.True(outcome.Succeeded, outcome.ErrorCode);
    }
}
