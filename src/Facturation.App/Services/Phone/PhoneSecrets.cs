using System.Linq;
using System.Security.Cryptography;

namespace Facturation.App.Services.Phone;

/// <summary>Random texts for the network name, its password and the address of the page.</summary>
internal static class PhoneSecrets
{
    /// <summary>32 signs that nobody confuses, in case the password must be typed.</summary>
    private const string Signs = "abcdefghjkmnpqrstuvwxyz23456789x";

    /// <summary>A random text nobody can guess when it is long enough.</summary>
    internal static string Text(int length)
    {
        var bytes = new byte[length];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        return new string(bytes.Select(b => Signs[b % Signs.Length]).ToArray());
    }
}
