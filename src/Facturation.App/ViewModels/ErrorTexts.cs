using Facturation.App.Resources;
using Facturation.App.Services.Client;

namespace Facturation.App.ViewModels;

/// <summary>
/// Turns an error code into the French sentence the person reads. The person never sees a code; an unknown code gives a calm general
/// message (and the code is still in the service's log for support).
/// </summary>
public static class ErrorTexts
{
    /// <summary>The message for a failed request.</summary>
    public static string For(ClientResult result)
    {
        return result.ErrorCode is "account_locked" or "too_many_attempts"
            ? Texts.Format("Err." + result.ErrorCode, System.Math.Max(1, result.RetryAfterMinutes))
            : For(result.ErrorCode);
    }

    /// <summary>The message for a bare error code.</summary>
    public static string For(string errorCode)
    {
        var text = Texts.Get("Err." + errorCode);
        return text.StartsWith("[") ? Texts.Get("Err.Unknown") : text;
    }
}
