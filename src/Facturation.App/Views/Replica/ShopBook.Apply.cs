using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica;

/// <summary>Puts the rows sent by the service in the lists the screens read. A row that is already known changes its object, so open windows keep pointing at the right one.</summary>
internal static partial class ShopBook
{
    private static readonly Dictionary<string, ShopArticle> ArticlesById = new();
    private static readonly Dictionary<string, ShopParty> PartiesById = new();
    private static readonly Dictionary<string, TradeDocument> DocumentsById = new();
    private static readonly Dictionary<string, MoneyEntry> MoneyById = new();
    private static readonly Dictionary<string, ExpenseRecord> ExpensesById = new();
    private static readonly Dictionary<string, BankRecord> BankById = new();
    private static readonly Dictionary<string, BankAccount> AccountsById = new();
    private static readonly Dictionary<string, NameRow> NamesById = new();
    private static readonly Dictionary<string, InvoiceRow> Invoices = new();
    private static ILookup<ShopParty, TradeDocument> _documentsByParty;
    private static ILookup<ShopParty, MoneyEntry> _moneyByParty;
    private static ILookup<string, TradeDocument> _returnsBySource;

    /// <summary>The documents of a client or a supplier, oldest first.</summary>
    internal static IEnumerable<TradeDocument> DocumentsOf(ShopParty party) => (_documentsByParty ??= Documents.ToLookup(d => d.Party))[party];

    /// <summary>The money of a client or a supplier, oldest first.</summary>
    internal static IEnumerable<MoneyEntry> MoneyOf(ShopParty party) => (_moneyByParty ??= Money.ToLookup(m => m.Party))[party];

    /// <summary>The returns made from an old document and not cancelled.</summary>
    internal static IEnumerable<TradeDocument> ReturnsOf(TradeDocument source) =>
        (_returnsBySource ??= Documents.Where(d => d.SourceNumber != null).ToLookup(d => d.SourceNumber))[source.Number]
        .Where(r => !r.Cancelled && r.Kind == (source.Kind == TradeKind.Sale ? TradeKind.CustomerReturn : TradeKind.SupplierReturn));

    /// <summary>A saved document, or null.</summary>
    internal static TradeDocument DocumentWith(string id) => Known(DocumentsById, id);

    /// <summary>A saved movement of money, or null.</summary>
    internal static MoneyEntry MoneyWith(string id) => Known(MoneyById, id);

    /// <summary>The saved invoice with this number: its identifier, or null.</summary>
    internal static string InvoiceIdOf(string number) => Known(Invoices, number)?.Id;

    /// <summary>The number of the invoice a credit note corrects, or null.</summary>
    internal static string InvoiceCorrectedBy(string creditNumber) => Known(Invoices, creditNumber)?.SourceNumber;

    /// <summary>The client as the invoice was made out, whatever the client's sheet says today; null when the invoice is not saved.</summary>
    internal static ShopParty BuyerOf(string invoiceNumber) => Known(Invoices, invoiceNumber) is not { } invoice ? null : new ShopParty(invoice.BuyerName, 0m)
    {
        Id = invoice.PartyId,
        Address = invoice.BuyerAddress,
        City = invoice.BuyerCity,
        TradeRegister = invoice.BuyerTradeRegister,
        TaxNumber = invoice.BuyerTaxNumber,
        TaxArticle = invoice.BuyerTaxArticle,
        StatisticsNumber = invoice.BuyerStatisticsNumber,
    };

    /// <summary>Forgets everything, before another person signs in.</summary>
    internal static void Clear()
    {
        foreach (var part in new System.Collections.IDictionary[] { ArticlesById, PartiesById, DocumentsById, MoneyById, ExpensesById, BankById, AccountsById, NamesById, Invoices, SharesById, PhotosById, FloatsById, ClosingsById })
        {
            part.Clear();
        }

        foreach (var list in new System.Collections.IList[] { Documents, Money, Expenses, Bank, Accounts, Adjustments, Activity, PriceChanges, Floats, Closings, ShopArticle.All, ShopParty.Clients, ShopParty.Suppliers })
        {
            list.Clear();
        }

        ShopParty.Clients.Add(ShopParty.Anonymous);
        ShopParty.Suppliers.Add(ShopParty.OpeningStock);
        ShowNames();
        ForgetLookups();
    }

