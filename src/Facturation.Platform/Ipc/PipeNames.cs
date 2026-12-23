using System;

namespace Facturation.Platform.Ipc;

/// <summary>The name of the pipe the screens use to reach the service.</summary>
public static class PipeNames
{
    /// <summary>The real name. The "v1" belongs to the protocol: a future incompatible protocol would use a new pipe.</summary>
    public const string Default = "Facturation.Service.v1";

    /// <summary>
    /// A developer or a test may set FACTURATION_PIPE_NAME to use a private pipe, so a test run never meets a real service on the same PC.
    /// The installed Windows service never calls this; it always uses <see cref="Default"/>.
    /// </summary>
    public static string FromEnvironmentOrDefault()
    {
        var name = Environment.GetEnvironmentVariable("FACTURATION_PIPE_NAME");
        return string.IsNullOrWhiteSpace(name) ? Default : name.Trim();
    }
}
