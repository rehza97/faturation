using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Repositories;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>Sales, returns, purchases, orders and quotes: recording, cancelling, delivering and invoicing (ADR 0019).</summary>
internal static class DocumentCommands
{
    private const int MostLines = 1000;
    private static readonly string[] ForManagers = { "CustomerReturn", "Purchase", "SupplierReturn", "Order" };

    /// <summary>Records a document. The number, the costs and the amounts are worked out here; amounts that differ from the ones shown are refused.</summary>
    internal static string Record(ShopWriter shop, RecordDocumentPayload payload, PasswordHasher hasher)
    {
        var document = payload.Document;
        ShopRefusal.Unless(document?.Kind is "Sale" or "Quote" || ForManagers.Contains(document?.Kind), ShopErrors.InvalidField);
        shop.Need(RightToRecord(document.Kind));
        if (payload.WantsInvoice && document.Kind == "Sale")
        {
            shop.Need(RightsCatalog.MakeInvoice);
        }

        var canChange = document.Kind is "Order" or "Quote" or "Purchase";
        ShopRefusal.Unless((document.Id == null || canChange) && (!payload.WantsInvoice || document.Kind is "Sale" or "CustomerReturn"), ShopErrors.InvalidField);
        ShopRefusal.Unless(document.Kind == "CustomerReturn" || payload.PhotoIds is null or { Count: 0 }, ShopErrors.InvalidField);
        CheckFields(document);
        CheckDate(shop, document, payload.WantsInvoice);
        var party = PartyOf(shop, document);
        var old = document.Kind == "Purchase" && document.Id != null ? shop.Document(document.Id) : null;
        ShopRefusal.Unless(old == null || old.Kind == document.Kind, ShopErrors.InvalidField);
        PrepareLines(shop, document, old ?? SourceOf(shop, document));
        CheckSeller(shop, document);
        CheckAmounts(shop, document, payload.WantsInvoice);
        document.Cancelled = false;
        document.UserName = shop.UserName;
        document.BalanceBeforeMinor = party?.BalanceMinor ?? 0;
        document.AccountId = shop.AccountFor(document.Mode, document.AccountId);
        switch (document.Kind)
        {
            case "Sale":
                RecordSale(shop, document, party, payload.WantsInvoice, hasher);
                break;
            case "CustomerReturn":
                RecordCustomerReturn(shop, document, party, payload.WantsInvoice);
                PhotoCommands.JoinReturn(shop, document, payload.PhotoIds);
                break;
            case "Purchase" when old != null:
                PurchaseCommands.Change(shop, document, old, party);
                break;
            case "Purchase":
                PurchaseCommands.Record(shop, document, party);
                break;
            case "SupplierReturn":
                RecordSupplierReturn(shop, document, party);
                break;
            default:
                RecordIntent(shop, document);
                break;
        }

        shop.Log(old == null ? document.Kind : "DocumentChanged", document.Number);
        return document.Id;
    }

    /// <summary>Changes what does not touch an amount: the way it was paid, the due day, the carrier, the remark, the supplier's invoice number.</summary>
    internal static string Edit(ShopWriter shop, EditDocumentPayload payload)
    {
        var document = shop.Document(payload.Id);
        ShopRefusal.Unless(document.Kind is "Sale" or "Purchase", ShopErrors.InvalidField);
        shop.Need(document.Kind == "Sale" ? RightsCatalog.EditSales : RightsCatalog.Buy);
        ShopRefusal.Unless(!document.Cancelled, ShopErrors.AlreadyDone);
        var isInvoiced = document.Kind == "Sale" && document.InvoiceNumber != null;

        // The stamp duty of an invoice depends on the way it was paid, so that stays even when the settings leave the note open.
        ShopRefusal.Unless(!isInvoiced || (!shop.IsOn("LockInvoiced") && payload.Mode == document.Mode), ShopErrors.Invoiced);
        ShopRefusal.Unless(PayModes.IsPaid(payload.Mode) || (payload.Mode == PayModes.Later && document.PaidMinor == 0), ShopErrors.InvalidField);
        if (payload.Mode != document.Mode)
        {
            ChangeMode(shop, document, payload.Mode);
        }

        document.DueDate = Gross(document) > document.PaidMinor ? ShopWriter.ReadDay(payload.DueDate) : null;
        document.Carrier = ShopWriter.Clean(payload.Carrier);
        document.Remark = ShopWriter.Clean(payload.Remark, 1000);
        if (document.Kind == "Purchase")
        {
            document.InvoiceNumber = NullIfEmpty(ShopWriter.Clean(payload.InvoiceNumber, 64));
        }

        shop.Save(ShopTables.Documents, document);
        shop.Log("DocumentChanged", document.Number);
        return document.Id;
    }

