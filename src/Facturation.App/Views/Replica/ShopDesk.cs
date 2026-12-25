using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica;

/// <summary>Everything a screen can ask to have saved. Each method sends one change; nothing changes on screen until the service has saved it.</summary>
internal static class ShopDesk
{
    /// <summary>The most rows one change may carry.</summary>
    internal const int RowsAtOnce = 500;

    /// <summary>
    /// Runs a change for a window: the window waits, so nobody can press twice, and a problem is said in a sentence.
    /// </summary>
    /// <param name="owner">The window.</param>
    /// <param name="change">The change.</param>
    /// <returns>The identifier of what was saved, or null when it was not.</returns>
    internal static async Task<string> RunAsync(Window owner, Func<Task<ShopResult>> change)
    {
        var focused = Keyboard.FocusedElement;
        owner.IsEnabled = false;
        ShopResult result;
        try
        {
            result = await change();
        }
        finally
        {
            owner.IsEnabled = true;
            focused?.Focus();
        }

        if (result.Problem != null)
        {
            ScreenCatalog.Notify(owner.IsLoaded ? owner : Application.Current.MainWindow, result.Problem);
        }

        return result.Id;
    }

    // ---- Articles and stock ----

    /// <summary>Saves new or changed articles.</summary>
    internal static Task<ShopResult> SaveAsync(params ShopArticle[] articles) => SendAsync("SaveArticles", new SaveArticlesPayload { Items = articles.Select(ToRow).ToList() });

    /// <summary>Removes an article without operations.</summary>
    internal static Task<ShopResult> RemoveAsync(ShopArticle article) => SendAsync("RemoveArticle", new RowPayload { Id = article.Id });

    /// <summary>Sets the counted quantity of articles.</summary>
    internal static Task<ShopResult> CountAsync(IEnumerable<ShopArticle> articles, decimal counted, string reason, string remark) => SendAsync("CountStock", new CountStockPayload
    {
        Items = articles.Select(a => new CountRow { ArticleId = a.Id, AfterScaled = ShopUnits.ToThousandths(counted), Reason = reason, Remark = remark }).ToList(),
    });

    /// <summary>Adds a family, or renames one everywhere.</summary>
    internal static Task<ShopResult> SaveFamilyAsync(string oldName, string name) => SendAsync("SaveName", new SaveNamePayload { Kind = "Family", OldName = oldName, Name = name });

    /// <summary>Removes a family without articles.</summary>
    internal static Task<ShopResult> RemoveFamilyAsync(string name) => SendAsync("RemoveName", new SaveNamePayload { Kind = "Family", Name = name });

    // ---- Clients and suppliers ----

    /// <summary>Saves new or changed clients or suppliers.</summary>
    internal static Task<ShopResult> SaveAsync(bool areSuppliers, params ShopParty[] parties) =>
        SendAsync("SaveParties", new SavePartiesPayload { Items = parties.Select(p => ToRow(p, areSuppliers)).ToList() });

    /// <summary>Saves a client and replaces the credit code.</summary>
    /// <param name="client">The client.</param>
    /// <param name="creditCode">The new code; empty for none.</param>
    internal static Task<ShopResult> SaveWithCodeAsync(ShopParty client, string creditCode) =>
        SendAsync("SaveParties", new SavePartiesPayload { Items = { ToRow(client, false) }, HasNewCreditCode = true }, creditCode);

    /// <summary>Removes a client or supplier without operations.</summary>
    internal static Task<ShopResult> RemoveAsync(ShopParty party) => SendAsync("RemoveParty", new RowPayload { Id = party.Id });

    // ---- Documents ----

    /// <summary>Records a document made on a screen. An order or a quote with an identifier replaces the saved one.</summary>
    /// <param name="document">The document.</param>
    /// <param name="wantsInvoice">True to make out the invoice at once.</param>
    /// <param name="creditCode">The credit code typed, or null.</param>
    internal static Task<ShopResult> RecordAsync(TradeDocument document, bool wantsInvoice = false, string creditCode = null) =>
        SendAsync("RecordDocument", new RecordDocumentPayload { Document = ToRow(document), WantsInvoice = wantsInvoice }, creditCode);