    /// <summary>Takes over new and changed rows. Articles, people and accounts come first because the documents point at them.</summary>
    internal static void Apply(ShopChanges changes)
    {
        changes.Names.ForEach(n => NamesById[n.Id] = n);
        ShowNames();
        changes.Accounts.ForEach(Take);
        changes.Parties.ForEach(Take);
        foreach (var row in changes.Parties)
        {
            PartiesById[row.Id].TradePartner = Known(PartiesById, row.PartnerId);
        }

        changes.Articles.ForEach(Take);
        changes.Invoices.ForEach(i => Invoices[i.Number] = i);
        changes.Documents.ForEach(Take);
        changes.Expenses.ForEach(Take);
        TakeMoney(changes.Money);
        TakeBank(changes.BankLines);
        changes.Shares.ForEach(s => SharesById[s.Id] = s);
        changes.Floats.ForEach(Take);
        changes.Closings.ForEach(Take);
        Adjustments.AddRange(changes.Counts.Select(ToAdjustment));
        changes.Photos.ForEach(p => PhotosById[p.Id] = p);
        Activity.AddRange(changes.Activity.Select(a => new ActivityRecord { User = a.UserName, Date = ReadMoment(a.Date), Theme = Texts.Get("Act." + a.Theme), What = a.What }));
        PriceChanges.AddRange(changes.Prices.Select(ToPriceChange));
        ForgetLookups();
        Changed?.Invoke();
    }

    private static void ForgetLookups()
    {
        _documentsByParty = null;
        _moneyByParty = null;
        _returnsBySource = null;
        _photosByOwner = null;
        _sharesByDocument = null;
        _sharesByPayment = null;
    }

    private static T Known<T>(Dictionary<string, T> rows, string id)
        where T : class => id != null && rows.TryGetValue(id, out var row) ? row : null;

    /// <summary>The object for a row: the one already shown, or a new one that is remembered.</summary>
    private static T KnownOrNew<T>(Dictionary<string, T> rows, string id, Func<T> create)
        where T : class
    {
        if (!rows.TryGetValue(id, out var row))
        {
            rows[id] = row = create();
        }

        return row;
    }

    /// <summary>Keeps a list in step with "is it still in use".</summary>
    private static void Show<T>(ICollection<T> list, T item, bool isNew, bool active)
    {
        if (isNew && active)
        {
            list.Add(item);
        }
        else if (!isNew && !active)
        {
            list.Remove(item);
        }
    }

    private static DateTime ReadMoment(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture);

    private static DateTime? ReadDay(string text) => text == null ? null : ReadMoment(text);

    private static string ModeText(int mode) => MoneyLists.Modes[mode];

    private static ShopParty PartyOf(string id, bool isSupplier) => Known(PartiesById, id) ?? (isSupplier ? ShopParty.OpeningStock : ShopParty.Anonymous);

    private static void ShowNames()
    {
        List<string> Active(string kind) => NamesById.Values.Where(n => n.Kind == kind && n.Active).Select(n => n.Name).ToList();
        Families.Clear();
        Families.AddRange(Active("Family").OrderBy(n => n, StringComparer.CurrentCulture));
        ExpenseTypes.Clear();
        ExpenseTypes.AddRange(new[] { "Label.Divers", "Label.Electricite", "Label.Loyer", "Label.Salaire", "Label.Transport" }.Select(Texts.Get).Union(Active("ExpenseType")));
    }

    private static void Take(BankAccountRow row)
    {
        var isNew = !AccountsById.ContainsKey(row.Id);
        var account = KnownOrNew(AccountsById, row.Id, () => new BankAccount { Id = row.Id });
        (account.Bank, account.Number, account.Address) = (row.Bank, row.Number, row.Address);
        Show(Accounts, account, isNew, row.Active);
    }

    private static void Take(PartyRow row)
    {
        var isNew = !PartiesById.ContainsKey(row.Id);
        var party = KnownOrNew(PartiesById, row.Id, () => new ShopParty(row.Name, 0m) { Id = row.Id });
        party.Code = row.Code;
        party.Name = row.Name;
        party.Activity = row.Activity;
        party.Category = row.Category;
        party.Address = row.Address;
        party.City = row.City;
        party.Phone = row.Phone;
        party.Mobile = row.Mobile;
        party.Email = row.Email;
        party.Fax = row.Fax;
        party.Bank = row.Bank;
        party.Swift = row.Swift;
        party.RegisteredOn = ReadDay(row.RegisteredOn);
        party.TradeRegister = row.TradeRegister;
        party.TaxNumber = row.TaxNumber;
        party.TaxArticle = row.TaxArticle;
        party.StatisticsNumber = row.StatisticsNumber;
        party.IsFlatRate = row.IsFlatRate;
        party.CreditLimit = ShopUnits.FromCentimes(row.CreditLimitMinor);
        party.HasCreditCode = row.HasCreditCode;
        party.OpeningBalance = ShopUnits.FromCentimes(row.OpeningBalanceMinor);
        party.Balance = ShopUnits.FromCentimes(row.BalanceMinor);
        party.DueDate = ReadDay(row.DueDate);
        if (isNew && row.Active && row.IsSupplier)
        {
            ShopParty.Suppliers.Insert(ShopParty.Suppliers.Count - 1, party); // the opening stock stays last
        }
        else
        {
            Show(row.IsSupplier ? ShopParty.Suppliers : ShopParty.Clients, party, isNew, row.Active);
        }
    }