    /// <summary>Cancels a sale, a purchase, a return, an order or a quote, and undoes what it did to the stock, the money and the account.</summary>
    internal static string Cancel(ShopWriter shop, RowPayload payload)
    {
        var document = shop.Document(payload.Id);
        ShopRefusal.Unless(document.Kind is "Sale" or "Purchase" or "CustomerReturn" or "SupplierReturn" or "Order" or "Quote", ShopErrors.InvalidField);
        shop.Need(RightToCancel(document.Kind));
        if (document.Kind == "Sale" && document.InvoiceNumber != null)
        {
            ShopRefusal.Unless(!shop.IsOn("LockInvoiced") && NotesOf(shop, document.InvoiceNumber).Count == 1, ShopErrors.Invoiced);
            CancelInvoiceRow(shop, document.InvoiceNumber);
        }

        if (document.Kind == "CustomerReturn" && !document.Cancelled)
        {
            // The goods leave again with the client; the credit note, if there is one, no longer counts but keeps its number.
            CheckStock(shop, document.Lines);
            if (document.InvoiceNumber != null)
            {
                CancelInvoiceRow(shop, document.InvoiceNumber);
            }
        }

        CancelOne(shop, document);
        return document.Id;
    }

    /// <summary>Cancels an invoice with all its delivery notes. The number stays used.</summary>
    internal static string CancelInvoice(ShopWriter shop, RowPayload payload)
    {
        var invoice = shop.Get(ShopTables.Invoices, payload.Id);
        ShopRefusal.Unless(invoice.Kind == "Invoice", ShopErrors.InvalidField);
        CancelInvoiceRow(shop, invoice.Number);
        foreach (var note in NotesOf(shop, invoice.Number))
        {
            CancelOne(shop, shop.WithLines(note));
        }

        return invoice.Id;
    }

    /// <summary>Makes one invoice out of delivery notes of the same client: VAT and stamp duty are added to what the client owes.</summary>
    internal static string MakeInvoice(ShopWriter shop, RowsPayload payload)
    {
        ShopRefusal.Unless(payload.Ids is { Count: > 0 and <= MostLines } && payload.Ids.Distinct().Count() == payload.Ids.Count, ShopErrors.InvalidField);
        var notes = payload.Ids.Select(shop.Document).ToList();
        ShopRefusal.Unless(notes.TrueForAll(n => n.Kind == "Sale" && n.PartyId == notes[0].PartyId && n.IsTaxIncluded == notes[0].IsTaxIncluded), ShopErrors.InvalidField);
        ShopRefusal.Unless(notes.TrueForAll(n => !n.Cancelled && n.InvoiceNumber == null), ShopErrors.AlreadyDone);
        var client = ClientWithTaxNumbers(notes[0].PartyId == null ? null : shop.Party(notes[0].PartyId));
        var before = notes.Sum(Gross);
        foreach (var note in notes)
        {
            note.VatMinor = VatOf(note);
        }

        // The stamp duty is on what is paid in cash, so the notes paid another way do not count, whatever their order.
        var inCash = notes.Where(n => n.Mode == PayModes.Cash).ToList();
        if (inCash.Count > 0)
        {
            ShopRefusal.Unless(!TradeMath.IsTooMuchCash(inCash.Sum(Gross), shop.Setting), ShopErrors.TooMuchCash);
            inCash[0].StampMinor = (long)TradeMath.Stamp(inCash.Sum(Gross), shop.Setting);
        }

        var invoice = AddInvoice(shop, notes, client, shop.Now);
        notes.ForEach(n => shop.Save(ShopTables.Documents, n));
        shop.MoveBalance(client, before - notes.Sum(Gross), "Invoice");
        shop.Log("Invoice", invoice.Number);
        return invoice.Id;
    }

