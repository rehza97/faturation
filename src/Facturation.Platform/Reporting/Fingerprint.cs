using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Facturation.Platform.Reporting;

/// <summary>
/// Computes the "same bug" identifier. Two errors get the same fingerprint when they have the same kind, the same exception type
/// and the same top three call-stack methods. Line numbers, arguments and message text are ignored on purpose: they change between
/// builds or between customers, but the bug is the same.
/// </summary>
public static class Fingerprint
{
    private const int FramesUsed = 3;

    /// <summary>The fingerprint of an exception (32 lowercase hex characters).</summary>
    public static string For(string kind, Exception exception)
    {
        var root = exception.GetBaseException();
        var frames = (root.StackTrace ?? string.Empty)
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("at ", StringComparison.Ordinal))
            .Take(FramesUsed)
            .Select(MethodOnly);
        return Hash(kind + "|" + root.GetType().FullName + "|" + string.Join("|", frames));
    }

    /// <summary>The fingerprint for reports typed by a user (there is no exception), so they group together.</summary>
    public static string ForUserReport() => Hash("user_report");

    // "at Namespace.Type.Method(String a) in C:\file.cs:line 12"  ->  "Namespace.Type.Method"
    private static string MethodOnly(string frame)
    {
        var text = frame.Substring(3);
        var paren = text.IndexOf('(');
        return paren >= 0 ? text.Substring(0, paren) : text;
    }

    private static string Hash(string input)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
        return string.Concat(bytes.Take(16).Select(b => b.ToString("x2")));
    }
}
