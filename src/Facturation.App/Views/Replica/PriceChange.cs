using System;

namespace Facturation.App.Views.Replica;

/// <summary>What the prices of an article were and what they became.</summary>
internal sealed class PriceChange
{
    /// <summary>The article.</summary>
    public ShopArticle Article { get; set; }

    /// <summary>When.</summary>
    public DateTime Date { get; set; }

    /// <summary>Who.</summary>
    public string User { get; set; } = string.Empty;

    /// <summary>The purchase that set the prices, or empty when they were typed on the article.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The sale price before tax.</summary>
    public (decimal Before, decimal After) Price { get; set; }

    /// <summary>The discount of the price list, in percent.</summary>
    public (decimal Before, decimal After) Discount { get; set; }

    /// <summary>The VAT rate in percent.</summary>
    public (decimal Before, decimal After) VatRate { get; set; }

    /// <summary>The purchase price; zero for somebody who may not see costs.</summary>
    public (decimal Before, decimal After) Cost { get; set; }

    /// <summary>False when only the purchase price changed and this person may not see it: there is nothing to show then.</summary>
    public bool IsVisible => Differs(Price) || Differs(Discount) || Differs(VatRate) || Differs(Cost);

    /// <summary>True when the two values are not the same.</summary>
    internal static bool Differs((decimal Before, decimal After) value) => value.Before != value.After;
}
