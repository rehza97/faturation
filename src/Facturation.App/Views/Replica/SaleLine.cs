using System.Globalization;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica;

/// <summary>One line of the sale basket. In a customer return the quantity counts backwards, so quantity and total are negative.</summary>
public sealed class SaleLine
{
    private readonly int _sign;

    /// <summary>Creates a line with a quantity of one.</summary>
    /// <param name="article">The article.</param>
    /// <param name="isReturn">True when the client brings the article back.</param>
    public SaleLine(ShopArticle article, bool isReturn)
    {
        Article = article;
        IsReturn = isReturn;
        _sign = isReturn ? -1 : 1;
        UnitPrice = article.NetPrice;
    }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>True when the client brings the article back.</summary>
    public bool IsReturn { get; }

    /// <summary>The position in the basket, from 1.</summary>
    public int Number { get; set; }

    /// <summary>The quantity as typed, always above zero.</summary>
    public decimal Quantity { get; set; } = 1m;

    /// <summary>The price asked for one unit.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>True when the goods leave the shop with the client.</summary>
    public bool Delivered { get; set; } = true;

    /// <summary>The quantity with its sign.</summary>
    public decimal SignedQuantity => _sign * Quantity;

    /// <summary>The line total with its sign.</summary>
    public decimal Total => _sign * ShopTaxes.Line(Quantity, UnitPrice);

    /// <summary>The quantity as shown.</summary>
    public string QuantityText => SignedQuantity.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The unit price as shown.</summary>
    public string PriceText => ScreenAmounts.Format(UnitPrice);

    /// <summary>The total as shown.</summary>
    public string TotalText => ScreenAmounts.Format(Total);

    /// <summary>"Oui", "Non", or "Ret" for a returned article.</summary>
    public string DeliveredText => Texts.Get(IsReturn ? "Sale2.Returned" : Delivered ? "Sale2.Yes" : "Sale2.No");
}
