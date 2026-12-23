namespace Facturation.Contracts.Rpc;

/// <summary>The service's answer. Success carries data in <see cref="Body"/>; a refusal carries an error code. Never an exception.</summary>
public sealed class RpcResponse
{
    /// <summary>True when the operation worked.</summary>
    public bool Ok { get; set; }

    /// <summary>One of the codes in <see cref="RpcErrors"/>, or a business code from a command (for example <c>username_taken</c>). Empty on success.</summary>
    public string ErrorCode { get; set; }

    /// <summary>When the account is locked: whole minutes to wait.</summary>
    public int RetryAfterMinutes { get; set; }

    /// <summary>The answer's data as JSON text (one of the Info classes), or empty.</summary>
    public string Body { get; set; }
}
