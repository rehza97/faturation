using System;

namespace Facturation.Core.Domain.Licensing;

/// <summary>Where the licence of this PC stands.</summary>
public enum LicencePhase
{
    /// <summary>Not activated yet; everything works for the first days.</summary>
    Trial,

    /// <summary>A build for testers: it needs no activation until its last day.</summary>
    Tester,

    /// <summary>Not activated, and the first days are over.</summary>
    TrialOver,

    /// <summary>In order.</summary>
    Active,

    /// <summary>In order, but the end date is near.</summary>
    EndingSoon,

    /// <summary>In order, but the server was not reached for many days.</summary>
    CheckNeeded,

    /// <summary>The end date has passed; the days of grace are running.</summary>
    Grace,

    /// <summary>The end date and the days of grace have passed.</summary>
    Ended,

    /// <summary>The server was not reached for longer than the licence allows.</summary>
    CheckOverdue,

    /// <summary>The server refused this PC: licence suspended or cancelled, or PC released.</summary>
    SwitchedOff,
}

/// <summary>What the shop may no longer do.</summary>
public enum LicenceBlock
{
    /// <summary>Everything works.</summary>
    None,

    /// <summary>No new sales and invoices; everything else works.</summary>
    Selling,

    /// <summary>Nothing is saved any more except closing the till; everything can be read, printed and backed up.</summary>
    Writing,
}

/// <summary>The terms the licence was sold with, as signed by the server.</summary>
public sealed class LicenceTerms
{
    /// <summary>The name of the plan.</summary>
    public string PlanName { get; set; }

    /// <summary>The end date, or null for a licence without end.</summary>
    public DateTimeOffset? EndsAt { get; set; }

    /// <summary>What happens afterwards: <c>warn_only</c>, <c>block_selling</c> or <c>read_only</c>.</summary>
    public string ExpiryMode { get; set; }

    /// <summary>The days after the end date before that happens.</summary>
    public int GraceDays { get; set; }

    /// <summary>The days this PC may work without reaching the server.</summary>
    public int OfflineDays { get; set; }

    /// <summary>When the server last confirmed the licence, by the server's own clock.</summary>
    public DateTimeOffset ConfirmedAt { get; set; }
}

/// <summary>
/// The one place that decides what a licence allows (ADR 0006, ADR 0026). Pure arithmetic on dates: no file, no network.
/// It never decides anything about data: whatever the state, the shop can read, print and back up everything.
/// </summary>
public sealed class LicenceState
{
    /// <summary>How long a new shop works before it must be activated.</summary>
    public const int TrialDays = 30;

    private const int EndNoticeDays = 30;
    private const int CheckNoticeDays = 7;

    private LicenceState(LicencePhase phase, LicenceBlock block, int? daysLeft = null)
    {
        Phase = phase;
        Block = block;
        DaysLeft = daysLeft;
    }

    /// <summary>Where the licence stands.</summary>
    public LicencePhase Phase { get; }

    /// <summary>What is blocked.</summary>
    public LicenceBlock Block { get; }

    /// <summary>The days left before the next step, or null when no countdown runs.</summary>
    public int? DaysLeft { get; }

    /// <summary>The state of a shop that is not activated.</summary>
    /// <param name="shopSince">When the shop was created, or null while there is none.</param>
    /// <param name="now">The present moment.</param>
    public static LicenceState NotActivated(DateTimeOffset? shopSince, DateTimeOffset now)
    {
        var end = (shopSince ?? now).AddDays(TrialDays);
        return now < end ? new LicenceState(LicencePhase.Trial, LicenceBlock.None, DaysUntil(end, now)) : new LicenceState(LicencePhase.TrialOver, LicenceBlock.Selling);
    }

    /// <summary>The state of a build for testers, or null once its last day has passed.</summary>
    /// <param name="until">The moment it ends.</param>
    /// <param name="now">The present moment.</param>
    public static LicenceState ForTesters(DateTimeOffset until, DateTimeOffset now) =>
        now < until ? new LicenceState(LicencePhase.Tester, LicenceBlock.None, DaysUntil(until, now)) : null;

    /// <summary>The state of an activated PC.</summary>
    /// <param name="terms">The signed terms.</param>
    /// <param name="isSwitchedOff">True when the server refused this PC the last time it was asked.</param>
    /// <param name="now">The present moment.</param>
    public static LicenceState Activated(LicenceTerms terms, bool isSwitchedOff, DateTimeOffset now)
    {
        var block = BlockOf(terms.ExpiryMode);
        if (isSwitchedOff)
        {
            return new LicenceState(LicencePhase.SwitchedOff, block);
        }

        var graceEnd = terms.EndsAt?.AddDays(terms.GraceDays);
        if (graceEnd <= now)
        {
            return new LicenceState(LicencePhase.Ended, block);
        }

        var checkEnd = terms.ConfirmedAt.AddDays(terms.OfflineDays);
        if (checkEnd <= now)
        {
            return new LicenceState(LicencePhase.CheckOverdue, block);
        }

        if (terms.EndsAt <= now)
        {
            return new LicenceState(LicencePhase.Grace, LicenceBlock.None, DaysUntil(graceEnd.Value, now));
        }

        if (DaysUntil(checkEnd, now) < CheckNoticeDays && terms.OfflineDays >= CheckNoticeDays)
        {
            return new LicenceState(LicencePhase.CheckNeeded, LicenceBlock.None, DaysUntil(checkEnd, now));
        }

        return terms.EndsAt is { } end && DaysUntil(end, now) <= EndNoticeDays
            ? new LicenceState(LicencePhase.EndingSoon, LicenceBlock.None, DaysUntil(end, now))
            : new LicenceState(LicencePhase.Active, LicenceBlock.None);
    }

    private static LicenceBlock BlockOf(string expiryMode) => expiryMode switch
    {
        "warn_only" => LicenceBlock.None,
        "read_only" => LicenceBlock.Writing,
        _ => LicenceBlock.Selling,
    };

    private static int DaysUntil(DateTimeOffset end, DateTimeOffset now) => (int)Math.Ceiling((end - now).TotalDays);
}
