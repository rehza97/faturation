using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.Contracts.Settings;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The shop's settings as the screens read them. The names and first values are in <see cref="SettingsCatalog"/>; what the shop saved is
/// loaded by <see cref="Services.SettingsStore"/> at sign-in. A choice is stored as the number of the option (0 is the first).
/// </summary>
internal static class ShopSettings
{
    private static Dictionary<string, string> _values = FirstValues();

    /// <summary>Starts again from the first values and puts the saved ones on top. A name this version does not know is left out.</summary>
    internal static void Load(IEnumerable<KeyValuePair<string, string>> saved)
    {
        var values = FirstValues();
        foreach (var value in saved.Where(v => values.ContainsKey(v.Key)))
        {
            values[value.Key] = value.Value;
        }

        _values = values;
    }

    /// <summary>Takes over edited values.</summary>
    internal static void Save(IReadOnlyDictionary<string, string> values)
    {
        var all = new Dictionary<string, string>(_values);
        foreach (var value in values)
        {
            all[value.Key] = value.Value;
        }

        _values = all;
    }

    /// <summary>A value as text, empty when it was never set.</summary>
    internal static string Text(string name) => _values.TryGetValue(name, out var value) ? value : string.Empty;

    /// <summary>A value as a number, zero when it cannot be read.</summary>
    internal static decimal Number(string name) => ScreenAmounts.ParseOrZero(Text(name));

    /// <summary>True when the option with this number is chosen.</summary>
    internal static bool Is(string name, int option) => Text(name) == option.ToString(CultureInfo.InvariantCulture);

    /// <summary>True when a yes/no setting is on "Oui".</summary>
    internal static bool IsOn(string name) => Is(name, 1);

    /// <summary>
    /// A typed value in the form it is stored: a number loses its spaces and takes a point. A text that is not a number is given back as it is,
    /// so the check that follows can refuse it.
    /// </summary>
    internal static string Clean(SettingDefinition setting, string typed)
    {
        var text = (typed ?? string.Empty).Trim();
        if (setting.Kind != SettingKind.Number || text.Length == 0)
        {
            return text;
        }

        return ScreenAmounts.TryParse(text, out var number) ? number.ToString("0.####", CultureInfo.InvariantCulture) : text;
    }

    private static Dictionary<string, string> FirstValues() => SettingsCatalog.All.ToDictionary(s => s.Name, s => s.Default, StringComparer.Ordinal);
}