    /// <summary>Saves the mode, the due day, the carrier, the remark and a supplier's invoice number of a saved document.</summary>
    internal static Task<ShopResult> EditAsync(TradeDocument document, string mode, DateTime? dueDate, string carrier, string remark, string invoiceNumber = null) =>
        SendAsync("EditDocument", new EditDocumentPayload { Id = document.Id, Mode = ModeOf(mode), DueDate = Moment(dueDate), Carrier = carrier, Remark = remark, InvoiceNumber = invoiceNumber });

    /// <summary>Cancels a document and what it did.</summary>
    internal static Task<ShopResult> CancelAsync(TradeDocument document) => SendAsync("CancelDocument", new RowPayload { Id = document.Id });

    /// <summary>Makes one invoice out of delivery notes.</summary>
    internal static Task<ShopResult> MakeInvoiceAsync(IEnumerable<TradeDocument> notes) => SendAsync("MakeInvoice", new RowsPayload { Ids = notes.Select(n => n.Id).ToList() });

    /// <summary>Cancels an invoice with its delivery notes.</summary>
    internal static Task<ShopResult> CancelAsync(SalesInvoice invoice) => SendAsync("CancelInvoice", new RowPayload { Id = invoice.Id });

    /// <summary>Hands over goods sold earlier.</summary>
    internal static Task<ShopResult> DeliverAsync(TradeLine line) => SendAsync("DeliverLine", new RowPayload { Id = line.Id });

    // ---- Money ----

    /// <summary>Records a later payment. The money comes from a client or goes to a supplier: the service knows which the party is.</summary>
    internal static Task<ShopResult> PayAsync(ShopParty party, decimal amount, string mode, DateTime date, string remark, BankAccount account, string pieceNumber) => SendAsync("RecordPayment", new RecordPaymentPayload
    {
        PartyId = party.Id,
        AmountMinor = ShopUnits.ToCentimes(amount),
        Mode = ModeOf(mode),
        Date = Moment(date),
        Remark = remark,
        AccountId = account?.Id,
        PieceNumber = pieceNumber,
    });

    /// <summary>Cancels a later payment.</summary>
    internal static Task<ShopResult> CancelPaymentAsync(MoneyEntry payment) => SendAsync("CancelPayment", new RowPayload { Id = payment.Id });

    /// <summary>Puts money in the safe, or takes some out (below zero).</summary>
    internal static Task<ShopResult> MoveSafeAsync(decimal amount, string remark) => SendAsync("MoveSafe", new MoveSafePayload { AmountMinor = ShopUnits.ToCentimes(amount), Remark = remark });

    /// <summary>Saves a new or changed expense.</summary>
    internal static Task<ShopResult> SaveAsync(ExpenseRecord expense) => SendAsync("SaveExpense", new ExpenseRow
    {
        Id = expense.Id,
        Date = Moment(expense.Date),
        Type = expense.Type,
        Recipient = expense.Recipient,
        AmountMinor = ShopUnits.ToCentimes(expense.Amount),
        Mode = ModeOf(expense.Mode),
        Remark = expense.Remark,
    });

    /// <summary>Removes an expense.</summary>
    internal static Task<ShopResult> RemoveAsync(ExpenseRecord expense) => SendAsync("RemoveExpense", new RowPayload { Id = expense.Id });

    /// <summary>Writes an operation in the bank book.</summary>
    /// <param name="account">The account.</param>
    /// <param name="target">The account that receives the money, or null.</param>
    /// <param name="amount">The amount, below zero for a withdrawal or a move to another account.</param>
    /// <param name="mode">How.</param>
    /// <param name="date">When.</param>
    /// <param name="name">The client, supplier or other person.</param>
    internal static Task<ShopResult> MoveBankAsync(BankAccount account, BankAccount target, decimal amount, string mode, DateTime date, string name) => SendAsync("MoveBank", new MoveBankPayload
    {
        AccountId = account.Id,
        TargetId = target?.Id,
        AmountMinor = ShopUnits.ToCentimes(amount),
        Mode = ModeOf(mode),
        Date = Moment(date),
        Name = name,
    });

    /// <summary>Cancels a line typed in the bank book.</summary>
    internal static Task<ShopResult> RemoveAsync(BankRecord line) => SendAsync("CancelBankLine", new RowPayload { Id = line.Id });

