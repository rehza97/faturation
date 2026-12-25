using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.Service.Shop;

/// <summary>
/// Keeps the old and new prices of the articles one command changes. The old prices are noted before the first change and compared at the end,
/// so a purchase that sets the sale price and the cost one after the other leaves one line, and a command that changes no price leaves none.
/// </summary>
internal sealed class PriceHistory
{
    private readonly Dictionary<string, ArticleRow> _before = new();

    /// <summary>The number of the purchase that sets the prices; empty when a person types them on the article.</summary>
    internal string Source { get; set; } = string.Empty;

    /// <summary>Notes the prices of an article before its first change. To be called before the article is written.</summary>
    internal void Note(ShopWriter shop, string articleId)
    {
        if (!_before.ContainsKey(articleId))
        {
            _before[articleId] = shop.Get(ShopTables.Articles, articleId);
        }
    }

    /// <summary>Writes one line for each article whose prices are no longer what they were. To be called once, at the end of the command.</summary>
    internal void Write(ShopWriter shop)
    {
        foreach (var (before, after) in _before.Values.Select(b => (b, shop.Get(ShopTables.Articles, b.Id))).Where(p => PricesOf(p.b) != PricesOf(p.Item2)))
        {
            shop.Add(ShopTables.PriceChanges, new PriceChangeRow
            {
                ArticleId = before.Id,
                Date = shop.Now,
                UserName = shop.UserName,
                Source = Source,
                PriceBeforeMinor = before.PriceMinor,
                PriceAfterMinor = after.PriceMinor,
                DiscountBeforeScaled = before.DiscountScaled,
                DiscountAfterScaled = after.DiscountScaled,
                TaxRateBeforeScaled = before.TaxRateScaled,
                TaxRateAfterScaled = after.TaxRateScaled,
                CostBeforeMinor = before.CostMinor,
                CostAfterMinor = after.CostMinor,
            });
        }
    }

    private static (long, long, long, long) PricesOf(ArticleRow a) => (a.PriceMinor, a.DiscountScaled, a.TaxRateScaled, a.CostMinor);
}
