using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>The amounts at the end of a purchase, worked out from what is ticked and typed in the payment window.</summary>
internal sealed class PurchaseSettlement
{
    /// <summary>Works the amounts out.</summary>
    /// <param name="lines">The totals of the lines before tax, with their VAT rates.</param>
    /// <param name="discount">What is typed as discount.</param>
    /// <param name="isPercent">True when the discount is a percentage, false when it is an amount.</param>
    /// <param name="withVat">True when the supplier counted the VAT.</param>
    /// <param name="withStamp">True when the supplier counted the stamp duty.</param>
    public PurchaseSettlement(IReadOnlyCollection<TaxedAmount> lines, decimal discount, bool isPercent, bool withVat, bool withStamp)
    {
        Total = lines.Sum(l => l.Amount);
        Discount = isPercent
            ? Total - Math.Round(Total * (1m - Math.Min(100m, discount) / 100m), 2, MidpointRounding.AwayFromZero)
            : Math.Min(Total, Math.Round(discount, 2, MidpointRounding.AwayFromZero));
        Vat = withVat ? ShopTaxes.Vat(lines, Discount) : 0m;
        Stamp = withStamp ? ShopTaxes.Stamp(Total - Discount + Vat) : 0m;
    }

    /// <summary>The sum of the lines.</summary>
    public decimal Total { get; }

    /// <summary>What is taken off, in dinars.</summary>
    public decimal Discount { get; }

    /// <summary>The VAT.</summary>
    public decimal Vat { get; }

    /// <summary>The stamp duty.</summary>
    public decimal Stamp { get; }

    /// <summary>What the purchase costs in the end.</summary>
    public decimal Final => Total - Discount + Vat + Stamp;
}
