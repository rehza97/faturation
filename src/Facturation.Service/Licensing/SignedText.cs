using System;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Facturation.Service.Licensing;

/// <summary>Checks that a text was signed by the server (Ed25519) and not changed since.</summary>
public static class SignedText
{
    private const int KeyLength = 32;

    /// <summary>True when the signature fits. A malformed key or signature is simply not valid.</summary>
    /// <param name="text">The text, exactly as received.</param>
    /// <param name="signature">The signature as base64.</param>
    /// <param name="publicKey">The server's public key as base64.</param>
    public static bool IsValid(string text, string signature, string publicKey)
    {
        if (text == null || signature == null || publicKey == null)
        {
            return false;
        }

        try
        {
            var key = Convert.FromBase64String(publicKey);
            if (key.Length != KeyLength)
            {
                return false;
            }

            var bytes = Encoding.UTF8.GetBytes(text);
            var signer = new Ed25519Signer();
            signer.Init(false, new Ed25519PublicKeyParameters(key, 0));
            signer.BlockUpdate(bytes, 0, bytes.Length);
            return signer.VerifySignature(Convert.FromBase64String(signature));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return false;
        }
    }
}
