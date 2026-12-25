namespace Facturation.Contracts.Rpc;

/// <summary>
/// The error codes a screen can receive. They are the same words the service uses inside; a test checks they have not drifted apart.
/// A screen turns each code into French text; it never shows the code itself.
/// </summary>
public static class RpcErrors
{
    /// <summary>The screen is too old (or too new) for this service. Show the update message.</summary>
    public const string ClientIncompatible = "client_incompatible";

    /// <summary>The thing asked for does not exist (an unknown invoice identifier).</summary>
    public const string NotFound = "not_found";

    /// <summary>The message could not be understood.</summary>
    public const string BadRequest = "bad_request";

    /// <summary>The operation name is not on the fixed list.</summary>
    public const string UnknownOperation = "unknown_operation";

    /// <summary>Something broke inside the service; nothing was saved and the problem was reported.</summary>
    public const string InternalError = "internal_error";

    /// <summary>The session does not exist (signed out, or the service restarted).</summary>
    public const string SessionInvalid = "session_invalid";

    /// <summary>The session was idle too long, or reached its maximum length.</summary>
    public const string SessionExpired = "session_expired";

    /// <summary>The user was deactivated while signed in.</summary>
    public const string UserDisabled = "user_disabled";

    /// <summary>Wrong name or wrong password or PIN.</summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Too many wrong answers; see the retry minutes.</summary>
    public const string AccountLocked = "account_locked";

    /// <summary>Too many wrong answers on this PC over all names; see the retry minutes.</summary>
    public const string TooManyAttempts = "too_many_attempts";

    /// <summary>The recovery code or the owner's name is not right.</summary>
    public const string RecoveryRefused = "recovery_refused";

    /// <summary>The recovery code is right, but the shop has several owners and no name was typed.</summary>
    public const string OwnerNameNeeded = "owner_name_needed";

    /// <summary>The person must first choose an own password or PIN in place of the one the owner gave.</summary>
    public const string SecretChangeNeeded = "secret_change_needed";

    /// <summary>The user was deactivated.</summary>
    public const string AccountDisabled = "account_disabled";

    /// <summary>The signed-in role may not do this.</summary>
    public const string PermissionDenied = "permission_denied";

    /// <summary>The shop already exists; first-run cannot be repeated.</summary>
    public const string AlreadySetUp = "already_set_up";

    /// <summary>There is no recovery code waiting to be confirmed.</summary>
    public const string NoRecoveryCodePending = "no_recovery_code_pending";

    /// <summary>The same command id was sent with different content, by another person, or from another PC.</summary>
    public const string CommandIdReused = "command_id_reused";
}
