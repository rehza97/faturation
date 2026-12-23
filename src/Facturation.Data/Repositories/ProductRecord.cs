using System;

namespace Facturation.Data.Repositories;

/// <summary>One product or service as stored. <see cref="OnHandScaled"/> is the stock (times 1000), filled only by the list query.</summary>
public sealed class ProductRecord
{
    /// <summary>Identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>The shop.</summary>
    public Guid ShopId { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Label { get; set; }

    /// <summary>The shop's own code, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The code on the packaging, or null.</summary>
    public string Barcode { get; set; }

    /// <summary>The selling price in centimes.</summary>
    public long PriceMinor { get; set; }

    /// <summary>The tax rate times 100 (19 % is 1900).</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>False for a service (nothing to count).</summary>
    public bool StockTracked { get; set; }

    /// <summary>False once the product is switched off (never deleted).</summary>
    public bool Active { get; set; }

    /// <summary>Stock on hand times 1000 (0 for a service).</summary>
    public long OnHandScaled { get; set; }
}
