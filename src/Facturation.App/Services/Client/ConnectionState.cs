namespace Facturation.App.Services.Client;

/// <summary>What the screens know about the link to the service. Shown in the status bar.</summary>
public enum ConnectionState
{
    /// <summary>No conversation yet, or the last attempt is still running.</summary>
    Connecting,

    /// <summary>The last request got an answer.</summary>
    Connected,

    /// <summary>The service could not be reached. Nothing that was asked has been done.</summary>
    Disconnected,

    /// <summary>A change was sent but the answer never came back. It may or may not have been saved (tests E121 E122).</summary>
    OutcomeUnknown,
}
