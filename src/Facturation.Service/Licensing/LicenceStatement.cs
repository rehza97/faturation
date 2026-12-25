using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Facturation.Core.Domain.Licensing;
using Facturation.Platform.Ipc;

namespace Facturation.Service.Licensing;

/// <summary>The signed text of a licence, version 2 (docs/LICENSING_API.md). Only the fields this program uses.</summary>
internal sealed class LicenceStatement
{
    private const int KnownVersion = 2;

    [JsonPropertyName("v")]
    public int Version { get; set; }

    [JsonPropertyName("install")]
    public string InstallationId { get; set; }

    [JsonPropertyName("plan")]
    public string PlanName { get; set; }

    [JsonPropertyName("expires_at")]
    public DateTimeOffset? EndsAt { get; set; }

    [JsonPropertyName("expiry_mode")]
    public string ExpiryMode { get; set; }

    [JsonPropertyName("post_expiry_grace_days")]
    public int GraceDays { get; set; }

    [JsonPropertyName("offline_grace_days")]
    public int OfflineDays { get; set; }

    [JsonPropertyName("issued_at")]
    public DateTimeOffset IssuedAt { get; set; }

    /// <summary>The terms in a signed text, or null when the signature is wrong or it was made for another PC.</summary>
    public static LicenceTerms Read(string text, string signature, string publicKey, string installationId)
    {
        if (!SignedText.IsValid(text, signature, publicKey))
        {
            return null;
        }

        try
        {
            var read = WireJson.Read<LicenceStatement>(text);
            return read.Version != KnownVersion || read.InstallationId != installationId ? null : new LicenceTerms
            {
                PlanName = read.PlanName,
                EndsAt = read.EndsAt,
                ExpiryMode = read.ExpiryMode,
                GraceDays = read.GraceDays,
                OfflineDays = read.OfflineDays,
                ConfirmedAt = read.IssuedAt,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
