using System;

namespace Facturation.Core.Security;

/// <summary>
/// Every number that controls sign-in, in one place, so a rule change is one edit and the tests read the same values the service uses.
/// The defaults were chosen with the owner on 2026-12-23 (docs/adr/0012-users-and-sign-in.md).
/// </summary>
public sealed class SecuritySettings
{
    /// <summary>The normal values used by the real service.</summary>
    public static SecuritySettings Default { get; } = new();

    /// <summary>A session ends after this long without any request (the timer restarts on every request).</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>A session ends after this long no matter how busy it is.</summary>
    public TimeSpan MaxSessionLength { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Wrong answers in a row before the account is locked (test E05).</summary>
    public int LockoutThreshold { get; set; } = 5;

    /// <summary>How long the first lockout lasts. Each following lockout doubles it.</summary>
    public TimeSpan FirstLockout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The longest a lockout can become.</summary>
    public TimeSpan MaxLockout { get; set; } = TimeSpan.FromMinutes(60);

    /// <summary>Wrong answers over all names together before this PC has to wait.</summary>
    public int MostWrongOnThisPc { get; set; } = 30;

    /// <summary>The time in which those wrong answers are counted.</summary>
    public TimeSpan WrongOnThisPcWindow { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Shortest password for an owner or a manager.</summary>
    public int PasswordMinLength { get; set; } = 8;

    /// <summary>Fewest digits in a cashier's PIN.</summary>
    public int PinMinDigits { get; set; } = 4;

    /// <summary>Most digits in a cashier's PIN.</summary>
    public int PinMaxDigits { get; set; } = 6;
}
