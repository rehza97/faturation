using System.Globalization;

namespace Facturation.Contracts.Settings;

/// <summary>What a setting may hold.</summary>
public enum SettingKind
{
    /// <summary>Free text.</summary>
    Text,

    /// <summary>A number of zero or more, written with a point; empty when the setting allows "none".</summary>
    Number,

    /// <summary>The number of the option chosen, 0 for the first.</summary>
    Choice,
}

/// <summary>One setting: its name, its first value and the values it accepts. Both the screen and the service use it, so they can never disagree.</summary>
public sealed class SettingDefinition
{
    private readonly decimal _min;
    private readonly decimal _max;
    private readonly bool _mayBeEmpty;
    private bool _isWhole;

    private SettingDefinition(string name, SettingKind kind, string start, decimal min, decimal max, bool mayBeEmpty)
    {
        Name = name;
        Kind = kind;
        Default = start;
        _min = min;
        _max = max;
        _mayBeEmpty = mayBeEmpty;
    }

    /// <summary>The name it is stored under.</summary>
    public string Name { get; }

    /// <summary>What it holds.</summary>
    public SettingKind Kind { get; }

    /// <summary>The value of a new shop.</summary>
    public string Default { get; }

    /// <summary>A text of at most <paramref name="longest"/> characters.</summary>
    public static SettingDefinition Text(string name, string start = "", int longest = 200, bool required = false) =>
        new(name, SettingKind.Text, start, 0, longest, !required);

    /// <summary>A number between two limits.</summary>
    public static SettingDefinition Number(string name, string start, decimal min = 0, decimal max = 1_000_000_000_000m, bool mayBeEmpty = false) =>
        new(name, SettingKind.Number, start, min, max, mayBeEmpty);

    /// <summary>A whole number between two limits.</summary>
    public static SettingDefinition Whole(string name, string start, decimal min, decimal max) =>
        new(name, SettingKind.Number, start, min, max, false) { _isWhole = true };

    /// <summary>One of <paramref name="options"/> options.</summary>
    public static SettingDefinition Choice(string name, int start = 0, int options = 2) =>
        new(name, SettingKind.Choice, start.ToString(CultureInfo.InvariantCulture), 0, options - 1, false);

    /// <summary>True when <paramref name="value"/> may be stored under this name.</summary>
    public bool Accepts(string value)
    {
        if (value == null)
        {
            return false;
        }

        if (value.Trim().Length == 0)
        {
            return _mayBeEmpty;
        }

        return Kind switch
        {
            SettingKind.Text => value.Length <= _max,
            SettingKind.Number => decimal.TryParse(value, _isWhole ? NumberStyles.None : NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number >= _min && number <= _max,
            _ => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var option) && option <= _max,
        };
    }
}
