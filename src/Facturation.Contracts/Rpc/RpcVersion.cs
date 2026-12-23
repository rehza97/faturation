namespace Facturation.Contracts.Rpc;

/// <summary>
/// The version of the conversation between the screens and the service. Change <see cref="Current"/> whenever a message changes shape;
/// raise <see cref="MinimumClient"/> when old screens must be refused (tests E63 E128).
/// </summary>
public static class RpcVersion
{
    /// <summary>The version this build speaks.</summary>
    public const int Current = 1;

    /// <summary>The oldest screen version the service still accepts.</summary>
    public const int MinimumClient = 1;
}
