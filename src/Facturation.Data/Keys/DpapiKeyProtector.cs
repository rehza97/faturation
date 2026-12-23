using System.Security.Cryptography;
using System.Text;

namespace Facturation.Data.Keys;

/// <summary>
/// Windows DPAPI in machine scope: any program on this PC could ask Windows to unlock the data, but a copy taken to another PC
/// cannot be unlocked at all. The data folder permissions (SYSTEM and Administrators only) decide who can read the file.
/// A fixed extra value ("entropy") is mixed in so a blob made by another program is not accepted by mistake.
/// </summary>
public sealed class DpapiKeyProtector : IKeyProtector
{
    private const string DefaultPurpose = "Facturation.DatabaseKey.v1";

    private readonly byte[] _entropy;

    /// <summary>Uses the standard purpose text, the one production always uses.</summary>
    public DpapiKeyProtector()
        : this(DefaultPurpose)
    {
    }

    /// <summary>Uses a different purpose text. Only tests do this, to imitate a blob that this installation cannot read.</summary>
    public DpapiKeyProtector(string purpose)
    {
        _entropy = Encoding.UTF8.GetBytes(purpose);
    }

    /// <inheritdoc />
    public byte[] Protect(byte[] secret) => ProtectedData.Protect(secret, _entropy, DataProtectionScope.LocalMachine);

    /// <inheritdoc />
    public byte[] Unprotect(byte[] locked) => ProtectedData.Unprotect(locked, _entropy, DataProtectionScope.LocalMachine);
}
