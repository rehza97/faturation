using System.Text.Json;

namespace Facturation.Platform.Ipc;

/// <summary>
/// The one place that turns messages into JSON text and back, so the App and the Service can never disagree on the format.
/// Reading ignores letter case of property names; unknown properties are ignored (an older client can talk to a newer service).
/// </summary>
public static class WireJson
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Writes <paramref name="value"/> as JSON text.</summary>
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Reads JSON text. Throws <see cref="JsonException"/> when it does not fit the type.</summary>
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
