using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The shop as the screens see it: a copy in memory of what the service has saved. Screens only read it. A change goes through
/// <see cref="ShopDesk"/>; once the service has saved it, the rows that changed come back here (ShopBook.Apply.cs) and the open lists refresh.
/// </summary>
internal static partial class ShopBook
{
    /// <summary>Raised after any change, so an open list can refresh.</summary>
    internal static event Action Changed;

    /// <summary>Every document, oldest first.</summary>
    internal static List<TradeDocument> Documents { get; } = new();

    /// <summary>Every movement of money, oldest first.</summary>
    internal static List<MoneyEntry> Money { get; } = new();

    /// <summary>The general expenses.</summary>
    internal static List<ExpenseRecord> Expenses { get; } = new();

    /// <summary>The bank book.</summary>
    internal static List<BankRecord> Bank { get; } = new();

    /// <summary>The shop's bank accounts.</summary>
    internal static List<BankAccount> Accounts { get; } = new();

    /// <summary>The stock corrections.</summary>
    internal static List<StockAdjustment> Adjustments { get; } = new();

    /// <summary>The activity log.</summary>
    internal static List<ActivityRecord> Activity { get; } = new();

    /// <summary>The old and new prices of articles, oldest first.</summary>
    internal static List<PriceChange> PriceChanges { get; } = new();

    /// <summary>The article families.</summary>
    internal static List<string> Families { get; } = new();

    /// <summary>The expense types: four usual ones and those the shop added.</summary>
    internal static List<string> ExpenseTypes { get; } = new();

    /// <summary>The name of the person signed in.</summary>
    internal static string User { get; set; } = Texts.Get("Label.Utilisateur");

    /// <summary>The documents of one kind.</summary>
    internal static IEnumerable<TradeDocument> Of(TradeKind kind) => Documents.Where(d => d.Kind == kind);

    /// <summary>Every line sold and not cancelled.</summary>
    internal static IEnumerable<TradeLine> SoldLines => Of(TradeKind.Sale).Where(d => !d.Cancelled).SelectMany(d => d.Lines);

    /// <summary>A line at the article's current prices.</summary>
    internal static TradeLine LineOf(ShopArticle article, decimal quantity) => new(article, quantity, article.NetPrice, article.Cost);

    /// <summary>
    /// The number a new document will most likely get, for example "002/26" or "BR/2", to show before saving. The service gives the real one,
    /// except for a purchase, where the person may type another.
    /// </summary>
    internal static string NextNumber(TradeKind kind)
    {
        var last = kind switch
        {
            TradeKind.Sale => "LastNote",
            TradeKind.Quote => "LastQuote",
            TradeKind.Order => "LastSupplierOrder",
            TradeKind.CustomerReturn => "LastReturn",
            _ => string.Empty,
        };
        var isYearly = kind is TradeKind.Sale or TradeKind.CustomerReturn && !ShopSettings.Is("Numbering", 0);
        var used = new HashSet<string>(Of(kind).Select(d => d.Number));
        return Free(used, last, isYearly, n => NumberOf(kind, n));
    }

    private static string Free(HashSet<string> used, string setting, bool isYearly, Func<int, string> text)
    {
        var next = Math.Max(isYearly ? used.Count(n => n.EndsWith(ThisYear, StringComparison.Ordinal)) : used.Count, (int)ShopSettings.Number(setting)) + 1;
        while (used.Contains(text(next)))
        {
            next++;
        }

        return text(next);
    }

    private static string ThisYear => "/" + DateTime.Now.ToString("yy", CultureInfo.InvariantCulture);

    /// <summary>The document of a kind with this number, or null.</summary>
    internal static TradeDocument Find(TradeKind kind, string number) => Of(kind).FirstOrDefault(d => d.Number == number?.Trim());

    private static string NumberOf(TradeKind kind, int next) => kind switch
    {
        TradeKind.Purchase => "BR/" + next,
        TradeKind.SupplierReturn => "RF/" + next,
        TradeKind.CustomerReturn => "RET_" + WithYear(next),
        TradeKind.Order => "BC/" + next,
        TradeKind.Quote => "FP/" + next,
        _ => WithYear(next),
    };

