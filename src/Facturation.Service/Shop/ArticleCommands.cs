using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core.Domain.Stock;

namespace Facturation.Service.Shop;

/// <summary>Articles, their families and the stock counts.</summary>
internal static class ArticleCommands
{
    /// <summary>The list of article families in the table of names.</summary>
    internal const string Family = "Family";

    private const long WholePercent = 10_000;
    private const int MostAtOnce = 500;

    /// <summary>Adds articles or changes existing ones. The stock of an existing article only moves through documents and counts.</summary>
    internal static string Save(ShopWriter shop, SaveArticlesPayload payload)
    {
        ShopRefusal.Unless(payload.Items is { Count: > 0 and <= MostAtOnce }, ShopErrors.InvalidField);
        var isNew = payload.Items.All(i => i?.Id == null);
        foreach (var item in payload.Items)
        {
            SaveOne(shop, item);
        }

        shop.Log(isNew ? "ArticleAdded" : "ArticleChanged", payload.Items.Count == 1 ? payload.Items[0].Label : payload.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return payload.Items[0].Id;
    }

    /// <summary>Removes an article nobody ever bought or sold.</summary>
    internal static string Remove(ShopWriter shop, RowPayload payload)
    {
        var article = shop.Get(ShopTables.Articles, payload.Id);
        ShopRefusal.Unless(article.Active, ShopErrors.NotFound);
        var uses = shop.Ledger.Number(
            shop.Unit, shop.ShopId, "SELECT EXISTS(SELECT 1 FROM trade_line WHERE shop_id=@shop AND article_id=@value) + EXISTS(SELECT 1 FROM document_line WHERE item_id=@value)", article.Id);
        ShopRefusal.Unless(uses == 0, ShopErrors.InUse);
        article.Active = false;
        article.Sku = null;
        article.Barcode = null;
        shop.Save(ShopTables.Articles, article);
        shop.Log("ArticleRemoved", article.Label);
        return article.Id;
    }

    /// <summary>Sets the counted quantity of articles and keeps the difference in the journal.</summary>
    internal static string Count(ShopWriter shop, CountStockPayload payload)
    {
        ShopRefusal.Unless(payload.Items is { Count: > 0 and <= MostAtOnce }, ShopErrors.InvalidField);
        var counted = new List<CountRow>();
        foreach (var count in payload.Items)
        {
            var article = shop.Get(ShopTables.Articles, count.ArticleId);
            ShopRefusal.Unless(article.Active && article.StockTracked, ShopErrors.NotFound);
            ShopRefusal.Unless(count.AfterScaled is >= 0 and <= TradeMath.LargestQuantity, ShopErrors.InvalidField);
            if (count.AfterScaled == article.StockScaled)
            {
                continue;
            }

            counted.Add(shop.Add(ShopTables.Counts, new CountRow
            {
                ArticleId = article.Id,
                Date = shop.Now,
                UserName = shop.UserName,
                BeforeScaled = article.StockScaled,
                AfterScaled = count.AfterScaled,
                CostMinor = article.CostMinor,
                Reason = ShopWriter.Clean(count.Reason),
                Remark = ShopWriter.Clean(count.Remark, 1000),
            }));
            shop.MoveStock(article.Id, count.AfterScaled - article.StockScaled, StockMovementKind.Adjustment, null, ShopWriter.Clean(count.Reason));
            shop.Log("StockCounted", article.Label);
        }

        PhotoCommands.JoinCounts(shop, counted, payload.PhotoIds);

        return payload.Items[0].ArticleId;
    }

    /// <summary>Adds a family or an expense type, or renames one everywhere it is used.</summary>
    internal static string SaveName(ShopWriter shop, SaveNamePayload payload)
    {
        var name = ShopWriter.Clean(payload.Name);
        shop.Need(payload.Kind == Family ? RightsCatalog.EditArticles : RightsCatalog.Expenses);
        ShopRefusal.Unless(name.Length > 0 && payload.Kind is Family or MoneyCommands.ExpenseType, ShopErrors.InvalidField);
        if (name == payload.OldName)
        {
            return name;
        }

        ShopRefusal.Unless(FindName(shop, payload.Kind, name) == null, ShopErrors.Taken);
        if (payload.OldName == null)
        {
            EnsureName(shop, payload.Kind, name);
        }
        else
        {
            Rename(shop, payload.Kind, payload.OldName, name);
        }

        shop.Log(payload.Kind, name);
        return name;
    }

    /// <summary>Removes a family without articles, or an expense type.</summary>
    internal static string RemoveName(ShopWriter shop, SaveNamePayload payload)
    {
        shop.Need(payload.Kind == Family ? RightsCatalog.EditArticles : RightsCatalog.Expenses);
        var row = FindName(shop, payload.Kind, payload.Name) ?? throw new ShopRefusal(ShopErrors.NotFound);
        ShopRefusal.Unless(payload.Kind != Family || shop.Where(ShopTables.Articles, "family=@p0 AND active=1", row.Name).Count == 0, ShopErrors.InUse);
        row.Active = false;
        shop.Save(ShopTables.Names, row);
        shop.Log(payload.Kind + "Removed", row.Name);
        return row.Name;
    }

    /// <summary>Adds a name to a short list when it is not there yet.</summary>
    internal static void EnsureName(ShopWriter shop, string kind, string name)
    {
        if (name.Length > 0 && FindName(shop, kind, name) == null)
        {
            shop.Add(ShopTables.Names, new NameRow { Kind = kind, Name = name });
        }
    }

    private static NameRow FindName(ShopWriter shop, string kind, string name) =>
        shop.Where(ShopTables.Names, "kind=@p0 AND name=@p1 AND active=1", kind, name).FirstOrDefault();

    private static void Rename(ShopWriter shop, string kind, string oldName, string name)
    {
        var row = FindName(shop, kind, oldName) ?? throw new ShopRefusal(ShopErrors.NotFound);
        row.Name = name;
        shop.Save(ShopTables.Names, row);
        foreach (var article in kind == Family ? shop.Where(ShopTables.Articles, "family=@p0", oldName) : new())
        {
            article.Family = name;
            shop.Save(ShopTables.Articles, article);
        }
    }

    private static void SaveOne(ShopWriter shop, ArticleRow item)
    {
        ShopRefusal.Unless(item != null, ShopErrors.InvalidField);
        var old = item.Id == null ? null : shop.Get(ShopTables.Articles, item.Id);
        ShopRefusal.Unless(old == null || old.Active, ShopErrors.NotFound);
        if (!shop.May(RightsCatalog.SeeCosts))
        {
            // The person was never shown the costs, so what the screen sent about them means nothing.
            (item.CostMinor, item.LastCostMinor) = (old?.CostMinor ?? 0, old?.LastCostMinor ?? 0);
        }

        CheckFields(item);
        CheckCodes(shop, item);
        item.Active = true;
        item.StockTracked = item.Kind != 1;
        EnsureName(shop, Family, item.Family);
        if (old != null)
        {
            ShopRefusal.Unless(item.StockTracked || old.StockScaled == 0, ShopErrors.InvalidField);
            item.OpeningStockScaled = old.OpeningStockScaled;
            shop.Save(ShopTables.Articles, item);
            return;
        }

        var opening = item.StockTracked ? item.StockScaled : 0;
        item.OpeningStockScaled = opening;
        item.LastCostMinor = item.CostMinor;
        shop.Add(ShopTables.Articles, item);
        shop.MoveStock(item.Id, opening, StockMovementKind.Opening, null);
    }

    private static void CheckFields(ArticleRow item)
    {
        item.Label = ShopWriter.Clean(item.Label);
        item.Sku = NullIfEmpty(ShopWriter.Clean(item.Sku, 64));
        item.Barcode = NullIfEmpty(ShopWriter.Clean(item.Barcode, 64));
        item.Family = ShopWriter.Clean(item.Family);
        item.Class2 = ShopWriter.Clean(item.Class2);
        item.Class3 = ShopWriter.Clean(item.Class3);
        item.Unit = ShopWriter.Clean(item.Unit, 20);
        item.Location = ShopWriter.Clean(item.Location);
        item.Notes = ShopWriter.Clean(item.Notes, 4000);
        ShopWriter.Amount(item.PriceMinor);
        ShopWriter.Amount(item.CostMinor);
        ShopWriter.Amount(item.LastCostMinor);
        ShopRefusal.Unless(
            item.Label.Length > 0
            && item.Kind is >= 0 and <= 3
            && item.TaxRateScaled is >= 0 and <= WholePercent
            && item.DiscountScaled is >= 0 and <= WholePercent
            && item.AlertLevelScaled is >= 0 and <= TradeMath.LargestQuantity
            && (item.Id != null || item.StockScaled is >= 0 and <= TradeMath.LargestQuantity),
            ShopErrors.InvalidField);
    }

    /// <summary>A code typed at the counter must lead to one article only, in upper or lower case.</summary>
    private static void CheckCodes(ShopWriter shop, ArticleRow item)
    {
        bool IsTaken(string column, string code) => code != null && shop.Where(ShopTables.Articles, "lower(" + column + ")=lower(@p0)", code).Any(a => a.Id != item.Id);
        ShopRefusal.Unless(!IsTaken("sku", item.Sku) && !IsTaken("barcode", item.Barcode), ShopErrors.Taken);
    }

    private static string NullIfEmpty(string text) => text.Length == 0 ? null : text;
}
