using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.Service.Shop;

/// <summary>
/// The average and the last purchase price of the articles. Every purchase leaves one row per article, so a purchase that is changed or cancelled
/// later can be taken out of the average and the purchases made after it worked out again (ADR 0020).
/// </summary>
internal static class PurchaseCosts
{
    /// <summary>Writes what a new purchase does to the costs of its articles. To be called before the stock moves.</summary>
    internal static void Add(ShopWriter shop, DocumentRow purchase)
    {
        shop.Prices.Source = purchase.Number;
        foreach (var lines in purchase.Lines.GroupBy(l => l.ArticleId))
        {
            Append(shop, purchase.Id, lines);
        }
    }

    /// <summary>Works the costs out again after the lines of a purchase changed. To be called before the stock moves.</summary>
    /// <param name="shop">The tools.</param>
    /// <param name="purchase">The purchase with its new lines; no line at all when it is cancelled.</param>
    internal static void Replace(ShopWriter shop, DocumentRow purchase)
    {
        shop.Prices.Source = purchase.Number;
        var known = shop.Where(ShopTables.PurchaseCosts, "document_id=@p0", purchase.Id).ToDictionary(r => r.ArticleId);
        foreach (var row in known.Values)
        {
            Rework(shop, row, purchase.Lines.Where(l => l.ArticleId == row.ArticleId).ToList());
        }

        foreach (var lines in purchase.Lines.Where(l => !known.ContainsKey(l.ArticleId)).GroupBy(l => l.ArticleId))
        {
            Append(shop, purchase.Id, lines);
        }
    }

    private static void Append(ShopWriter shop, string purchaseId, IGrouping<string, LineRow> lines)
    {
        var article = shop.Get(ShopTables.Articles, lines.Key);
        var row = new PurchaseCostRow
        {
            ArticleId = article.Id,
            DocumentId = purchaseId,
            Place = shop.Ledger.Number(shop.Unit, shop.ShopId, "SELECT MAX(place) FROM purchase_cost WHERE shop_id=@shop AND article_id=@value", article.Id) + 1,
            IsWeighted = shop.IsOn("WeightedCost"),
            StockBeforeScaled = article.StockScaled,
            CostBeforeMinor = article.CostMinor,
            LastCostBeforeMinor = article.LastCostMinor,
        };
        Fill(row, lines);
        shop.Add(ShopTables.PurchaseCosts, row);
        (article.CostMinor, article.LastCostMinor) = (row.CostAfterMinor, row.LastCostAfterMinor);
        shop.Save(ShopTables.Articles, article);
    }

    /// <summary>
    /// Changes one row and carries the difference through the later purchases of the article up to its costs of today. A cost that a person typed by
    /// hand in between is respected: from there on nothing changes.
    /// </summary>
    private static void Rework(ShopWriter shop, PurchaseCostRow row, IReadOnlyCollection<LineRow> lines)
    {
        var (cost, lastCost) = (row.CostAfterMinor, row.LastCostAfterMinor);
        var moreStock = -row.QuantityScaled;
        Fill(row, lines);
        moreStock += row.QuantityScaled;
        shop.Save(ShopTables.PurchaseCosts, row);
        var (newCost, newLastCost) = (row.CostAfterMinor, row.LastCostAfterMinor);
        foreach (var later in shop.Where(ShopTables.PurchaseCosts, "article_id=@p0 AND place>@p1", row.ArticleId, row.Place).OrderBy(r => r.Place))
        {
            later.StockBeforeScaled += moreStock;
            later.CostBeforeMinor = later.CostBeforeMinor == cost ? newCost : later.CostBeforeMinor;
            later.LastCostBeforeMinor = later.LastCostBeforeMinor == lastCost ? newLastCost : later.LastCostBeforeMinor;
            (cost, lastCost) = (later.CostAfterMinor, later.LastCostAfterMinor);
            WorkOut(later);
            shop.Save(ShopTables.PurchaseCosts, later);
            (newCost, newLastCost) = (later.CostAfterMinor, later.LastCostAfterMinor);
        }

        var article = shop.Get(ShopTables.Articles, row.ArticleId);
        article.CostMinor = article.CostMinor == cost ? newCost : article.CostMinor;
        article.LastCostMinor = article.LastCostMinor == lastCost ? newLastCost : article.LastCostMinor;
        shop.Save(ShopTables.Articles, article);
    }

    private static void Fill(PurchaseCostRow row, IEnumerable<LineRow> lines)
    {
        var bought = lines.ToList();
        row.QuantityScaled = bought.Sum(l => l.QuantityScaled);
        row.AmountMinor = (long)bought.Sum(l => TradeMath.Line(l.QuantityScaled, l.CostMinor));
        row.UnitCostMinor = bought.LastOrDefault()?.CostMinor ?? 0;
        WorkOut(row);
    }

    private static void WorkOut(PurchaseCostRow row)
    {
        if (row.QuantityScaled == 0)
        {
            (row.CostAfterMinor, row.LastCostAfterMinor) = (row.CostBeforeMinor, row.LastCostBeforeMinor);
            return;
        }

        var onHand = Math.Max(0m, row.StockBeforeScaled);
        row.CostAfterMinor = row.IsWeighted
            ? (long)Math.Round((onHand * row.CostBeforeMinor + 1000m * row.AmountMinor) / (onHand + row.QuantityScaled), 0, MidpointRounding.AwayFromZero)
            : row.UnitCostMinor;
        row.LastCostAfterMinor = row.UnitCostMinor;
    }
}
