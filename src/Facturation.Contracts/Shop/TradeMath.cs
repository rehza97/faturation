using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Facturation.Contracts.Shop;

/// <summary>
/// The arithmetic of a document, in one place so the amount a screen shows and the amount the service saves are the same (ADR 0019).
/// The service always works the amounts out again and refuses a document whose amounts differ. The rates and the rounding are still to be
/// confirmed with the accountant (docs/BACKLOG.md, 6a and 6b).
/// </summary>
public static class TradeMath
{
    /// <summary>The largest amount of one document, in centimes. It keeps every sum far away from the limits of a whole number.</summary>
    public const long LargestAmount = 100_000_000_000;

    /// <summary>The largest quantity of one line, times 1000.</summary>
    public const long LargestQuantity = 1_000_000_000;

    /// <summary>Quantity times price, rounded to the centime (a half goes up).</summary>
    public static decimal Line(decimal quantityScaled, decimal priceMinor) => Round(quantityScaled * priceMinor / 1000m);

    /// <summary>The part of a discount that goes with a part of the goods, rounded to the centime.</summary>
    /// <param name="discountMinor">The discount on all of it.</param>
    /// <param name="part">The amount of the part.</param>
    /// <param name="whole">The amount of all of it.</param>
    public static decimal Share(decimal discountMinor, decimal part, decimal whole) => whole == 0 ? 0m : Round(discountMinor * Math.Min(part, whole) / whole);

    /// <summary>The VAT on lines, each at its own rate. A discount on the whole document is shared out in proportion.</summary>
    /// <param name="lines">The amount of each line in centimes and its rate in hundredths of a percent.</param>
    /// <param name="discountMinor">What is taken off the whole document.</param>
    /// <param name="isInside">True when the amounts already hold the VAT.</param>
    public static decimal Vat(IEnumerable<KeyValuePair<decimal, long>> lines, decimal discountMinor, bool isInside)
    {
        var all = lines.ToList();
        var total = all.Sum(l => l.Key);
        if (total == 0)
        {
            return 0m;
        }

        var kept = (total - discountMinor) / total;
        return all.GroupBy(l => l.Value).Sum(g => Round(g.Sum(l => l.Key) * kept * g.Key / (isInside ? 10_000m + g.Key : 10_000m)));
    }

    /// <summary>
    /// The stamp duty on a cash invoice: one rate for the whole amount, chosen by its size, rounded to the nearest dinar, between a minimum
    /// and an optional maximum.
    /// </summary>
    /// <param name="grossMinor">The amount with VAT, in centimes.</param>
    /// <param name="setting">Gives a setting by name.</param>
    public static decimal Stamp(decimal grossMinor, Func<string, string> setting)
    {
        if (grossMinor <= 0)
        {
            return 0m;
        }

        var gross = grossMinor / 100m;
        var rate = gross <= Number(setting("StampLimit1")) ? Number(setting("StampRate1"))
            : gross <= Number(setting("StampLimit2")) ? Number(setting("StampRate2"))
            : Number(setting("StampRate3"));
        var stamp = Math.Max(Number(setting("StampMin")), Round(gross * rate / 100m));
        return 100m * (string.IsNullOrEmpty(setting("StampMax")) ? stamp : Math.Min(stamp, Number(setting("StampMax"))));
    }

    /// <summary>True when an invoice of this amount may not be paid in cash.</summary>
    /// <param name="grossMinor">The amount with tax, in centimes.</param>
    /// <param name="setting">Gives a setting by name.</param>
    public static bool IsTooMuchCash(decimal grossMinor, Func<string, string> setting) =>
        !string.IsNullOrEmpty(setting("CashInvoiceMax")) && grossMinor > 100m * Number(setting("CashInvoiceMax"));

    /// <summary>A setting's text as a number; zero when it is not one.</summary>
    public static decimal Number(string text) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : 0m;

    private static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
