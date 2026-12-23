using System;

namespace Facturation.Data.Keys;

/// <summary>
/// The database key cannot be obtained (missing, damaged, or the recovery code is wrong).
/// The caller must stop and must NOT create a new database: an existing shop database is never replaced (test E02).
/// </summary>
public sealed class KeyUnavailableException : Exception
{
    /// <summary>Creates the exception with a message that is safe to log (it never contains a key).</summary>
    public KeyUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the lower-level cause.</summary>
    public KeyUnavailableException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