    private static void Take(ArticleRow row)
    {
        var isNew = !ArticlesById.ContainsKey(row.Id);
        var article = KnownOrNew(ArticlesById, row.Id, () => new ShopArticle(string.Empty, string.Empty, row.Label, row.Family, 0m, 0m, 0m) { Id = row.Id });
        article.Code = row.Barcode ?? string.Empty;
        article.Reference = row.Sku ?? string.Empty;
        article.Name = row.Label;
        article.Family = row.Family;
        article.Class2 = row.Class2;
        article.Class3 = row.Class3;
        article.Notes = row.Notes;
        article.Kind = ArticleLists.Kinds[row.Kind];
        article.Unit = row.Unit;
        article.Location = row.Location;
        article.IsFavourite = row.IsFavourite;
        article.VatRate = ShopUnits.FromCentimes(row.TaxRateScaled);
        article.Stock = ShopUnits.FromThousandths(row.StockScaled);
        article.OpeningStock = ShopUnits.FromThousandths(row.OpeningStockScaled);
        article.AlertLevel = ShopUnits.FromThousandths(row.AlertLevelScaled);
        article.Price = ShopUnits.FromCentimes(row.PriceMinor);
        article.Cost = ShopUnits.FromCentimes(row.CostMinor);
        article.LastCost = ShopUnits.FromCentimes(row.LastCostMinor);
        article.Discount = ShopUnits.FromCentimes(row.DiscountScaled);
        Show(ShopArticle.All, article, isNew, row.Active);
    }

    private static void Take(DocumentRow row)
    {
        var kind = (TradeKind)Enum.Parse(typeof(TradeKind), row.Kind);
        var isNew = !DocumentsById.ContainsKey(row.Id);
        var document = KnownOrNew(DocumentsById, row.Id, () => new TradeDocument(kind, row.Number, null, Enumerable.Empty<TradeLine>()) { Id = row.Id });
        document.Number = row.Number;
        document.Party = PartyOf(row.PartyId, document.IsWithSupplier);
        document.Date = ReadMoment(row.Date);
        document.User = row.UserName;
        document.InvoiceNumber = row.InvoiceNumber;
        document.InvoiceDate = ReadDay(row.InvoiceDate);
        document.Discount = ShopUnits.FromCentimes(row.DiscountMinor);
        document.Vat = ShopUnits.FromCentimes(row.VatMinor);
        document.IsTaxIncluded = row.IsTaxIncluded;
        document.Stamp = ShopUnits.FromCentimes(row.StampMinor);
        document.Paid = ShopUnits.FromCentimes(row.PaidMinor);
        document.Mode = ModeText(row.Mode);
        document.PartyBank = row.PartyBank;
        document.PieceNumber = row.PieceNumber;
        document.Account = Known(AccountsById, row.AccountId);
        document.BalanceBefore = ShopUnits.FromCentimes(row.BalanceBeforeMinor);
        document.DueDate = ReadDay(row.DueDate);
        document.Refunded = row.Refunded;
        document.SourceNumber = row.SourceNumber;
        document.Carrier = row.Carrier;
        document.Remark = row.Remark;
        document.Cancelled = row.Cancelled;
        document.SetLines(row.Lines.Select(l => new TradeLine(
            ArticlesById[l.ArticleId], ShopUnits.FromThousandths(l.QuantityScaled), ShopUnits.FromCentimes(l.PriceMinor), ShopUnits.FromCentimes(l.CostMinor), l.Delivered)
        {
            Id = l.Id,
            Name = l.Label,
            VatRate = ShopUnits.FromCentimes(l.TaxRateScaled),
        }));
        Show(Documents, document, isNew, true);
    }

