using System;
using System.Security.Cryptography;
using System.Text;

namespace Facturation.Service.Security;

/// <summary>
/// Turns a password or PIN into a salted, slow hash that is safe to store, and checks a typed secret against a stored hash.
/// Method: PBKDF2 with SHA-256 (built into .NET Framework 4.8). Stored text: <c>pbkdf2-sha256$rounds$salt$hash</c>, so the rounds can be
/// raised later and old hashes still verify. The number of rounds is a constructor argument only so that tests can use a small one.
/// </summary>
public sealed class PasswordHasher
{
    /// <summary>
    /// Rounds used by the real service. Measured on the development PC (.NET Framework 4.8 is slow at this): 100 000 rounds take about
    /// 0.27 s, 600 000 take about 1.7 s, which a cashier would feel at every sign-in. Raise it if the slowest shop PC is fast enough:
    /// old hashes keep working because each stored hash records its own rounds. See docs/adr/0012-users-and-sign-in.md.
    /// </summary>
    public const int DefaultRounds = 100000;

    private const string Prefix = "pbkdf2-sha256";
    private const int SaltLength = 16;
    private const int HashLength = 32;
    private const int MaxAcceptedRounds = 10000000;

    private readonly int _rounds;

    /// <summary>Creates a hasher that makes new hashes with <paramref name="rounds"/> rounds.</summary>
    public PasswordHasher(int rounds = DefaultRounds)
    {
        _rounds = rounds;
    }

    /// <summary>Makes the stored form of <paramref name="secret"/>, with a fresh random salt each time.</summary>
    public string Hash(string secret)
    {
        var salt = new byte[SaltLength];
        using (var random = RandomNumberGenerator.Create())
        {
            random.GetBytes(salt);
        }

        var hash = Derive(secret, salt, _rounds);
        return string.Join("$", Prefix, _rounds, Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    /// <summary>True when <paramref name="secret"/> matches <paramref name="stored"/>. A damaged or unrecognised stored text never matches.</summary>
    public bool Verify(string secret, string stored)
    {
        if (!TryParse(stored, out var rounds, out var salt, out var expected))
        {
            return false;
        }

        return SameBytes(Derive(secret ?? string.Empty, salt, rounds), expected);
    }

    /// <summary>True when the stored hash was made with fewer rounds than this hasher uses now, so it should be remade at the next sign-in.</summary>
    public bool NeedsRehash(string stored) => !TryParse(stored, out var rounds, out _, out _) || rounds < _rounds;

    private static bool TryParse(string stored, out int rounds, out byte[] salt, out byte[] hash)
    {
        rounds = 0;
        salt = null;
        hash = null;
        var parts = stored?.Split('$');
        if (parts == null || parts.Length != 4 || parts[0] != Prefix)
        {
            return false;
        }

        try
        {
            rounds = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            salt = Convert.FromBase64String(parts[2]);
            hash = Convert.FromBase64String(parts[3]);
        }
        catch (Exception ex) when (ex is FormatException || ex is OverflowException)
        {
            return false;
        }

        // The rounds come from stored text: refuse absurd values so a damaged row cannot make a sign-in run for minutes.
        return rounds > 0 && rounds <= MaxAcceptedRounds && salt.Length > 0 && hash.Length == HashLength;
    }

    private static byte[] Derive(string secret, byte[] salt, int rounds)
    {
        using var derive = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(secret), salt, rounds, HashAlgorithmName.SHA256);
        return derive.GetBytes(HashLength);
    }

    /// <summary>Compares without stopping at the first difference, so the time taken reveals nothing about the secret.</summary>
    private static bool SameBytes(byte[] a, byte[] b)
    {
        var difference = a.Length ^ b.Length;
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            difference |= a[i] ^ b[i];
        }

        return difference == 0;
    }
}
