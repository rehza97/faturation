using System.Linq;
using System.Security.Cryptography;

namespace Facturation.Data.Keys;

/// <summary>
/// The database key locked with the recovery code instead of with this PC, so a replacement PC can still open the data.
/// Layout of the bytes: magic "FRW1", 16 salt, 16 IV, the encrypted key, 32 integrity tag.
/// The recovery secret is stretched with PBKDF2 (slow on purpose, against guessing), the key is encrypted with AES-256-CBC,
/// and an HMAC-SHA256 over everything is checked BEFORE decrypting, so a wrong code or a damaged file is refused cleanly.
/// </summary>
public static class RecoveryWrap
{
    private const int Rounds = 200000;
    private const int SaltLength = 16;
    private const int IvLength = 16;
    private const int TagLength = 32;
    private static readonly byte[] Magic = { (byte)'F', (byte)'R', (byte)'W', (byte)'1' };

    /// <summary>Locks <paramref name="databaseKey"/> with <paramref name="recoverySecret"/>.</summary>
    public static byte[] Wrap(byte[] databaseKey, byte[] recoverySecret)
    {
        var salt = RandomBytes(SaltLength);
        var iv = RandomBytes(IvLength);
        DeriveKeys(recoverySecret, salt, out var encryptionKey, out var tagKey);

        byte[] encrypted;
        using (var aes = Aes.Create())
        {
            aes.Key = encryptionKey;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            using var encryptor = aes.CreateEncryptor();
            encrypted = encryptor.TransformFinalBlock(databaseKey, 0, databaseKey.Length);
        }

        var body = Magic.Concat(salt).Concat(iv).Concat(encrypted).ToArray();
        return body.Concat(Tag(tagKey, body)).ToArray();
    }

    /// <summary>
    /// Unlocks the database key. Throws <see cref="CryptographicException"/> when the code is wrong or the bytes were changed;
    /// the message never contains secret material.
    /// </summary>
    public static byte[] Unwrap(byte[] wrapped, byte[] recoverySecret)
    {
        var minimum = Magic.Length + SaltLength + IvLength + 16 + TagLength;
        if (wrapped == null || wrapped.Length < minimum || !wrapped.Take(Magic.Length).SequenceEqual(Magic))
        {
            throw new CryptographicException("The recovery data is damaged or not recognised.");
        }

        var salt = wrapped.Skip(Magic.Length).Take(SaltLength).ToArray();
        var iv = wrapped.Skip(Magic.Length + SaltLength).Take(IvLength).ToArray();
        var body = wrapped.Take(wrapped.Length - TagLength).ToArray();
        var tag = wrapped.Skip(wrapped.Length - TagLength).ToArray();
        var cipherStart = Magic.Length + SaltLength + IvLength;

        DeriveKeys(recoverySecret, salt, out var encryptionKey, out var tagKey);
        if (!SameBytes(tag, Tag(tagKey, body)))
        {
            throw new CryptographicException("The recovery code is wrong or the recovery data was changed.");
        }

        using var aes = Aes.Create();
        aes.Key = encryptionKey;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        using var decryptor = aes.CreateDecryptor();
        return decryptor.TransformFinalBlock(body, cipherStart, body.Length - cipherStart);
    }

    private static void DeriveKeys(byte[] secret, byte[] salt, out byte[] encryptionKey, out byte[] tagKey)
    {
        using var derive = new Rfc2898DeriveBytes(secret, salt, Rounds, HashAlgorithmName.SHA256);
        var material = derive.GetBytes(64);
        encryptionKey = material.Take(32).ToArray();
        tagKey = material.Skip(32).ToArray();
    }

    private static byte[] Tag(byte[] tagKey, byte[] body)
    {
        using var hmac = new HMACSHA256(tagKey);
        return hmac.ComputeHash(body);
    }

    /// <summary>Compares without stopping at the first difference, so timing reveals nothing.</summary>
    private static bool SameBytes(byte[] a, byte[] b)
    {
        var difference = a.Length ^ b.Length;
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            difference |= a[i] ^ b[i];
        }

        return difference == 0;
    }

    private static byte[] RandomBytes(int count)
    {
        var bytes = new byte[count];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        return bytes;
    }
}