    private static void Take(ExpenseRow row)
    {
        var isNew = !ExpensesById.ContainsKey(row.Id);
        var expense = KnownOrNew(ExpensesById, row.Id, () => new ExpenseRecord { Id = row.Id });
        expense.Number = row.Number;
        expense.Date = ReadMoment(row.Date);
        expense.User = row.UserName;
        expense.Type = row.Type;
        expense.Recipient = row.Recipient;
        expense.Amount = ShopUnits.FromCentimes(row.AmountMinor);
        expense.Mode = ModeText(row.Mode);
        expense.Remark = row.Remark;
        Show(Expenses, expense, isNew, row.Active);
    }

    /// <summary>Cancelled money is not shown: the till, the accounts and the sums count only what really moved.</summary>
    private static void TakeMoney(List<MoneyRow> rows)
    {
        var gone = new HashSet<MoneyEntry>();
        foreach (var row in rows)
        {
            var isNew = !MoneyById.ContainsKey(row.Id);
            var money = KnownOrNew(MoneyById, row.Id, () => new MoneyEntry { Id = row.Id });
            money.Kind = (MoneyKind)Enum.Parse(typeof(MoneyKind), row.Kind);
            money.Date = ReadMoment(row.Date);
            money.User = row.UserName;
            money.Mode = ModeText(row.Mode);
            money.Source = (object)Known(DocumentsById, row.DocumentId) ?? Known(ExpensesById, row.ExpenseId);
            money.Party = money.Source is TradeDocument document ? document.Party : Known(PartiesById, row.PartyId);
            money.Name = row.PartyId == null ? row.Name.Length > 0 ? row.Name : money.Party?.Name ?? string.Empty : row.Name;
            money.Amount = ShopUnits.FromCentimes(row.AmountMinor);
            money.Number = row.Number;
            money.Remark = row.Remark;
            money.PartyBank = row.PartyBank;
            money.PieceNumber = row.PieceNumber;
            money.Cancelled = row.Cancelled;
            money.BalanceBefore = ShopUnits.FromCentimes(row.BalanceBeforeMinor);
            if (isNew && !row.Cancelled)
            {
                Money.Add(money);
            }
            else if (row.Cancelled)
            {
                gone.Add(money);
            }
        }

        Money.RemoveAll(gone.Contains);
    }

    private static void TakeBank(List<BankLineRow> rows)
    {
        var gone = new HashSet<BankRecord>();
        foreach (var row in rows)
        {
            var isNew = !BankById.ContainsKey(row.Id);
            var line = KnownOrNew(BankById, row.Id, () => new BankRecord { Id = row.Id });
            line.Number = row.Number;
            line.Date = ReadMoment(row.Date);
            line.Account = AccountsById[row.AccountId];
            line.Mode = ModeText(row.Mode);
            line.PieceNumber = row.PieceNumber;
            line.Name = row.Name;
            line.Amount = ShopUnits.FromCentimes(row.AmountMinor);
            line.Source = Known(MoneyById, row.MoneyId);
            if (isNew && !row.Cancelled)
            {
                Bank.Add(line);
            }
            else if (row.Cancelled)
            {
                gone.Add(line);
            }
        }

        Bank.RemoveAll(gone.Contains);
    }

    private static PriceChange ToPriceChange(PriceChangeRow row) => new()
    {
        Article = ArticlesById[row.ArticleId],
        Date = ReadMoment(row.Date),
        User = row.UserName,
        Source = row.Source,
        Price = (ShopUnits.FromCentimes(row.PriceBeforeMinor), ShopUnits.FromCentimes(row.PriceAfterMinor)),
        Discount = (ShopUnits.FromCentimes(row.DiscountBeforeScaled), ShopUnits.FromCentimes(row.DiscountAfterScaled)),
        VatRate = (ShopUnits.FromCentimes(row.TaxRateBeforeScaled), ShopUnits.FromCentimes(row.TaxRateAfterScaled)),
        Cost = (ShopUnits.FromCentimes(row.CostBeforeMinor), ShopUnits.FromCentimes(row.CostAfterMinor)),
    };

    private static StockAdjustment ToAdjustment(CountRow row) => new()
    {
        Id = row.Id,
        Article = ArticlesById[row.ArticleId],
        Date = ReadMoment(row.Date),
        User = row.UserName,
        Before = ShopUnits.FromThousandths(row.BeforeScaled),
        After = ShopUnits.FromThousandths(row.AfterScaled),
        Cost = ShopUnits.FromCentimes(row.CostMinor),
        Reason = row.Reason,
        Remark = row.Remark,
    };
}