    /// <summary>Hands over goods that were sold but not delivered yet: only now do they leave the stock.</summary>
    internal static string Deliver(ShopWriter shop, RowPayload payload)
    {
        var line = shop.Get(ShopTables.Lines, payload.Id);
        var sale = shop.Get(ShopTables.Documents, line.DocumentId);
        ShopRefusal.Unless(sale.Kind == "Sale" && !sale.Cancelled && !line.Delivered, ShopErrors.AlreadyDone);
        CheckStock(shop, new[] { line });
        line.Delivered = true;
        shop.Save(ShopTables.Lines, line);
        shop.Save(ShopTables.Documents, sale);
        shop.MoveStock(line.ArticleId, -line.QuantityScaled, StockMovementKind.Sale, sale.Id);
        shop.Log("Delivery", line.Label);
        return line.Id;
    }

    // ---- One kind each ----

    private static void RecordSale(ShopWriter shop, DocumentRow sale, PartyRow client, bool wantsInvoice, PasswordHasher hasher)
    {
        var units = shop.IsOn("CheckUnits") ? sale.Lines.Where(l => l.QuantityScaled % 1000 != 0).Select(l => shop.Get(ShopTables.Articles, l.ArticleId)) : Array.Empty<ArticleRow>();
        ShopRefusal.Unless(units.All(a => a.Unit != "U"), ShopErrors.WholeUnits);
        CheckStock(shop, sale.Lines.Where(l => l.Delivered));
        CheckCredit(shop, sale, client, hasher);
        sale.Number = shop.NextNumber(sale.Kind);
        if (wantsInvoice)
        {
            AddInvoice(shop, new[] { sale }, ClientWithTaxNumbers(client), sale.Date);
        }

        Store(shop, sale);
        MoveStock(shop, sale, -1, StockMovementKind.Sale);
        AddMoney(shop, sale, client, "Sale", sale.PaidMinor);
        if (client != null)
        {
            client.DueDate = sale.DueDate ?? client.DueDate;
            shop.MoveBalance(client, sale.PaidMinor - Gross(sale), sale.Kind);
        }
    }

    private static void RecordCustomerReturn(ShopWriter shop, DocumentRow back, PartyRow client, bool wantsCreditNote)
    {
        ShopRefusal.Unless(client != null || back.Refunded, ShopErrors.UnpaidNeedsClient);
        if (back.SourceNumber != null)
        {
            CheckReturnable(shop, back, "Sale");
            TakeSoldCosts(back, SourceOf(shop, back, "Sale"));
        }

        back.Number = shop.NextNumber(back.Kind);
        if (wantsCreditNote)
        {
            AddCreditNote(shop, back);
        }

        Store(shop, back);
        MoveStock(shop, back, 1, StockMovementKind.Return);
        Settle(shop, back, client, "ClientRefund", 1);
    }

    private static void RecordSupplierReturn(ShopWriter shop, DocumentRow back, PartyRow supplier)
    {
        ShopRefusal.Unless(back.SourceNumber != null && (supplier != null || back.Refunded), ShopErrors.InvalidField);
        CheckReturnable(shop, back, "Purchase");
        foreach (var lines in back.Lines.GroupBy(l => l.ArticleId))
        {
            ShopRefusal.Unless(lines.Sum(l => l.QuantityScaled) <= shop.Get(ShopTables.Articles, lines.Key).StockScaled, ShopErrors.NotEnoughStock);
        }

        back.Number = shop.NextNumber(back.Kind);
        Store(shop, back);
        MoveStock(shop, back, -1, StockMovementKind.Return);
        Settle(shop, back, supplier, "SupplierRefund", -1);
    }

    /// <summary>An order or a quote moves nothing. Changing one keeps its number and its day.</summary>
    private static void RecordIntent(ShopWriter shop, DocumentRow intent)
    {
        ShopRefusal.Unless(intent.PaidMinor == 0, ShopErrors.InvalidField);
        if (intent.Id == null)
        {
            intent.Number = shop.NextNumber(intent.Kind);
            Store(shop, intent);
            return;
        }

        var old = shop.Get(ShopTables.Documents, intent.Id);
        ShopRefusal.Unless(old.Kind == intent.Kind, ShopErrors.InvalidField);
        ShopRefusal.Unless(!old.Cancelled, ShopErrors.AlreadyDone);
        intent.Number = old.Number;
        intent.Date = old.Date;
        shop.Save(ShopTables.Documents, intent);
        shop.Ledger.RemoveLines(shop.Unit, shop.ShopId, intent.Id);
        StoreLines(shop, intent);
    }

    // ---- Checks ----

    private static string RightToRecord(string kind) => kind switch
    {
        "Sale" => RightsCatalog.Sell,
        "Quote" => RightsCatalog.Quotes,
        "CustomerReturn" => RightsCatalog.CustomerReturns,
        "Purchase" => RightsCatalog.Buy,
        "SupplierReturn" => RightsCatalog.SupplierReturns,
        _ => RightsCatalog.Orders,
    };

