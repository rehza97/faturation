using System;
using Facturation.Core.Domain.Licensing;
using Xunit;

namespace Facturation.Tests.Core;

/// <summary>What a licence allows on which day (ADR 0006, tests E47 E77 E78 E79).</summary>
public class LicenceStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static LicenceState State(int? endsInDays, int confirmedDaysAgo = 0, string mode = "block_selling", bool isSwitchedOff = false) => LicenceState.Activated(
        new LicenceTerms { ExpiryMode = mode, GraceDays = 7, OfflineDays = 14, EndsAt = endsInDays is { } d ? Now.AddDays(d) : null, ConfirmedAt = Now.AddDays(-confirmedDaysAgo) }, isSwitchedOff, Now);

    [Theory]
    [InlineData(0, LicencePhase.Trial, LicenceBlock.None, 30)]
    [InlineData(29, LicencePhase.Trial, LicenceBlock.None, 1)]
    [InlineData(30, LicencePhase.TrialOver, LicenceBlock.Selling, null)]
    public void A_shop_works_for_thirty_days_before_it_must_be_activated(int age, LicencePhase phase, LicenceBlock block, int? left)
    {
        var state = LicenceState.NotActivated(Now.AddDays(-age), Now);
        Assert.Equal((phase, block, left), (state.Phase, state.Block, state.DaysLeft));
    }

    [Theory]
    [InlineData(null, 0, LicencePhase.Active, LicenceBlock.None, null)]
    [InlineData(31, 0, LicencePhase.Active, LicenceBlock.None, null)]
    [InlineData(30, 0, LicencePhase.EndingSoon, LicenceBlock.None, 30)]
    [InlineData(0, 0, LicencePhase.Grace, LicenceBlock.None, 7)]
    [InlineData(-6, 0, LicencePhase.Grace, LicenceBlock.None, 1)]
    [InlineData(-7, 0, LicencePhase.Ended, LicenceBlock.Selling, null)]
    [InlineData(null, 7, LicencePhase.Active, LicenceBlock.None, null)]
    [InlineData(null, 8, LicencePhase.CheckNeeded, LicenceBlock.None, 6)]
    [InlineData(null, 14, LicencePhase.CheckOverdue, LicenceBlock.Selling, null)]
    public void The_end_date_and_the_days_offline_are_two_clocks(int? endsInDays, int confirmedDaysAgo, LicencePhase phase, LicenceBlock block, int? left)
    {
        var state = State(endsInDays, confirmedDaysAgo);
        Assert.Equal((phase, block, left), (state.Phase, state.Block, state.DaysLeft));
    }

    [Theory]
    [InlineData("warn_only", LicenceBlock.None)]
    [InlineData("block_selling", LicenceBlock.Selling)]
    [InlineData("read_only", LicenceBlock.Writing)]
    public void The_plan_says_what_is_blocked(string mode, LicenceBlock block)
    {
        Assert.Equal(block, State(-30, mode: mode).Block);
        Assert.Equal(block, State(null, 40, mode).Block);
        Assert.Equal(block, State(null, mode: mode, isSwitchedOff: true).Block);
        Assert.Equal(LicenceBlock.None, State(100, mode: mode).Block);
    }
}
