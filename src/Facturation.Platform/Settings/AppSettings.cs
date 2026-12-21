using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Facturation.Platform.Settings;

/// <summary>
/// Machine settings stored in <c>settings.json</c>. Missing or unreadable file means defaults: the software must start even if
/// someone edited the file badly. Secrets never live here.
/// </summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Address of the cloud server, e.g. <c>https://cloud.example.com</c>. Empty = never upload (reports and backups wait).</summary>
    [JsonPropertyName("cloud_base_url")]
    public string CloudBaseUrl { get; set; } = string.Empty;

    /// <summary>Shop name shown to support in error reports.</summary>
    [JsonPropertyName("shop_name")]
    public string ShopName { get; set; } = string.Empty;

    /// <summary>Reads the settings file, or returns defaults when it is missing or not valid JSON.</summary>
    public static AppSettings Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? new AppSettings() : new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Writes the settings file (replaces it).</summary>
    public void Save(string file) => File.WriteAllText(file, JsonSerializer.Serialize(this, Options));
}