    private static string RightToCancel(string kind) => kind switch
    {
        "Sale" or "Quote" => RightsCatalog.EditSales,
        "Purchase" => RightsCatalog.CancelPurchases,
        _ => RightToRecord(kind),
    };

    /// <summary>Somebody may be kept from selling under the list price, or from selling some families.</summary>
    private static void CheckSeller(ShopWriter shop, DocumentRow document)
    {
        if (document.Kind is not ("Sale" or "Quote"))
        {
            return;
        }

        var mayDiscount = shop.May(RightsCatalog.Discount);
        ShopRefusal.Unless(mayDiscount || document.DiscountMinor == 0, ShopErrors.DiscountRefused);
        foreach (var line in document.Lines)
        {
            var article = shop.Get(ShopTables.Articles, line.ArticleId);
            var listed = Math.Round(article.PriceMinor * (1m - article.DiscountScaled / 10_000m), MidpointRounding.ToEven);
            ShopRefusal.Unless(mayDiscount || line.PriceMinor >= listed, ShopErrors.DiscountRefused);
            ShopRefusal.Unless(!shop.May(RightsCatalog.RefusedFamily + article.Family), ShopErrors.FamilyRefused);
        }
    }

    private static void CheckFields(DocumentRow document)
    {
        document.Number = document.Kind == "Purchase" ? ShopWriter.Clean(document.Number, 64) : null;
        document.Date = ShopWriter.ReadMoment(document.Date);
        document.DueDate = ShopWriter.ReadDay(document.DueDate);
        document.InvoiceNumber = document.Kind == "Purchase" ? NullIfEmpty(ShopWriter.Clean(document.InvoiceNumber, 64)) : null;
        document.InvoiceDate = null;
        document.SourceNumber = document.Kind.EndsWith("Return", StringComparison.Ordinal) ? NullIfEmpty(ShopWriter.Clean(document.SourceNumber, 64)) : null;
        document.PartyBank = ShopWriter.Clean(document.PartyBank);
        document.PieceNumber = ShopWriter.Clean(document.PieceNumber);
        document.Carrier = ShopWriter.Clean(document.Carrier);
        document.Remark = ShopWriter.Clean(document.Remark, 1000);
        document.Refunded = document.Refunded && document.Kind.EndsWith("Return", StringComparison.Ordinal);
        ShopWriter.Amount(document.PaidMinor);
        ShopRefusal.Unless(PayModes.IsPaid(document.Mode) || (document.Mode == PayModes.Later && document.PaidMinor == 0), ShopErrors.InvalidField);
    }

    /// <summary>
    /// Nothing is dated in the days to come. Somebody who may not correct sales records them as they happen; a day of delay is for a sale that went
    /// past midnight. Invoices follow each other in time as their numbers do.
    /// </summary>
    private static void CheckDate(ShopWriter shop, DocumentRow document, bool wantsInvoice)
    {
        ShopRefusal.Unless(IsBefore(document.Date, shop.DaysAgo(-1)), ShopErrors.DateRefused);
        ShopRefusal.Unless(document.Kind != "Sale" || shop.May(RightsCatalog.EditSales) || !IsBefore(document.Date, shop.DaysAgo(1)), ShopErrors.DateRefused);
        if (wantsInvoice)
        {
            var last = shop.Ledger.LastInvoiceDate(shop.Unit, shop.ShopId, document.Kind == "Sale" ? "Invoice" : "CreditNote", shop.Now);
            var isThisYear = string.CompareOrdinal(document.Date, 0, shop.Now, 0, 4) == 0;
            ShopRefusal.Unless(isThisYear && (last == null || !IsBefore(document.Date, last)), ShopErrors.InvoiceDateRefused);
        }
    }

    /// <summary>True when a day comes before another one. The hour does not count.</summary>
    private static bool IsBefore(string moment, string other) => string.CompareOrdinal(moment, 0, other, 0, "yyyy-MM-dd".Length) < 0;

    private static PartyRow PartyOf(ShopWriter shop, DocumentRow document)
    {
        if (document.PartyId == null)
        {
            ShopRefusal.Unless(document.Kind != "Order", ShopErrors.InvalidField);
            return null;
        }

        var party = shop.Party(document.PartyId);
        ShopRefusal.Unless(party.IsSupplier == IsWithSupplier(document), ShopErrors.InvalidField);
        return party;
    }

