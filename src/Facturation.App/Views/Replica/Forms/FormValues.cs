using System;
using System.Collections.Generic;
using System.Globalization;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>What was typed in a form, by field name.</summary>
internal sealed class FormValues
{
    private readonly Dictionary<string, string> _values;

    /// <summary>Creates the set.</summary>
    public FormValues(Dictionary<string, string> values) => _values = values;

    /// <summary>Every value.</summary>
    public IReadOnlyDictionary<string, string> All => _values;

    /// <summary>A text, without the spaces around it.</summary>
    public string Text(string key) => _values.TryGetValue(key, out var value) ? value.Trim() : string.Empty;

    /// <summary>A number, zero when empty.</summary>
    public decimal Number(string key) => ScreenAmounts.ParseOrZero(Text(key));

    /// <summary>The number of the round button chosen.</summary>
    public int Option(string key) => int.TryParse(Text(key), NumberStyles.None, CultureInfo.InvariantCulture, out var option) ? option : 0;

    /// <summary>True when the box is ticked.</summary>
    public bool Checked(string key) => Text(key) == "1";

    /// <summary>A day with the time of now, so records made the same day keep their order.</summary>
    public DateTime Date(string key) =>
        DateTime.TryParseExact(Text(key), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.Add(DateTime.Now.TimeOfDay) : DateTime.Now;
}
