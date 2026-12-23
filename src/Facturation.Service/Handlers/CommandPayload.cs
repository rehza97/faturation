using System.Text.Json;

namespace Facturation.Service.Handlers;

/// <summary>
/// Reads the text fields of a command's JSON payload without throwing. A damaged or incomplete message is a refusal
/// (<see cref="Invalid"/>), not a program failure, so it never fills the error reports.
/// </summary>
public sealed class CommandPayload
{
    /// <summary>The error code handlers return when the payload is not what the command needs.</summary>
    public const string Invalid = "invalid_payload";

    private readonly JsonDocument _document;

    private CommandPayload(JsonDocument document)
    {
        _document = document;
    }

    /// <summary>Parses <paramref name="json"/>. Returns null when it is missing, not JSON, or not a JSON object.</summary>
    public static CommandPayload Parse(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json ?? string.Empty);
            return document.RootElement.ValueKind == JsonValueKind.Object ? new CommandPayload(document) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The text value of <paramref name="name"/>, or null when it is absent or not text.</summary>
    public string Text(string name) =>
        _document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
