using System.Linq;

namespace Facturation.Core.Security;

/// <summary>
/// What a sign-in secret must look like. Owners and managers use a password; cashiers use a short PIN, which is quick at the counter
/// and is protected by the lockout instead of by length (decided with the owner on 2026-12-23).
/// </summary>
public sealed class CredentialPolicy
{
    /// <summary>The secret is too short for a password.</summary>
    public const string TooShort = "password_too_short";

    /// <summary>A cashier's PIN must be 4 to 6 digits and nothing else.</summary>
    public const string PinMustBeDigits = "pin_must_be_4_to_6_digits";

    /// <summary>The PIN is too easy to guess (one digit repeated, or a straight run like 1234).</summary>
    public const string PinTooEasy = "pin_too_easy";

    /// <summary>A username must be 3 to 32 letters, digits, dots, dashes or underscores.</summary>
    public const string InvalidUsername = "invalid_username";

    private readonly SecuritySettings _settings;

    /// <summary>Creates the policy from the shop's security settings.</summary>
    public CredentialPolicy(SecuritySettings settings)
    {
        _settings = settings;
    }

    /// <summary>Returns null when <paramref name="secret"/> is acceptable for <paramref name="role"/>, otherwise the error code.</summary>
    public string Check(Role role, string secret)
    {
        secret ??= string.Empty;
        return role == Role.Cashier ? CheckPin(secret) : CheckPassword(secret);
    }

    /// <summary>Returns null when <paramref name="username"/> is acceptable, otherwise <see cref="InvalidUsername"/>.</summary>
    public string CheckUsername(string username)
    {
        var ok = username != null && username.Length >= 3 && username.Length <= 32 &&
                 username.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_');
        return ok ? null : InvalidUsername;
    }

    private string CheckPassword(string secret) => secret.Length >= _settings.PasswordMinLength ? null : TooShort;

    private string CheckPin(string pin)
    {
        var isDigits = pin.Length >= _settings.PinMinDigits && pin.Length <= _settings.PinMaxDigits && pin.All(c => c >= '0' && c <= '9');
        if (!isDigits)
        {
            return PinMustBeDigits;
        }

        return IsRepeated(pin) || IsStraightRun(pin) ? PinTooEasy : null;
    }

    private static bool IsRepeated(string pin) => pin.All(c => c == pin[0]);

    private static bool IsStraightRun(string pin)
    {
        var step = pin[1] - pin[0];
        return (step == 1 || step == -1) && Enumerable.Range(1, pin.Length - 1).All(i => pin[i] - pin[i - 1] == step);
    }
}
