using System.Collections.ObjectModel;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>An article as the screens show it. There is one object per article, so a change is seen in every open window. Only the service changes what is saved.</summary>
public sealed class ShopArticle
{
    /// <summary>The whole catalogue, as the service last sent it.</summary>
    public static readonly ObservableCollection<ShopArticle> All = new();

    /// <summary>Creates an article.</summary>
    /// <param name="code">The barcode.</param>
    /// <param name="reference">The reference.</param>
    /// <param name="name">The name.</param>
    /// <param name="family">The family.</param>
    /// <param name="stock">The quantity on hand at the start.</param>
    /// <param name="price">The sale price.</param>
    /// <param name="cost">The purchase price.</param>
    public ShopArticle(string code, string reference, string name, string family, decimal stock, decimal price, decimal cost)
    {
        Code = code;
        Reference = reference;
        Name = name;
        Family = family;
        Stock = stock;
        OpeningStock = stock;
        Price = price;
        Cost = cost;
        LastCost = cost;
    }

    /// <summary>The identifier; null until it is saved.</summary>
    public string Id { get; set; }

    /// <summary>The barcode.</summary>
    public string Code { get; set; }

    /// <summary>The reference.</summary>
    public string Reference { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; }

    /// <summary>The family.</summary>
    public string Family { get; set; }

    /// <summary>The second class, for example the brand; used when the settings ask for two classes.</summary>
    public string Class2 { get; set; } = string.Empty;

    /// <summary>The third class, for example the model; used when the settings ask for three classes.</summary>
    public string Class3 { get; set; } = string.Empty;

    /// <summary>The free technical notes.</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>The kind: article, service, production or kit.</summary>
    public string Kind { get; set; } = "Article";

    /// <summary>False for a service: nothing of it lies on a shelf, so it is in no stock list and never runs out.</summary>
    public bool IsCounted => Kind != Screens.ArticleLists.Kinds[1];

    /// <summary>The unit the article is sold in.</summary>
    public string Unit { get; set; } = "U";

    /// <summary>The place on the shelves.</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>True when the article has a tile on the touch screen's first page.</summary>
    public bool IsFavourite { get; set; }

    /// <summary>The VAT rate in percent.</summary>
    public decimal VatRate { get; set; } = 19m;

    /// <summary>The quantity on hand.</summary>
    public decimal Stock { get; set; }

    /// <summary>The quantity on hand before the first operation.</summary>
    public decimal OpeningStock { get; set; }

    /// <summary>The quantity under which the article is flagged.</summary>
    public decimal AlertLevel { get; set; }

    /// <summary>The sale price.</summary>
    public decimal Price { get; set; }

    /// <summary>The average purchase price.</summary>
    public decimal Cost { get; set; }

    /// <summary>The last purchase price.</summary>
    public decimal LastCost { get; set; }

    /// <summary>The discount set on the price list, in percent.</summary>
    public decimal Discount { get; set; }

    /// <summary>The discount that counts: the article's own, or the shop-wide sale of the settings when the article has none.</summary>
    public decimal SaleDiscount => Discount == 0 && ShopSettings.IsOn("GlobalSale") ? ShopSettings.Number("GlobalSaleRate") : Discount;

    /// <summary>The sale price after the discount.</summary>
    public decimal NetPrice => decimal.Round(Price * (1m - SaleDiscount / 100m), 2);

    /// <summary>The sale price with VAT.</summary>
    public decimal PriceWithVat => ShopTaxes.WithVat(NetPrice, VatRate);

    /// <summary>The sale price before tax, to compare with a purchase price.</summary>
    public decimal PriceWithoutVat => ShopTaxes.WithoutVat(NetPrice, VatRate);

    /// <summary>The price in the sale list with the currency symbol; with VAT when the settings ask for it.</summary>
    public string SalePriceText => ScreenAmounts.WithSymbol(ShopSettings.IsOn("ShowTtc") ? PriceWithVat : NetPrice);

    /// <summary>The purchase price proposed on a new purchase: the last one or the average, as set.</summary>
    public decimal ProposedCost => ShopSettings.Is("PurchaseShows", 1) ? Cost : LastCost;

    /// <summary>The purchase price the profit is counted from: the last one or the average, as set.</summary>
    public decimal ProfitCost => ShopSettings.Is("ProfitBasis", 1) ? Cost : LastCost;

    /// <summary>The level under which the article is flagged, or null when the settings switch the warning off.</summary>
    public decimal? ActiveAlertLevel => ShopSettings.Is("GlobalAlert", 2) ? null : ShopSettings.Is("GlobalAlert", 1) ? ShopSettings.Number("DefaultAlert") : AlertLevel;

    /// <summary>The sale price as shown in a list.</summary>
    public string PriceText => ScreenAmounts.Format(NetPrice);

    /// <summary>The purchase price as shown in a list.</summary>
    public string CostText => ScreenAmounts.Format(Cost);

    /// <summary>A copy to change and send: the original stays as it is saved.</summary>
    internal ShopArticle Copy() => (ShopArticle)MemberwiseClone();

    /// <summary>Finds an article by barcode or reference, or null.</summary>
    /// <param name="code">The text typed or scanned.</param>
    public static ShopArticle Find(string code)
    {
        var wanted = code?.Trim();
        return string.IsNullOrEmpty(wanted) ? null : All.FirstOrDefault(a => a.Code == wanted || a.Reference == wanted);
    }
}
