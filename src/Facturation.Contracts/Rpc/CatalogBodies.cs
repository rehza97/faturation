using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>
/// The content of the <c>SaveCatalogItem</c> command, always written with the same property order so a retry produces identical text.
/// Money is centimes, the tax rate is times 100 (19 % is 1900). Leave <see cref="Id"/> null to create a product.
/// </summary>
public sealed class SaveCatalogItemPayload
{
    /// <summary>The product to change, or null to create a new one.</summary>
    public string Id { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Label { get; set; }

    /// <summary>The shop's own code, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The code on the packaging, or null.</summary>
    public string Barcode { get; set; }

    /// <summary>The selling price in centimes.</summary>
    public long PriceMinor { get; set; }

    /// <summary>The tax rate times 100.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>False for a service (no stock).</summary>
    public bool StockTracked { get; set; }

    /// <summary>False to switch the product off.</summary>
    public bool Active { get; set; }
}

/// <summary>The content of the <c>ReceiveStock</c> and <c>AdjustStock</c> commands. Quantities are times 1000 (2,5 is 2500).</summary>
public sealed class StockEntryPayload
{
    /// <summary>The product.</summary>
    public string ItemId { get; set; }

    /// <summary>The quantity: positive for a delivery; signed (never zero) for a correction.</summary>
    public long QuantityScaled { get; set; }

    /// <summary>A delivery note (receipt) or the reason (correction; required).</summary>
    public string Note { get; set; }
}

/// <summary>One product in the list.</summary>
public sealed class ProductSummary
{
    /// <summary>Identifier.</summary>
    public string Id { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Label { get; set; }

    /// <summary>The shop's own code, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The code on the packaging, or null.</summary>
    public string Barcode { get; set; }

    /// <summary>The selling price in centimes.</summary>
    public long PriceMinor { get; set; }

    /// <summary>The tax rate times 100.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>False for a service.</summary>
    public bool StockTracked { get; set; }

    /// <summary>False once switched off.</summary>
    public bool Active { get; set; }

    /// <summary>Stock on hand times 1000 (0 for a service). May be negative.</summary>
    public long OnHandScaled { get; set; }
}

/// <summary>Answer to <see cref="RpcOperations.ListProducts"/>.</summary>
public sealed class ProductsInfo
{
    /// <summary>One page of the matching products, by name.</summary>
    public List<ProductSummary> Products { get; set; } = new();

    /// <summary>How many products match in all (not only this page).</summary>
    public int Total { get; set; }

    /// <summary>The position of the first product of this page among the matching ones.</summary>
    public int Offset { get; set; }
}
