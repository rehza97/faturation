using System;
using Facturation.Core;

namespace Facturation.Data.Repositories;

/// <summary>One row of the user table, as the sign-in code needs it.</summary>
public sealed class UserRecord
{
    /// <summary>The user's identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>The shop the user belongs to.</summary>
    public Guid ShopId { get; set; }

    /// <summary>The name typed at sign-in (letter case is kept for display, ignored for matching).</summary>
    public string Username { get; set; }

    /// <summary>The salted hash of the secret. Never the secret itself.</summary>
    public string PasswordHash { get; set; }

    /// <summary>What the user may do.</summary>
    public Role Role { get; set; }

    /// <summary>False once the user is deactivated. The row and the history stay.</summary>
    public bool Active { get; set; }

    /// <summary>Wrong answers in a row since the last success or the last lockout.</summary>
    public int FailedCount { get; set; }

    /// <summary>How many times the account has been locked; decides how long the next lockout lasts.</summary>
    public int LockoutLevel { get; set; }

    /// <summary>The account refuses sign-in until this moment, or null when it is not locked.</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    /// <summary>True while the person still uses a secret that the owner chose: they must choose their own before anything else.</summary>
    public bool MustChange { get; set; }
}
