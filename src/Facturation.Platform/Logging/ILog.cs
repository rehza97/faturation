using System;

namespace Facturation.Platform.Logging;

/// <summary>Writes diagnostic messages. Implementations must never throw and never write secrets.</summary>
public interface ILog
{
    /// <summary>Normal events worth knowing (service started, backup finished).</summary>
    void Info(string message);

    /// <summary>Something unexpected that was handled.</summary>
    void Warn(string message, Exception exception = null);

    /// <summary>Something failed.</summary>
    void Error(string message, Exception exception = null);
}

/// <summary>A log that discards everything. Used in tests and as a safe default.</summary>
public sealed class NullLog : ILog
{
    /// <summary>The shared instance.</summary>
    public static readonly NullLog Instance = new();

    /// <inheritdoc />
    public void Info(string message)
    {
    }

    /// <inheritdoc />
    public void Warn(string message, Exception exception = null)
    {
    }

    /// <inheritdoc />
    public void Error(string message, Exception exception = null)
    {
    }
}