    /// <summary>Saves a new or changed bank account.</summary>
    internal static Task<ShopResult> SaveAsync(BankAccount account) =>
        SendAsync("SaveAccount", new BankAccountRow { Id = account.Id, Bank = account.Bank, Number = account.Number, Address = account.Address });

    /// <summary>Removes a bank account without operations.</summary>
    internal static Task<ShopResult> RemoveAsync(BankAccount account) => SendAsync("RemoveAccount", new RowPayload { Id = account.Id });

    private static Task<ShopResult> SendAsync(string name, object payload, string secret = null) =>
        ShopStore.Current?.SendAsync(name, payload, secret) ?? Task.FromResult(ShopResult.Failed(Texts.Get("Shop.NotLoaded")));

    private static string Moment(DateTime? moment) => moment?.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static int ModeOf(string mode) => Math.Max(0, Array.IndexOf(MoneyLists.Modes, mode));

    private static ArticleRow ToRow(ShopArticle a) => new()
    {
        Id = a.Id,
        Label = a.Name,
        Sku = a.Reference,
        Barcode = a.Code,
        Family = a.Family,
        Class2 = a.Class2,
        Class3 = a.Class3,
        Notes = a.Notes,
        Kind = Math.Max(0, Array.IndexOf(ArticleLists.Kinds, a.Kind)),
        Unit = a.Unit,
        Location = a.Location,
        IsFavourite = a.IsFavourite,
        PriceMinor = ShopUnits.ToCentimes(a.Price),
        TaxRateScaled = ShopUnits.ToCentimes(a.VatRate),
        DiscountScaled = ShopUnits.ToCentimes(a.Discount),
        CostMinor = ShopUnits.ToCentimes(a.Cost),
        LastCostMinor = ShopUnits.ToCentimes(a.LastCost),
        AlertLevelScaled = ShopUnits.ToThousandths(a.AlertLevel),
        StockScaled = ShopUnits.ToThousandths(a.Stock),
    };

    private static PartyRow ToRow(ShopParty p, bool isSupplier) => new()
    {
        Id = p.Id,
        IsSupplier = isSupplier,
        Code = p.Code,
        Name = p.Name,
        Activity = p.Activity,
        Category = p.Category,
        Address = p.Address,
        City = p.City,
        Phone = p.Phone,
        Mobile = p.Mobile,
        Email = p.Email,
        Bank = p.Bank,
        TradeRegister = p.TradeRegister,
        TaxNumber = p.TaxNumber,
        TaxArticle = p.TaxArticle,
        StatisticsNumber = p.StatisticsNumber,
        IsFlatRate = p.IsFlatRate,
        PartnerId = p.TradePartner?.Id,
        CreditLimitMinor = ShopUnits.ToCentimes(p.CreditLimit),
        OpeningBalanceMinor = ShopUnits.ToCentimes(p.OpeningBalance),
    };

    private static DocumentRow ToRow(TradeDocument d) => new()
    {
        Id = d.Id,
        Kind = d.Kind.ToString(),
        Number = d.Number,
        PartyId = d.Party.Id,
        Date = Moment(d.Date),
        InvoiceNumber = d.InvoiceNumber,
        DiscountMinor = ShopUnits.ToCentimes(d.Discount),
        VatMinor = ShopUnits.ToCentimes(d.Vat),
        IsTaxIncluded = d.IsTaxIncluded,
        StampMinor = ShopUnits.ToCentimes(d.Stamp),
        PaidMinor = ShopUnits.ToCentimes(d.Paid),
        Mode = ModeOf(d.Mode),
        PartyBank = d.PartyBank,
        PieceNumber = d.PieceNumber,
        AccountId = d.Account?.Id,
        DueDate = Moment(d.DueDate),
        Refunded = d.Refunded,
        SourceNumber = d.SourceNumber,
        Carrier = d.Carrier,
        Remark = d.Remark,
        Lines = d.Lines.Select(l => new LineRow
        {
            ArticleId = l.Article.Id,
            QuantityScaled = ShopUnits.ToThousandths(l.Quantity),
            PriceMinor = ShopUnits.ToCentimes(l.Price),
            CostMinor = ShopUnits.ToCentimes(l.Cost),
            Delivered = l.Delivered,
        }).ToList(),
    };
}
