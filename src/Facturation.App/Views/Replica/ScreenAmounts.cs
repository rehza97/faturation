using System.Globalization;

namespace Facturation.App.Views.Replica;

/// <summary>Reads and writes amounts the way the screens show them: a space between thousands, a point, and the decimals chosen in the settings.</summary>
internal static class ScreenAmounts
{
    /// <summary>Writes an amount, for example "8 000.00".</summary>
    internal static string Format(decimal amount) => amount.ToString("N" + ShopSettings.Text("Decimals"), CultureInfo.InvariantCulture).Replace(',', ' ');

    /// <summary>Writes an amount with the shop's currency symbol, for example "8 000.00 DA".</summary>
    internal static string WithSymbol(decimal amount) => Format(amount) + " " + ShopSettings.Text("Symbol");

    /// <summary>An amount as a person would type it in a box.</summary>
    internal static string Plain(decimal amount) => amount.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Writes a quantity without useless decimals, for example "2.5".</summary>
    internal static string Quantity(decimal quantity) => quantity.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Reads a typed amount or quantity; spaces are ignored and a comma counts as the decimal point.</summary>
    /// <returns>False when the text is not a number of zero or more.</returns>
    internal static bool TryParse(string text, out decimal amount)
    {
        var clean = (text ?? string.Empty).Replace(" ", string.Empty).Replace(',', '.');
        return decimal.TryParse(clean, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>Reads a typed amount, or gives zero when it cannot be read.</summary>
    internal static decimal ParseOrZero(string text) => TryParse(text, out var amount) ? amount : 0m;

    /// <summary>
    /// Reads a typed payment to the centime. When the shop hides the centimes, typing the amount as it is shown means the exact amount,
    /// so no invisible rest stays unpaid.
    /// </summary>
    internal static decimal Typed(string text, decimal due)
    {
        var amount = decimal.Round(ParseOrZero(text), 2, System.MidpointRounding.AwayFromZero);
        return Format(amount) == Format(due) ? due : amount;
    }
}
