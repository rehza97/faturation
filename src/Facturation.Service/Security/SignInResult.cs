using System;
using Facturation.Core;

namespace Facturation.Service.Security;

/// <summary>The answer to a sign-in attempt.</summary>
public sealed class SignInResult
{
    /// <summary>Wrong name or wrong secret. The same answer for both, so the screen cannot be used to find out which names exist.</summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Too many wrong answers; try again after <see cref="RetryAfterMinutes"/>.</summary>
    public const string AccountLocked = "account_locked";

    /// <summary>The user was deactivated.</summary>
    public const string AccountDisabled = "account_disabled";

    private SignInResult()
    {
    }

    /// <summary>True when the person is signed in and <see cref="Token"/> is set.</summary>
    public bool Succeeded => ErrorCode == null;

    /// <summary>Why it was refused, or null on success.</summary>
    public string ErrorCode { get; private set; }

    /// <summary>When locked: whole minutes to wait (rounded up).</summary>
    public int RetryAfterMinutes { get; private set; }

    /// <summary>The session token to send with every later request.</summary>
    public string Token { get; private set; }

    /// <summary>The signed-in user.</summary>
    public Guid UserId { get; private set; }

    /// <summary>The user's name as stored (letter case as it was created).</summary>
    public string Username { get; private set; }

    /// <summary>The user's shop.</summary>
    public Guid ShopId { get; private set; }

    /// <summary>What the user may do.</summary>
    public Role Role { get; private set; }

    /// <summary>A successful sign-in.</summary>
    public static SignInResult Success(string token, Guid userId, string username, Guid shopId, Role role) =>
        new() { Token = token, UserId = userId, Username = username, ShopId = shopId, Role = role };

    /// <summary>A refusal with a code.</summary>
    public static SignInResult Refused(string errorCode, int retryAfterMinutes = 0) =>
        new() { ErrorCode = errorCode, RetryAfterMinutes = retryAfterMinutes };
}