    /// <summary>Checks the lines and freezes the name, the VAT rate and the cost of each article as they are now, or as they were on the
    /// purchase being changed or on the note the goods come back from: a rate changed since then does not count.</summary>
    private static void PrepareLines(ShopWriter shop, DocumentRow document, DocumentRow old)
    {
        ShopRefusal.Unless(document.Lines is { Count: > 0 and <= MostLines }, ShopErrors.InvalidLines);
        var number = 0;
        foreach (var line in document.Lines)
        {
            ShopRefusal.Unless(line != null && line.QuantityScaled is > 0 and <= TradeMath.LargestQuantity, ShopErrors.InvalidLines);
            ShopWriter.Amount(line.PriceMinor);
            ShopWriter.Amount(line.CostMinor);
            var article = shop.Get(ShopTables.Articles, line.ArticleId);
            ShopRefusal.Unless(article.Active, ShopErrors.NotFound);
            line.LineNo = ++number;
            var before = old?.Lines.Find(l => l.ArticleId == line.ArticleId);
            line.Label = before?.Label ?? article.Label;
            line.TaxRateScaled = before?.TaxRateScaled ?? article.TaxRateScaled;
            line.Delivered = line.Delivered || document.Kind != "Sale";
            line.CostMinor = IsWithSupplier(document) ? line.CostMinor : shop.IsOn("ProfitBasis") ? article.CostMinor : article.LastCostMinor;
        }
    }

    /// <summary>Works the amounts out again. What the person saw and agreed to must be what is saved.</summary>
    private static void CheckAmounts(ShopWriter shop, DocumentRow document, bool wantsInvoice)
    {
        var lines = LinesTotal(document);
        ShopRefusal.Unless(lines <= TradeMath.LargestAmount && document.DiscountMinor >= 0 && document.DiscountMinor <= lines, ShopErrors.InvalidLines);
        CheckReturnAmounts(shop, document);
        var mayLeaveVatOut = !wantsInvoice && !document.IsTaxIncluded;
        ShopRefusal.Unless(document.VatMinor == VatOf(document) || (mayLeaveVatOut && document.VatMinor == 0), ShopErrors.AmountsDiffer);

        var stampSent = document.StampMinor;
        document.StampMinor = 0;
        var isCashInvoice = wantsInvoice && document.Kind == "Sale" && document.Mode == PayModes.Cash;

        // On a supplier's invoice the person says whether the supplier counted the stamp duty.
        var mayHaveStamp = document.Kind == "Purchase" && document.InvoiceNumber != null && document.Mode == PayModes.Cash;
        ShopRefusal.Unless(
            (stampSent == 0 && !isCashInvoice) || ((isCashInvoice || mayHaveStamp) && stampSent == TradeMath.Stamp(Gross(document), shop.Setting)), ShopErrors.AmountsDiffer);
        document.StampMinor = stampSent;
        ShopRefusal.Unless(!isCashInvoice || !TradeMath.IsTooMuchCash(Gross(document), shop.Setting), ShopErrors.TooMuchCash);
    }

    /// <summary>
    /// A client gets back what was asked for the goods: the same kind of price as on the old note, less the note's discount in proportion, and no VAT
    /// that was never charged. A return to a supplier is settled at the purchase price typed.
    /// </summary>
    private static void CheckReturnAmounts(ShopWriter shop, DocumentRow back)
    {
        if (!back.Kind.EndsWith("Return", StringComparison.Ordinal))
        {
            return;
        }

        var source = back.Kind == "CustomerReturn" && back.SourceNumber != null ? SourceOf(shop, back, "Sale") : null;
        var discount = source == null ? 0 : (long)TradeMath.Share(source.DiscountMinor, LinesTotal(back), LinesTotal(source));

        // Without an old note the shop says itself whether its sale prices hold the VAT; a purchase price never does.
        var isRightKind = source != null ? back.IsTaxIncluded == source.IsTaxIncluded : !back.IsTaxIncluded || back.Kind == "CustomerReturn";
        ShopRefusal.Unless(back.PaidMinor == 0 && back.DiscountMinor == discount && isRightKind, ShopErrors.AmountsDiffer);
        ShopRefusal.Unless(back.VatMinor == 0 || (back.Kind == "CustomerReturn" && (source == null || source.VatMinor > 0)), ShopErrors.AmountsDiffer);
    }

