using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Core.Domain.Stock;
using Facturation.Platform.Ipc;

namespace Facturation.Service.Shop;

/// <summary>Recording a purchase, and changing one that was recorded (ADR 0020). <see cref="DocumentCommands"/> has already checked the fields, lines and amounts.</summary>
internal static class PurchaseCommands
{
    /// <summary>Saves a new purchase: the stock, the costs and the debt go up, and what is paid at once goes out.</summary>
    internal static void Record(ShopWriter shop, DocumentRow purchase, PartyRow supplier)
    {
        CheckHeading(shop, purchase);
        DocumentCommands.Store(shop, purchase);
        PurchaseCosts.Add(shop, purchase);
        SetPrices(shop, purchase, null);
        DocumentCommands.MoveStock(shop, purchase, 1, StockMovementKind.Receipt);
        Pay(shop, purchase, supplier);
        if (supplier != null)
        {
            supplier.DueDate = purchase.DueDate ?? supplier.DueDate;
            shop.MoveBalance(supplier, Debt(purchase), purchase.Kind);
        }
    }

    /// <summary>
    /// Replaces a recorded purchase. The old version is kept, and stock, costs, debt and money move by the difference. When goods of the purchase went
    /// back, its number and supplier stay and no line may fall under what went back.
    /// </summary>
    internal static void Change(ShopWriter shop, DocumentRow purchase, DocumentRow old, PartyRow supplier)
    {
        ShopRefusal.Unless(!old.Cancelled, ShopErrors.AlreadyDone);
        CheckHeading(shop, purchase);
        CheckReturns(shop, purchase, old);
        shop.Add(ShopTables.PurchaseVersions, new PurchaseVersionRow { DocumentId = old.Id, ReplacedChangeNo = old.ChangeNo, Date = shop.Now, UserName = shop.UserName, Content = WireJson.Write(old) });
        purchase.UserName = old.UserName;
        purchase.BalanceBeforeMinor = purchase.PartyId == old.PartyId ? old.BalanceBeforeMinor : purchase.BalanceBeforeMinor;

        // The lines go first: the database accepts that only while the purchase is still the version that was copied.
        shop.Ledger.RemoveLines(shop.Unit, shop.ShopId, old.Id);
        shop.Save(ShopTables.Documents, purchase);
        DocumentCommands.StoreLines(shop, purchase);
        PurchaseCosts.Replace(shop, purchase);
        SetPrices(shop, purchase, old);
        MoveStockByDifference(shop, purchase, old);
        if (!IsPaidTheSame(purchase, old))
        {
            shop.CancelMoney(shop.Where(ShopTables.Money, "document_id=@p0", old.Id));
            Pay(shop, purchase, supplier);
        }

        MoveDebt(shop, purchase, old, supplier);
    }

    /// <summary>What the purchase left to pay.</summary>
    private static long Debt(DocumentRow purchase) => DocumentCommands.Gross(purchase) - purchase.PaidMinor;

    private static void CheckHeading(ShopWriter shop, DocumentRow purchase)
    {
        ShopRefusal.Unless(purchase.Number.Length > 0, ShopErrors.InvalidField);
        ShopRefusal.Unless(shop.Where(ShopTables.Documents, "kind=@p0 AND number=@p1", purchase.Kind, purchase.Number).TrueForAll(d => d.Id == purchase.Id), ShopErrors.Taken);
        ShopRefusal.Unless(purchase.PaidMinor <= DocumentCommands.Gross(purchase), ShopErrors.AmountsDiffer);
    }

    private static void CheckReturns(ShopWriter shop, DocumentRow purchase, DocumentRow old)
    {
        var back = DocumentCommands.ReturnsOf(shop, old).SelectMany(r => shop.WithLines(r).Lines).ToLookup(l => l.ArticleId, l => l.QuantityScaled);
        if (back.Count > 0)
        {
            ShopRefusal.Unless(purchase.Number == old.Number && purchase.PartyId == old.PartyId, ShopErrors.HasReturns);
            ShopRefusal.Unless(back.All(b => purchase.Lines.Where(l => l.ArticleId == b.Key).Sum(l => l.QuantityScaled) >= b.Sum()), ShopErrors.BelowReturned);
        }
    }

    /// <summary>The sale price typed on a line becomes the price of the article. On a changed purchase only a price that was changed counts.</summary>
    private static void SetPrices(ShopWriter shop, DocumentRow purchase, DocumentRow old)
    {
        foreach (var line in purchase.Lines.Where(l => old?.Lines.Any(o => o.ArticleId == l.ArticleId && o.PriceMinor == l.PriceMinor) != true))
        {
            var article = shop.Get(ShopTables.Articles, line.ArticleId);
            article.PriceMinor = line.PriceMinor;
            shop.Save(ShopTables.Articles, article);
        }
    }

    private static void MoveStockByDifference(ShopWriter shop, DocumentRow purchase, DocumentRow old)
    {
        var differences = purchase.Lines.Select(l => (l.ArticleId, Quantity: l.QuantityScaled)).Concat(old.Lines.Select(l => (l.ArticleId, Quantity: -l.QuantityScaled)));
        foreach (var article in differences.GroupBy(d => d.ArticleId, d => d.Quantity))
        {
            var more = article.Sum();
            shop.MoveStock(article.Key, more, more > 0 ? StockMovementKind.Receipt : StockMovementKind.Cancellation, purchase.Id);
        }
    }

    private static bool IsPaidTheSame(DocumentRow purchase, DocumentRow old) =>
        (purchase.PaidMinor, purchase.Mode, purchase.AccountId, purchase.PieceNumber, purchase.Date, purchase.PartyId)
        == (old.PaidMinor, old.Mode, old.AccountId, old.PieceNumber, old.Date, old.PartyId);

    private static void Pay(ShopWriter shop, DocumentRow purchase, PartyRow supplier) =>
        DocumentCommands.AddMoney(shop, purchase, supplier, "SupplierPayment", -purchase.PaidMinor);

    private static void MoveDebt(ShopWriter shop, DocumentRow purchase, DocumentRow old, PartyRow supplier)
    {
        const string reason = "PurchaseChanged";
        var isSame = purchase.PartyId == old.PartyId;
        if (!isSame && old.PartyId != null)
        {
            shop.MoveBalance(shop.Get(ShopTables.Parties, old.PartyId), -Debt(old), reason);
        }

        if (supplier != null)
        {
            supplier.DueDate = purchase.DueDate ?? supplier.DueDate;
            shop.MoveBalance(supplier, Debt(purchase) - (isSame ? Debt(old) : 0), reason);
        }
    }
}
