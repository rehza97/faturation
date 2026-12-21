using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Facturation.Platform.Reporting;

/// <summary>
/// Removes SECRETS (passwords, keys, tokens, activation keys) from anything that is logged or reported.
/// Personal values such as a customer name or an amount are deliberately NOT removed: support needs them to reproduce a bug
/// (docs/adr/0006-product-policies.md, policy 4). The cloud server applies the same rules again; this is the first line of defence
/// so secrets never even leave the PC.
/// Over-redacting is the safe direction, so the rules are broad.
/// </summary>
public static class SecretRedactor
{
    /// <summary>What a removed secret is replaced with.</summary>
    public const string Redacted = "[redacted]";

    // A field name is split into words ("apiKey" -> api, Key; "pairing_code" -> pairing, code); any secret word marks it secret.
    private static readonly HashSet<string> SecretWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwd", "pwd", "secret", "token", "authorization", "credential", "otp", "pin",
        "pairing", "activation", "recovery", "key", "apikey", "signature",
    };

    private static readonly Regex WordSplit = new(@"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+", RegexOptions.Compiled);

    // "password=abc", "token: xyz", "api_key = 'q'" -> keeps the name, hides the value.
    private static readonly Regex Assignment = new(
        @"\b(?<name>password|passwd|pwd|secret|token|api[_-]?key|authorization|pin|otp|pairing[_-]?code|activation[_-]?(?:secret|key)|recovery[_-]?key)\b(?<sep>\s*[:=]\s*)(?<value>""[^""]*""|'[^']*'|\S+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Bearer = new(@"\bBearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // An activation key looks like "<guid>.<secret>" (see docs/LICENSING_API.md); hide it even when it appears with no label.
    private static readonly Regex ActivationKey = new(@"\b[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}\.[A-Za-z0-9_-]{16,}", RegexOptions.Compiled);

    /// <summary>True when a field name suggests it holds a secret.</summary>
    public static bool IsSecretName(string name)
    {
        foreach (Match word in WordSplit.Matches(name ?? string.Empty))
        {
            if (SecretWords.Contains(word.Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes secrets from free text. Everything else is kept.</summary>
    public static string RedactText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        text = Bearer.Replace(text, "Bearer " + Redacted);
        text = ActivationKey.Replace(text, Redacted);
        return Assignment.Replace(text, "${name}${sep}" + Redacted);
    }

    /// <summary>Cuts a value to at most <paramref name="max"/> characters.</summary>
    public static string Truncate(string value, int max)
    {
        value ??= string.Empty;
        return value.Length <= max ? value : value.Substring(0, max);
    }

    /// <summary>Redacts secrets, then cuts to the length the server accepts (a too-long field would make the server reject the whole report).</summary>
    public static string Clean(string value, int max) => Truncate(RedactText(value), max);
}
