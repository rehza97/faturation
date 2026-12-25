using System;
using System.Globalization;

namespace Facturation.App.Views.Replica;

/// <summary>One line of a purchase: an article, what it cost and what it will be sold for.</summary>
public sealed class PurchaseLine
{
    /// <summary>Creates a line.</summary>
    public PurchaseLine(ShopArticle article, decimal quantity, decimal cost, decimal price)
    {
        Article = article;
        Quantity = quantity;
        Cost = cost;
        Price = price;
        VatRate = article.VatRate;
    }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>The order of arrival, from 1.</summary>
    public int Number { get; set; }

    /// <summary>The quantity bought.</summary>
    public decimal Quantity { get; set; }

    /// <summary>The purchase price of one unit.</summary>
    public decimal Cost { get; set; }

    /// <summary>The sale price of one unit.</summary>
    public decimal Price { get; set; }

    /// <summary>The VAT rate in percent: the article's, or the one of the day when an older purchase is changed.</summary>
    public decimal VatRate { get; set; }

    /// <summary>What the line costs.</summary>
    public decimal Total => ShopTaxes.Line(Quantity, Cost);

    /// <summary>The quantity as shown.</summary>
    public string QuantityText => Quantity.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The purchase price as shown.</summary>
    public string CostText => ScreenAmounts.Format(Cost);

    /// <summary>The sale price as shown.</summary>
    public string PriceText => ScreenAmounts.Format(Price);

    /// <summary>The total as shown.</summary>
    public string TotalText => ScreenAmounts.Format(Total);

    /// <summary>The margin over the purchase price in percent, or nothing when the article cost nothing.</summary>
    public string MarginText => Cost == 0m ? string.Empty : Math.Round((ShopTaxes.WithoutVat(Price, VatRate) - Cost) * 100m / Cost, 2).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The purchase price before tax, to the centime, out of what was typed.</summary>
    /// <param name="typed">The price typed.</param>
    /// <param name="vatRate">The VAT rate in percent.</param>
    /// <param name="holdsVat">True when the price typed holds the VAT.</param>
    /// <param name="discount">The discount on this price, in percent.</param>
    internal static decimal NetCost(decimal typed, decimal vatRate, bool holdsVat, decimal discount) =>
        Round((holdsVat ? typed / (1m + vatRate / 100m) : typed) * (1m - Math.Min(100m, discount) / 100m));

    /// <summary>The sale price that gives a margin, in percent, over a purchase price.</summary>
    internal static decimal PriceFor(decimal cost, decimal margin) => Round(cost * (1m + margin / 100m));

    /// <summary>A price before tax with its VAT.</summary>
    internal static decimal WithVat(decimal price, decimal vatRate) => Round(price * (1m + vatRate / 100m));

    private static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
