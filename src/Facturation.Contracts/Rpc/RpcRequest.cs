namespace Facturation.Contracts.Rpc;

/// <summary>
/// One message from a screen to the service. It never says WHO the person is or what role they have: only the session token,
/// from which the service looks the person up itself. The details of the operation travel in <see cref="Body"/> as JSON.
/// </summary>
public sealed class RpcRequest
{
    /// <summary>The version of the conversation this screen speaks (<see cref="RpcVersion.Current"/> of the screen's build).</summary>
    public int RpcVersion { get; set; }

    /// <summary>One of the names in <see cref="RpcOperations"/>.</summary>
    public string Operation { get; set; }

    /// <summary>The session token received at sign-in. Empty for operations that need no sign-in.</summary>
    public string SessionToken { get; set; }

    /// <summary>The operation's details as JSON text (one of the Body classes), or empty.</summary>
    public string Body { get; set; }
}