    private static void CheckStock(ShopWriter shop, IEnumerable<LineRow> lines)
    {
        if (!shop.IsOn("BlockStock"))
        {
            return;
        }

        foreach (var group in lines.GroupBy(l => l.ArticleId))
        {
            var article = shop.Get(ShopTables.Articles, group.Key);
            ShopRefusal.Unless(!article.StockTracked || group.Sum(l => l.QuantityScaled) <= article.StockScaled, ShopErrors.NotEnoughStock);
        }
    }

    /// <summary>The walk-in client pays exactly the total. A named client may owe, within the credit rules of the settings.</summary>
    private static void CheckCredit(ShopWriter shop, DocumentRow sale, PartyRow client, PasswordHasher hasher)
    {
        var gross = Gross(sale);
        if (client == null)
        {
            ShopRefusal.Unless(sale.PaidMinor >= gross, ShopErrors.UnpaidNeedsClient);
            ShopRefusal.Unless(sale.PaidMinor == gross, ShopErrors.AmountsDiffer);
            return;
        }

        var credit = gross - Math.Max(0, client.BalanceMinor) - sale.PaidMinor;
        if (credit <= 0)
        {
            return;
        }

        var debt = credit + Math.Max(0, -client.BalanceMinor);
        ShopRefusal.Unless(shop.Setting("Credit") != "0", ShopErrors.CreditRefused);
        ShopRefusal.Unless(client.CreditLimitMinor == 0 || debt <= client.CreditLimitMinor || !shop.IsOn("CreditLimitBlock"), ShopErrors.CreditLimit);
        if (shop.Setting("Credit") == "2")
        {
            var code = shop.Ledger.CreditCode(shop.Unit, shop.ShopId, client.Id);
            ShopRefusal.Unless(code != null && !string.IsNullOrEmpty(shop.Secret) && hasher.Verify(shop.Secret, code), ShopErrors.CreditCode);
        }
    }

    /// <summary>No more may come back than was delivered on the old document, less what came back already.</summary>
    private static void CheckReturnable(ShopWriter shop, DocumentRow back, string sourceKind)
    {
        var source = SourceOf(shop, back, sourceKind);
        var given = source.Lines.Where(l => l.Delivered).ToLookup(l => l.ArticleId, l => l.QuantityScaled);
        var taken = ReturnsOf(shop, source).SelectMany(r => shop.WithLines(r).Lines).Concat(back.Lines).ToLookup(l => l.ArticleId, l => l.QuantityScaled);
        ShopRefusal.Unless(back.Lines.All(l => taken[l.ArticleId].Sum() <= given[l.ArticleId].Sum()), ShopErrors.TooManyReturned);
    }

    /// <summary>Goods come back at what they had cost when they were sold, so the profit of that sale is taken back exactly.</summary>
    private static void TakeSoldCosts(DocumentRow back, DocumentRow source)
    {
        foreach (var line in back.Lines)
        {
            line.CostMinor = source.Lines.First(l => l.ArticleId == line.ArticleId).CostMinor;
        }
    }

    /// <summary>The old document a return comes from, with its lines; null for a document that comes from none.</summary>
    private static DocumentRow SourceOf(ShopWriter shop, DocumentRow document) =>
        document.SourceNumber == null ? null : SourceOf(shop, document, document.Kind == "CustomerReturn" ? "Sale" : "Purchase");

    /// <summary>The old document a return comes from, with its lines, or a refusal.</summary>
    private static DocumentRow SourceOf(ShopWriter shop, DocumentRow back, string sourceKind)
    {
        var source = shop.Where(ShopTables.Documents, "kind=@p0 AND number=@p1", sourceKind, back.SourceNumber).SingleOrDefault();
        ShopRefusal.Unless(source is { Cancelled: false } && source.PartyId == back.PartyId, ShopErrors.NotFound);
        return shop.WithLines(source);
    }

    private static PartyRow ClientWithTaxNumbers(PartyRow client)
    {
        ShopRefusal.Unless(
            client != null && client.TradeRegister.Length > 0 && client.TaxNumber.Length > 0 && client.TaxArticle.Length > 0 && client.StatisticsNumber.Length > 0,
            ShopErrors.TaxNumbersMissing);
        return client;
    }

    // ---- Writing ----

    /// <summary>Adds a document with its lines.</summary>
    internal static void Store(ShopWriter shop, DocumentRow document)
    {
        shop.Add(ShopTables.Documents, document, keepsCommand: true);
        StoreLines(shop, document);
    }