    /// <summary>"001/26" when numbers start again each year, "0000001" when they run on since the shop opened.</summary>
    private static string WithYear(int number) => ShopSettings.Is("Numbering", 0)
        ? number.ToString("0000000", CultureInfo.InvariantCulture)
        : number.ToString("000", CultureInfo.InvariantCulture) + ThisYear;

    /// <summary>The number the next invoice will most likely get. The number of a cancelled invoice stays used: it is never given again.</summary>
    internal static string NextInvoiceNumber() => Free(new HashSet<string>(Invoices.Values.Where(i => i.Kind == "Invoice").Select(i => i.Number)), "LastInvoice", !ShopSettings.Is("Numbering", 0), WithYear);

    /// <summary>The account of a client or a supplier line by line, with the balance after each line. The last balance is the balance now.</summary>
    internal static IReadOnlyList<AccountLine> Statement(ShopParty party, bool isClient)
    {
        var documents = DocumentsOf(party).Where(d => !d.Cancelled && !d.Refunded).Select(d => d.Kind switch
        {
            TradeKind.Sale when isClient => new AccountLine { Date = d.Date, What = Texts.Get("Label.Vente"), Number = d.Number, Mode = d.Mode, Charge = d.Gross, Payment = d.Paid, Source = d },
            TradeKind.CustomerReturn when isClient => new AccountLine { Date = d.Date, What = Texts.Get("Label.Retour"), Number = d.Number, Payment = d.Gross, Source = d },
            TradeKind.Purchase when !isClient => new AccountLine { Date = d.Date, What = Texts.Get("Label.Achat"), Number = d.Number, Mode = d.Mode, Charge = d.Gross, Payment = d.Paid, Source = d },
            TradeKind.SupplierReturn when !isClient => new AccountLine { Date = d.Date, What = Texts.Get("Label.Retour"), Number = d.Number, Payment = d.Gross, Source = d },
            _ => null,
        }).Where(l => l != null);
        var kind = isClient ? MoneyKind.ClientPayment : MoneyKind.SupplierPayment;
        var payments = MoneyOf(party).Where(m => m.Source == null && m.Kind == kind)
            .Select(m => new AccountLine { Date = m.Date, What = Texts.Get("Label.Versement"), Number = m.Number, Mode = m.Mode, Payment = Math.Abs(m.Amount), Source = m });
        var lines = documents.Concat(payments).OrderBy(l => l.Date).ToList();
        lines.Insert(0, new AccountLine { Date = lines.Count == 0 ? DateTime.Now : lines[0].Date, What = Texts.Get("Label.SoldeInitial"), Balance = party.OpeningBalance });
        for (var i = 1; i < lines.Count; i++)
        {
            lines[i].Party = party;
            lines[i].Balance = lines[i - 1].Balance + (isClient ? 1 : -1) * (lines[i].Payment - lines[i].Charge);
        }

        return lines;
    }

    /// <summary>Every entry and exit of goods, oldest first.</summary>
    internal static IEnumerable<StockMovement> Movements()
    {
        var fromDocuments = Documents
            .Where(d => !d.Cancelled && d.Kind is not (TradeKind.Order or TradeKind.Quote))
            .SelectMany(d => d.Lines.Where(l => l.Delivered && l.Article.IsCounted).Select(l => new StockMovement
            {
                Date = d.Date,
                User = d.User,
                Article = l.Article,
                Number = d.Number,
                Name = d.Party.Name,
                Quantity = d.Kind is TradeKind.Purchase or TradeKind.CustomerReturn ? l.Quantity : -l.Quantity,
                Cost = l.Cost,
                Price = l.Price,
            }));
        var fromCounts = Adjustments.Select(a => new StockMovement
        {
            Date = a.Date,
            User = a.User,
            Article = a.Article,
            Number = "INV",
            Name = a.Reason.Length > 0 ? a.Reason : Texts.Get("Label.Inventaire"),
            Quantity = a.Difference,
            Cost = a.Cost,
            Price = a.Article.Price,
        });
        return fromDocuments.Concat(fromCounts).OrderBy(m => m.Date);
    }
}
