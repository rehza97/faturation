using System.Security.Cryptography;
using System.Text;

namespace Facturation.Data.Keys;

/// <summary>
/// The recovery code the owner keeps on paper. It is 32 random bytes written in Base32 (letters A-Z and digits 2-7),
/// in groups of 4 characters, followed by a 4-character check group so a typing mistake is caught before anything is decrypted.
/// Example shape: <c>ABCD-EFGH-... (13 groups) -CHEK</c>.
/// </summary>
public static class RecoveryCode
{
    /// <summary>Number of secret bytes behind a code.</summary>
    public const int SecretLength = 32;

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int SecretChars = 52; // 32 bytes = 256 bits = 51.2 groups of 5 bits, rounded up
    private const int CheckChars = 4;

    /// <summary>Makes a new random secret.</summary>
    public static byte[] NewSecret()
    {
        var secret = new byte[SecretLength];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(secret);
        return secret;
    }

    /// <summary>Writes a secret as the text the owner will see.</summary>
    public static string Format(byte[] secret)
    {
        var text = Encode(secret) + CheckText(secret);
        var grouped = new StringBuilder();
        for (var i = 0; i < text.Length; i += 4)
        {
            if (i > 0)
            {
                grouped.Append('-');
            }

            grouped.Append(text, i, 4);
        }

        return grouped.ToString();
    }

    /// <summary>
    /// Reads what the owner typed (case, dashes and spaces do not matter).
    /// Returns false when the length, a character or the check group is wrong.
    /// </summary>
    public static bool TryParse(string typed, out byte[] secret)
    {
        secret = null;
        if (typed == null)
        {
            return false;
        }

        var text = typed.Replace("-", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();
        if (text.Length != SecretChars + CheckChars)
        {
            return false;
        }

        var decoded = Decode(text.Substring(0, SecretChars));
        if (decoded == null || text.Substring(SecretChars) != CheckText(decoded))
        {
            return false;
        }

        secret = decoded;
        return true;
    }

    private static string CheckText(byte[] secret)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(secret);
        var builder = new StringBuilder();
        for (var i = 0; i < CheckChars; i++)
        {
            builder.Append(Alphabet[hash[i] & 31]);
        }

        return builder.ToString();
    }

    private static string Encode(byte[] secret)
    {
        var builder = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var value in secret)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                builder.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }

            buffer &= (1 << bits) - 1;
        }

        if (bits > 0)
        {
            builder.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return builder.ToString();
    }

    private static byte[] Decode(string text)
    {
        var secret = new byte[SecretLength];
        var buffer = 0;
        var bits = 0;
        var index = 0;
        foreach (var character in text)
        {
            var value = Alphabet.IndexOf(character);
            if (value < 0)
            {
                return null;
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                secret[index++] = (byte)((buffer >> (bits - 8)) & 255);
                bits -= 8;
                buffer &= (1 << bits) - 1;
            }
        }

        // The last character carries 4 unused bits; a genuine code has them at zero.
        return index == SecretLength && buffer == 0 ? secret : null;
    }
}