    /// <summary>Adds the lines of a document.</summary>
    internal static void StoreLines(ShopWriter shop, DocumentRow document)
    {
        foreach (var line in document.Lines)
        {
            line.DocumentId = document.Id;
            shop.Add(ShopTables.Lines, line);
        }
    }

    /// <summary>Moves the stock of every delivered line: 1 for goods that come in, -1 for goods that go out.</summary>
    internal static void MoveStock(ShopWriter shop, DocumentRow document, int direction, StockMovementKind kind)
    {
        foreach (var line in document.Lines.Where(l => l.Delivered))
        {
            shop.MoveStock(line.ArticleId, direction * line.QuantityScaled, kind, document.Id);
        }
    }

    /// <summary>Records the money of a document.</summary>
    internal static void AddMoney(ShopWriter shop, DocumentRow document, PartyRow party, string kind, long signedMinor) => shop.AddMoney(
        new MoneyRow { Kind = kind, Date = document.Date, Mode = document.Mode, PartyId = party?.Id, Name = party?.Name ?? string.Empty, AmountMinor = signedMinor, DocumentId = document.Id },
        document.AccountId,
        document.PieceNumber);

    /// <summary>A return is given back in money, or written on the account.</summary>
    /// <param name="shop">The tools.</param>
    /// <param name="back">The return.</param>
    /// <param name="party">The client or supplier.</param>
    /// <param name="kind">The kind of money when it is given back.</param>
    /// <param name="sign">1 for a client, whose balance goes up; -1 for a supplier, whose debt goes down.</param>
    private static void Settle(ShopWriter shop, DocumentRow back, PartyRow party, string kind, int sign)
    {
        if (back.Refunded)
        {
            AddMoney(shop, back, party, kind, -sign * Gross(back));
        }
        else
        {
            shop.MoveBalance(party, sign * Gross(back), back.Kind);
        }
    }

    /// <summary>Gives the invoice its number and freezes what it says. The notes get the number; the caller saves them.</summary>
    private static InvoiceRow AddInvoice(ShopWriter shop, IReadOnlyList<DocumentRow> notes, PartyRow client, string date)
    {
        var number = shop.NextInvoiceNumber();
        foreach (var note in notes)
        {
            note.InvoiceNumber = number;
            note.InvoiceDate = date;
        }

        var total = notes.Sum(Gross);
        var vat = notes.Sum(n => n.VatMinor);
        var stamp = notes.Sum(n => n.StampMinor);
        return shop.Add(ShopTables.Invoices, new InvoiceRow
        {
            Number = number,
            Date = date,
            PartyId = client.Id,
            SellerName = new ShopRepository().LegalName(shop.Unit, shop.ShopId) ?? string.Empty,
            BuyerName = client.Name,
            BuyerAddress = client.Address,
            BuyerCity = client.City,
            BuyerTradeRegister = client.TradeRegister,
            BuyerTaxNumber = client.TaxNumber,
            BuyerTaxArticle = client.TaxArticle,
            BuyerStatisticsNumber = client.StatisticsNumber,
            NetMinor = total - vat - stamp,
            VatMinor = vat,
            StampMinor = stamp,
            TotalMinor = total,
        });
    }

    /// <summary>Makes out the credit note of a return: it names the invoice it corrects and says the same about both sides.</summary>
    private static void AddCreditNote(ShopWriter shop, DocumentRow back)
    {
        var source = back.SourceNumber == null ? null : SourceOf(shop, back, "Sale");
        ShopRefusal.Unless(source?.InvoiceNumber != null, ShopErrors.CreditNeedsInvoice);
        var note = shop.Where(ShopTables.Invoices, "number=@p0", source.InvoiceNumber).Single();
        note.Kind = "CreditNote";
        note.SourceNumber = note.Number;
        note.Number = shop.NextNumber(note.Kind);
        note.Date = back.Date;
        note.VatMinor = back.VatMinor;
        note.StampMinor = 0;
        note.TotalMinor = Gross(back);
        note.NetMinor = note.TotalMinor - note.VatMinor;
        shop.Add(ShopTables.Invoices, note);
        (back.InvoiceNumber, back.InvoiceDate) = (note.Number, note.Date);
        shop.Log("CreditNote", note.Number);
    }

