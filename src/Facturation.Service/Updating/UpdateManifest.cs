using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Facturation.Platform.Ipc;
using Facturation.Service.Licensing;

namespace Facturation.Service.Updating;

/// <summary>The announcement of a new version, signed by the server.</summary>
internal sealed class UpdateManifest
{
    [JsonPropertyName("version")]
    public string Version { get; set; }

    [JsonPropertyName("notes")]
    public string Notes { get; set; }

    [JsonPropertyName("is_mandatory")]
    public bool IsMandatory { get; set; }

    [JsonPropertyName("files")]
    public List<UpdateFile> Files { get; set; } = new();

    /// <summary>The installer in the announcement.</summary>
    [JsonIgnore]
    public UpdateFile Installer => Files?.FirstOrDefault(f => f.Kind == "installer" && Regex.IsMatch(f.Name ?? string.Empty, @"\A[A-Za-z0-9_-][A-Za-z0-9._-]*\.exe\z"));

    /// <summary>
    /// The announcement in a signed text, or null when it must not be used: wrong signature, no installer, or not newer than this program
    /// (an old announcement, even a real one, must never bring an old fault back).
    /// </summary>
    public static UpdateManifest Read(string text, string signature, string publicKey, Version current)
    {
        if (!SignedText.IsValid(text, signature, publicKey))
        {
            return null;
        }

        try
        {
            var read = WireJson.Read<UpdateManifest>(text);
            return System.Version.TryParse(read.Version, out var version) && version > current && read.Installer is { Size: > 0 } ? read : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>One file of an announcement.</summary>
internal sealed class UpdateFile
{
    [JsonPropertyName("name")]
    public string Name { get; set; }

    [JsonPropertyName("kind")]
    public string Kind { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }
}
