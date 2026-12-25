using Facturation.Contracts.Shop;

namespace Facturation.Service.Shop;

/// <summary>A purchase as it was before it was changed. Kept forever; no screen reads it yet.</summary>
internal sealed class PurchaseVersionRow : ShopRow
{
    /// <summary>The purchase.</summary>
    public string DocumentId { get; set; }

    /// <summary>The change number the purchase had: the database lets a purchase change only when this copy exists.</summary>
    public long ReplacedChangeNo { get; set; }

    /// <summary>When it was changed.</summary>
    public string Date { get; set; }

    /// <summary>Who changed it.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The document with its lines, as JSON.</summary>
    public string Content { get; set; }
}

/// <summary>What one purchase did to the costs of one article.</summary>
internal sealed class PurchaseCostRow : ShopRow
{
    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>The purchase.</summary>
    public string DocumentId { get; set; }

    /// <summary>The order in which the purchases of this article were recorded, from 1.</summary>
    public long Place { get; set; }

    /// <summary>True when the cost is the weighted average, false when the last price simply replaces it (a setting).</summary>
    public bool IsWeighted { get; set; }

    /// <summary>The stock just before.</summary>
    public long StockBeforeScaled { get; set; }

    /// <summary>The average cost just before.</summary>
    public long CostBeforeMinor { get; set; }

    /// <summary>The last purchase price just before.</summary>
    public long LastCostBeforeMinor { get; set; }

    /// <summary>The quantity bought; zero once the purchase no longer holds the article.</summary>
    public long QuantityScaled { get; set; }

    /// <summary>What it cost, in centimes.</summary>
    public long AmountMinor { get; set; }

    /// <summary>The price of one unit on the last line of the article.</summary>
    public long UnitCostMinor { get; set; }

    /// <summary>The average cost just after.</summary>
    public long CostAfterMinor { get; set; }

    /// <summary>The last purchase price just after.</summary>
    public long LastCostAfterMinor { get; set; }
}