    private static void CancelInvoiceRow(ShopWriter shop, string number)
    {
        var invoice = shop.Where(ShopTables.Invoices, "number=@p0", number).Single();
        ShopRefusal.Unless(!invoice.Cancelled, ShopErrors.AlreadyDone);
        invoice.Cancelled = true;
        shop.Save(ShopTables.Invoices, invoice);
        shop.Log(invoice.Kind == "Invoice" ? "InvoiceCancelled" : "CreditNoteCancelled", number);
    }

    private static void CancelOne(ShopWriter shop, DocumentRow document)
    {
        ShopRefusal.Unless(!document.Cancelled, ShopErrors.AlreadyDone);
        ShopRefusal.Unless(ReturnsOf(shop, document).Count == 0, ShopErrors.HasReturns);
        document.Cancelled = true;
        shop.Save(ShopTables.Documents, document);
        if (document.Kind is not ("Order" or "Quote"))
        {
            Undo(shop, document);
        }

        shop.Log("DocumentCancelled", document.Number);
    }

    /// <summary>Gives back what a cancelled document did to the costs, the stock, the money and the account.</summary>
    private static void Undo(ShopWriter shop, DocumentRow document)
    {
        if (document.Kind == "Purchase")
        {
            PurchaseCosts.Replace(shop, new DocumentRow { Id = document.Id, Number = document.Number });
        }

        var hadComeIn = document.Kind is "Purchase" or "CustomerReturn";
        MoveStock(shop, document, hadComeIn ? -1 : 1, StockMovementKind.Cancellation);
        shop.CancelMoney(shop.Where(ShopTables.Money, "document_id=@p0", document.Id));
        if (document.PartyId != null && !document.Refunded)
        {
            shop.MoveBalance(shop.Get(ShopTables.Parties, document.PartyId), (hadComeIn ? -1 : 1) * (Gross(document) - document.PaidMinor), "Cancellation");
        }
    }

    /// <summary>The money of the document follows its new mode. Money that no longer goes through the bank leaves the bank book.</summary>
    private static void ChangeMode(ShopWriter shop, DocumentRow document, int mode)
    {
        document.Mode = mode;
        var staysInBank = document.AccountId != null && PayModes.UsesBank(mode);
        document.AccountId = staysInBank ? document.AccountId : null;
        foreach (var money in shop.Where(ShopTables.Money, "document_id=@p0 AND cancelled=0", document.Id))
        {
            money.Mode = mode;
            shop.Save(ShopTables.Money, money);
            foreach (var line in shop.Where(ShopTables.BankLines, "money_id=@p0 AND cancelled=0", money.Id))
            {
                line.Mode = mode;
                line.Cancelled = !staysInBank;
                shop.Save(ShopTables.BankLines, line);
            }
        }
    }

    private static List<DocumentRow> NotesOf(ShopWriter shop, string invoiceNumber) =>
        shop.Where(ShopTables.Documents, "invoice_number=@p0", invoiceNumber).Where(d => d.Kind == "Sale").ToList();

    /// <summary>The returns made from a document and not cancelled.</summary>
    internal static List<DocumentRow> ReturnsOf(ShopWriter shop, DocumentRow source) =>
        shop.Where(ShopTables.Documents, "source_number=@p0", source.Number).Where(d => !d.Cancelled && d.Kind == (source.Kind == "Sale" ? "CustomerReturn" : "SupplierReturn") && source.Kind is "Sale" or "Purchase").ToList();

    // ---- Amounts ----

    private static bool IsWithSupplier(DocumentRow document) => document.Kind is "Purchase" or "SupplierReturn" or "Order";

    private static decimal LineAmount(DocumentRow document, LineRow line) => TradeMath.Line(line.QuantityScaled, IsWithSupplier(document) ? line.CostMinor : line.PriceMinor);

    private static decimal LinesTotal(DocumentRow document) => document.Lines.Sum(l => LineAmount(document, l));

    private static long VatOf(DocumentRow document) => (long)TradeMath.Vat(
        document.Lines.Select(l => new KeyValuePair<decimal, long>(LineAmount(document, l), l.TaxRateScaled)), document.DiscountMinor, document.IsTaxIncluded);

    /// <summary>The total with tax and stamp duty. When the prices hold the VAT it is already inside.</summary>
    internal static long Gross(DocumentRow document) =>
        (long)LinesTotal(document) - document.DiscountMinor + (document.IsTaxIncluded ? 0 : document.VatMinor) + document.StampMinor;

    private static string NullIfEmpty(string text) => text.Length == 0 ? null : text;
}
