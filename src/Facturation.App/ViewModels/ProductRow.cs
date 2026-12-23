using Facturation.App.Resources;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;

namespace Facturation.App.ViewModels;

/// <summary>One line of the products list, with everything already turned into the text shown on screen.</summary>
public sealed class ProductRow
{
    /// <summary>Creates a row from the service's answer.</summary>
    public ProductRow(ProductSummary product)
    {
        Product = product;
        PriceText = DinarFormatter.Format(product.PriceMinor);
        TaxText = Texts.Format("Products.TaxText", InputParser.FormatPercent(product.TaxRateScaled));
        StockText = product.StockTracked ? InputParser.FormatQuantity(product.OnHandScaled) : Texts.Get("Products.NoStock");
        IsStockNegative = product.StockTracked && product.OnHandScaled < 0;
        StockWarning = IsStockNegative ? Texts.Get("Products.NegativeStock") : string.Empty;
        StatusText = Texts.Get(product.Active ? "Users.Active" : "Users.Inactive");
    }

    /// <summary>The service's data for this product.</summary>
    public ProductSummary Product { get; }

    /// <summary>The identifier.</summary>
    public string Id => Product.Id;

    /// <summary>The name.</summary>
    public string Label => Product.Label;

    /// <summary>The internal code, or empty.</summary>
    public string Sku => Product.Sku ?? string.Empty;

    /// <summary>The barcode, or empty.</summary>
    public string Barcode => Product.Barcode ?? string.Empty;

    /// <summary>The price as "1 250,50 DA".</summary>
    public string PriceText { get; }

    /// <summary>The tax as "19 %".</summary>
    public string TaxText { get; }

    /// <summary>The stock as "2,5", or "Service".</summary>
    public string StockText { get; }

    /// <summary>True when stock is below zero.</summary>
    public bool IsStockNegative { get; }

    /// <summary>"Stock négatif" when stock is below zero, otherwise empty.</summary>
    public string StockWarning { get; }

    /// <summary>"Actif" or "Désactivé".</summary>
    public string StatusText { get; }
}
