using Facturation.Platform.Ipc;

namespace Facturation.App.Services.Client;

/// <summary>Error codes that only the App itself can produce (the service never sends these).</summary>
public static class ClientErrors
{
    /// <summary>The service could not be reached; the request was never delivered, so nothing was changed.</summary>
    public const string ServiceUnreachable = "service_unreachable";

    /// <summary>The request was delivered but the answer was lost. It may have been saved. Resend with the SAME command id.</summary>
    public const string OutcomeUnknown = "outcome_unknown";
}

/// <summary>The outcome of one request: success, or an error code to turn into a French message. Never an exception.</summary>
public class ClientResult
{
    /// <summary>True when the service did what was asked.</summary>
    public bool Ok { get; protected set; }

    /// <summary>Why it did not (a service code or a <see cref="ClientErrors"/> code). Null on success.</summary>
    public string ErrorCode { get; protected set; }

    /// <summary>When the account is locked: whole minutes to wait.</summary>
    public int RetryAfterMinutes { get; protected set; }

    /// <summary>The raw JSON body of the answer, if any (also present on some refusals, for example the versions on a version mismatch).</summary>
    public string RawBody { get; protected set; }

    /// <summary>A success, optionally with the answer's raw JSON body.</summary>
    public static ClientResult Success(string rawBody = null) => new() { Ok = true, RawBody = rawBody };

    /// <summary>A failure with a code.</summary>
    public static ClientResult Failure(string errorCode, int retryAfterMinutes = 0, string rawBody = null) =>
        new() { Ok = false, ErrorCode = errorCode, RetryAfterMinutes = retryAfterMinutes, RawBody = rawBody };

    /// <summary>Reads the refusal's body as <typeparamref name="T"/>, or returns null when there is none.</summary>
    public T BodyAs<T>()
        where T : class
    {
        return string.IsNullOrEmpty(RawBody) ? null : WireJson.Read<T>(RawBody);
    }
}

/// <summary>A <see cref="ClientResult"/> that carries data when it succeeded.</summary>
/// <typeparam name="T">The kind of data.</typeparam>
public sealed class ClientResult<T> : ClientResult
    where T : class
{
    /// <summary>The data of a successful answer. Null on failure.</summary>
    public T Value { get; private set; }

    /// <summary>A success with data.</summary>
    public static ClientResult<T> Success(T value) => new() { Ok = true, Value = value };

    /// <summary>A failure with a code.</summary>
    public static new ClientResult<T> Failure(string errorCode, int retryAfterMinutes = 0, string rawBody = null) =>
        new() { Ok = false, ErrorCode = errorCode, RetryAfterMinutes = retryAfterMinutes, RawBody = rawBody };
}
