using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica;

/// <summary>An amount and the VAT rate it is under, in percent.</summary>
internal readonly struct TaxedAmount
{
    /// <summary>Creates the pair.</summary>
    public TaxedAmount(decimal amount, decimal rate)
    {
        Amount = amount;
        Rate = rate;
    }

    /// <summary>The amount.</summary>
    public decimal Amount { get; }

    /// <summary>The VAT rate in percent.</summary>
    public decimal Rate { get; }
}

/// <summary>
/// VAT and stamp duty with the shop's settings, in dinars. The arithmetic itself is shared with the service (<see cref="TradeMath"/>), so what a
/// screen shows is what gets saved.
/// </summary>
internal static class ShopTaxes
{
    /// <summary>A quantity times a price, rounded to the centime.</summary>
    internal static decimal Line(decimal quantity, decimal price) => TradeMath.Line(ShopUnits.ToThousandths(quantity), ShopUnits.ToCentimes(price)) / 100m;

    /// <summary>The VAT on lines, each at its own article's rate. A discount on the whole document is shared out in proportion.</summary>
    /// <param name="lines">The line totals with their rates.</param>
    /// <param name="discount">What is taken off the whole document.</param>
    /// <param name="isInside">True when the amounts already hold the VAT.</param>
    internal static decimal Vat(IEnumerable<TaxedAmount> lines, decimal discount = 0m, bool isInside = false) =>
        TradeMath.Vat(lines.Select(l => new KeyValuePair<decimal, long>(l.Amount * 100m, ShopUnits.ToCentimes(l.Rate))), discount * 100m, isInside) / 100m;

    /// <summary>The part of a discount that goes with a part of the goods.</summary>
    internal static decimal Share(decimal discount, decimal part, decimal whole) => TradeMath.Share(discount * 100m, part, whole) / 100m;

    /// <summary>The stamp duty on a cash invoice.</summary>
    /// <param name="gross">The amount with VAT.</param>
    internal static decimal Stamp(decimal gross) => TradeMath.Stamp(gross * 100m, ShopSettings.Text) / 100m;

    /// <summary>True when an invoice of this amount may not be paid in cash.</summary>
    /// <param name="gross">The amount with tax.</param>
    internal static bool IsTooMuchCash(decimal gross) => TradeMath.IsTooMuchCash(gross * 100m, ShopSettings.Text);
}
