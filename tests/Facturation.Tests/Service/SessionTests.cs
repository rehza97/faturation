using System;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Sessions end after 30 idle minutes or 12 hours, on sign-out, and when the service restarts.</summary>
public class SessionTests
{
    private readonly SecurityHarness _h = new();

    private string SignedInToken() => _h.SignIn.SignIn(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword).Token;

    [Fact]
    public void Every_request_restarts_the_30_minute_idle_timer()
    {
        var token = SignedInToken();

        _h.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.True(_h.Sessions.ActorFor(token).Ok);
        _h.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.True(_h.Sessions.ActorFor(token).Ok);
    }

    [Fact]
    public void A_session_idle_for_more_than_30_minutes_has_expired()
    {
        var token = SignedInToken();

        _h.Clock.Advance(TimeSpan.FromMinutes(31));

        Assert.Equal(SessionLookup.Expired, _h.Sessions.ActorFor(token).ErrorCode);
        Assert.Equal(SessionLookup.Invalid, _h.Sessions.ActorFor(token).ErrorCode);
    }

    [Fact]
    public void A_session_that_is_never_idle_still_ends_after_12_hours()
    {
        var token = SignedInToken();

        for (var minutes = 20; minutes <= 12 * 60; minutes += 20)
        {
            _h.Clock.Advance(TimeSpan.FromMinutes(20));
            Assert.True(_h.Sessions.ActorFor(token).Ok, "still valid at " + minutes + " minutes");
        }

        _h.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(SessionLookup.Expired, _h.Sessions.ActorFor(token).ErrorCode);
    }

    [Fact]
    public void Signing_out_ends_the_session()
    {
        var token = SignedInToken();

        _h.SignIn.SignOut(token);

        Assert.Equal(SessionLookup.Invalid, _h.Sessions.ActorFor(token).ErrorCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void A_missing_or_made_up_token_is_refused(string token)
    {
        Assert.Equal(SessionLookup.Invalid, _h.Sessions.ActorFor(token).ErrorCode);
    }

    [Fact]
    public void Restarting_the_service_signs_everybody_out()
    {
        var token = SignedInToken();

        _h.Rebuild();

        Assert.Equal(SessionLookup.Invalid, _h.Sessions.ActorFor(token).ErrorCode);
    }

    [Fact]
    public void The_session_tells_who_and_in_which_shop()
    {
        var lookup = _h.Sessions.ActorFor(SignedInToken());

        Assert.Equal(_h.OwnerId, lookup.Actor.Id);
        Assert.Equal(_h.ShopId, lookup.ShopId);
    }
}
