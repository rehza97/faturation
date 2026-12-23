using System;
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
        Find(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The whole-number value of <paramref name="name"/>, or null when it is absent or not a whole number (a fraction is not accepted).</summary>
    public long? Integer(string name) =>
        Find(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    /// <summary>The true/false value of <paramref name="name"/>, or null when it is absent or not true/false.</summary>
    public bool? Bool(string name)
    {
        if (!Find(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.True ? true : value.ValueKind == JsonValueKind.False ? false : null;
    }

    /// <summary>The identifier in <paramref name="name"/>, or null when it is absent or not a valid identifier.</summary>
    public Guid? Id(string name) => System.Guid.TryParse(Text(name), out var id) ? id : null;

    /// <summary>Looks a field up ignoring letter case, so <c>label</c> and <c>Label</c> are the same field.</summary>
    private bool Find(string name, out JsonElement value)
    {
        foreach (var property in _document.RootElement.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
