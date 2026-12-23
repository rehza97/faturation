using System.Security.Cryptography;

namespace Facturation.Data.Keys;

/// <summary>
/// Locks a small secret so that only this machine can unlock it again.
/// The real implementation is <see cref="DpapiKeyProtector"/>; tests use a second instance with other settings to play "another PC".
/// </summary>
public interface IKeyProtector
{
    /// <summary>Returns the locked form of <paramref name="secret"/>. Safe to write to disk.</summary>
    byte[] Protect(byte[] secret);

    /// <summary>Returns the original secret. Throws <see cref="CryptographicException"/> if this machine cannot unlock it.</summary>
    byte[] Unprotect(byte[] locked);
}
