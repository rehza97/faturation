using System;

namespace Facturation.Platform.Time;

/// <summary>
/// The only way code asks "what time is it?". Tests replace it with a fake so time-dependent rules are exact.
/// (Business-day and clock-rollback rules, blueprint 7.11 and test E22, are built on top of this in a later phase.)
/// </summary>
public interface IClock
{
    /// <summary>The current moment, in UTC.</summary>
    DateTimeOffset UtcNow { get; }
}

/// <summary>The real clock.</summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
