using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.Contracts.Settings;
using Facturation.Contracts.Shop;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>
/// The tools of one shop command, all inside its transaction: find a row or refuse, save it with the command's change number, move stock,
/// balances, money and the bank book, give out numbers, and read the settings.
/// </summary>
internal sealed class ShopWriter
{
    private const string MomentFormat = "yyyy-MM-ddTHH:mm:ss.fff";
    private readonly StockRepository _stock = new();
    private readonly NumberSeriesRepository _numbers = new();
    private readonly SettingsRepository _settings = new();
    private readonly CommandRequest _request;
    private Dictionary<string, string> _saved;
    private long? _changeNo;
    private Guid? _location;
    private string _userName;

    /// <summary>Creates the tools for one command.</summary>
    public ShopWriter(UnitOfWork unit, CommandRequest request, IClock clock)
    {
        Unit = unit;
        _request = request;
        UtcNow = clock.UtcNow;
    }

    /// <summary>The transaction.</summary>
    internal UnitOfWork Unit { get; }

    /// <summary>The shop.</summary>
    internal Guid ShopId => _request.ShopId;

    /// <summary>The secret sent beside the payload, or null.</summary>
    internal string Secret => _request.Secret;

    /// <summary>The counters, accounts and sums.</summary>
    internal ShopLedgerRepository Ledger { get; } = new();

    /// <summary>The prices this command changes.</summary>
    internal PriceHistory Prices { get; } = new();

    /// <summary>The time now.</summary>
    internal DateTimeOffset UtcNow { get; }

    /// <summary>The time now as rows store it.</summary>
    internal string Now => Moment(UtcNow.ToLocalTime().DateTime);

    /// <summary>The time some days ago as rows store it.</summary>
    internal string DaysAgo(int days) => Moment(UtcNow.ToLocalTime().DateTime.AddDays(-days));

    /// <summary>The name of the person who sent the command.</summary>
    internal string UserName => _userName ??= new UserRepository().FindById(Unit, _request.Actor.Id)?.Username ?? string.Empty;

    /// <summary>True when the person has this right.</summary>
    internal bool May(string right) => _request.Actor.May(right);

    /// <summary>Refuses unless the person has this right.</summary>
    internal void Need(string right) => ShopRefusal.Unless(May(right), CommandErrors.PermissionDenied);

    /// <summary>A setting's value: the saved one, or the first one.</summary>
    internal string Setting(string name)
    {
        _saved ??= _settings.All(Unit, ShopId);
        return _saved.TryGetValue(name, out var value) ? value : SettingsCatalog.Find(name).Default;
    }

    /// <summary>True when a yes/no setting is on.</summary>
    internal bool IsOn(string name) => Setting(name) == "1";

    // ---- Rows ----

    /// <summary>The row, or a refusal.</summary>
    internal T Get<T>(ShopTable<T> table, string id)
        where T : ShopRow, new() => table.Find(Unit, ShopId, id) ?? throw new ShopRefusal(ShopErrors.NotFound);

    /// <summary>The rows that match a condition.</summary>
    internal List<T> Where<T>(ShopTable<T> table, string condition, params object[] values)
        where T : ShopRow, new() => table.Where(Unit, ShopId, condition, values);

    /// <summary>Adds a row, with a new identifier.</summary>
    internal T Add<T>(ShopTable<T> table, T row, bool keepsCommand = false)
        where T : ShopRow, new()
    {
        row.Id = Guid.NewGuid().ToString();
        row.ChangeNo = ChangeNo;
        table.Insert(Unit, ShopId, row, keepsCommand ? _request.CommandId : null);
        return row;
    }

    /// <summary>Saves a changed row. The old prices of an article are noted first.</summary>
    internal void Save<T>(ShopTable<T> table, T row)
        where T : ShopRow, new()
    {
        if (row is ArticleRow)
        {
            Prices.Note(this, row.Id);
        }

        Write(table, row);
    }

    private void Write<T>(ShopTable<T> table, T row)
        where T : ShopRow, new()
    {
        row.ChangeNo = ChangeNo;
        table.Update(Unit, ShopId, row);
    }

    /// <summary>A document with its lines, or a refusal.</summary>
    internal DocumentRow Document(string id) => WithLines(Get(ShopTables.Documents, id));

    /// <summary>Reads the lines of a document.</summary>
    internal DocumentRow WithLines(DocumentRow document)
    {
        document.Lines = Where(ShopTables.Lines, "document_id=@p0", document.Id).OrderBy(l => l.LineNo).ToList();
        return document;
    }

    /// <summary>The client or supplier, who must still be active, or a refusal.</summary>
    internal PartyRow Party(string id)
    {
        var party = Get(ShopTables.Parties, id);
        ShopRefusal.Unless(party.Active, ShopErrors.NotFound);
        return party;
    }

    /// <summary>Writes a line in the activity log.</summary>
    internal void Log(string theme, string what) => Add(ShopTables.Activity, new ActivityRow { Date = Now, UserName = UserName, Theme = theme, What = what ?? string.Empty });

    // ---- Stock, accounts, money ----

    /// <summary>Moves the stock of an article and marks the article as changed. A service has no stock.</summary>
    internal void MoveStock(string articleId, long signedScaled, StockMovementKind kind, string documentId, string reason = null)
    {
        var article = Get(ShopTables.Articles, articleId);
        if (article.Kind == 1 || signedScaled == 0)
        {
            return;
        }

        _location ??= _stock.EnsureDefaultLocation(Unit, ShopId);
        ShopRefusal.Unless(Math.Abs((decimal)article.StockScaled + signedScaled) <= 1000m * TradeMath.LargestQuantity, ShopErrors.InvalidField);
        _stock.Post(Unit, ShopId, Guid.Parse(articleId), _location.Value, _request.Actor.Id, kind, signedScaled, reason, _request.CommandId, UtcNow, null, documentId);
        Write(ShopTables.Articles, article);
    }

    /// <summary>Moves the balance of a client or supplier; the account line and the running total are written together.</summary>
    internal void MoveBalance(PartyRow party, long signedMinor, string reason)
    {
        if (signedMinor != 0)
        {
            ShopRefusal.Unless(Math.Abs((decimal)party.BalanceMinor + signedMinor) <= 1000m * TradeMath.LargestAmount, ShopErrors.InvalidField);
            Ledger.AddPartyEntry(Unit, ShopId, party.Id, signedMinor, reason, _request.Actor.Id, _request.CommandId, UtcNow);
            party.BalanceMinor += signedMinor;
        }

        Save(ShopTables.Parties, party);
    }

    /// <summary>Records money that moved, and the line in the bank book when it went through one of the shop's accounts.</summary>
    internal void AddMoney(MoneyRow money, string accountId, string pieceNumber)
    {
        if (money.AmountMinor == 0)
        {
            return;
        }

        money.UserName = UserName;
        money.PieceNumber = pieceNumber;
        Add(ShopTables.Money, money, keepsCommand: true);
        if (accountId != null)
        {
            AddBankLine(new BankLineRow { Date = money.Date, AccountId = accountId, Mode = money.Mode, Name = money.Name, AmountMinor = money.AmountMinor, PieceNumber = pieceNumber, MoneyId = money.Id });
        }
    }

    /// <summary>Adds a line to the bank book.</summary>
    internal void AddBankLine(BankLineRow line)
    {
        line.Number = Ledger.Number(Unit, ShopId, "SELECT MAX(number) FROM bank_line WHERE shop_id=@shop") + 1;
        Add(ShopTables.BankLines, line);
    }

    /// <summary>Cancels movements of money and what they wrote in the bank book. The rows stay, marked.</summary>
    internal void CancelMoney(IEnumerable<MoneyRow> entries)
    {
        foreach (var entry in entries.Where(e => !e.Cancelled))
        {
            entry.Cancelled = true;
            Save(ShopTables.Money, entry);
            foreach (var line in Where(ShopTables.BankLines, "money_id=@p0 AND cancelled=0", entry.Id))
            {
                line.Cancelled = true;
                Save(ShopTables.BankLines, line);
            }
        }
    }

    /// <summary>Checks a bank account chosen for a payment. Cash and "a terme" have none.</summary>
    internal string AccountFor(int mode, string accountId)
    {
        if (accountId == null || !PayModes.UsesBank(mode))
        {
            return null;
        }

        ShopRefusal.Unless(Get(ShopTables.Accounts, accountId).Active, ShopErrors.NotFound);
        return accountId;
    }

    // ---- Numbers ----

    /// <summary>The next number of a kind of document, for example "002/26" or "BC/4". A number is never given twice.</summary>
    internal string NextNumber(string kind) => kind switch
    {
        "Sale" => Yearly(kind, "LastNote", string.Empty, IsDocument),
        "CustomerReturn" => Yearly(kind, "LastReturn", "RET_", IsDocument),
        "CreditNote" => Yearly(kind, "LastCredit", "AV_", (_, number) => Where(ShopTables.Invoices, "number=@p0", number).Count > 0),
        "SupplierReturn" => Running(kind, null, "RF/", IsDocument),
        "Order" => Running(kind, "LastSupplierOrder", "BC/", IsDocument),
        "Quote" => Running(kind, "LastQuote", "FP/", IsDocument),
        "Payment" => Running(kind, null, "VR/", (_, _) => false),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The next invoice number. The number of a cancelled invoice stays used.</summary>
    internal string NextInvoiceNumber() => Yearly("Invoice", "LastInvoice", string.Empty, (_, number) => Where(ShopTables.Invoices, "number=@p0", number).Count > 0);

    /// <summary>A moment as rows store it.</summary>
    internal static string Moment(DateTime moment) => moment.ToString(MomentFormat, CultureInfo.InvariantCulture);

    /// <summary>Reads a moment sent by a screen, between the years 2000 and 2100, or refuses.</summary>
    internal static string ReadMoment(string text)
    {
        ShopRefusal.Unless(DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) && moment.Year is >= 2000 and <= 2100, ShopErrors.InvalidField);
        return Moment(moment);
    }

    /// <summary>Reads a day that may be missing.</summary>
    internal static string ReadDay(string text) => string.IsNullOrEmpty(text) ? null : ReadMoment(text);

    /// <summary>Trims a text and refuses one that is too long.</summary>
    internal static string Clean(string text, int longest = 200)
    {
        var clean = (text ?? string.Empty).Trim();
        ShopRefusal.Unless(clean.Length <= longest, ShopErrors.InvalidField);
        return clean;
    }

    /// <summary>Refuses an amount below zero or above the largest one.</summary>
    internal static long Amount(long minor)
    {
        ShopRefusal.Unless(minor is >= 0 and <= TradeMath.LargestAmount, ShopErrors.InvalidField);
        return minor;
    }

    private long ChangeNo => _changeNo ??= Ledger.NextChange(Unit, ShopId);

    private bool IsDocument(string kind, string number) => Where(ShopTables.Documents, "kind=@p0 AND number=@p1", kind, number).Count > 0;

    /// <summary>"001/26" when numbers start again each year, "0000001" when they run on since the shop opened.</summary>
    private string Yearly(string kind, string floor, string prefix, Func<string, string, bool> isUsed)
    {
        var year = UtcNow.ToLocalTime().Year;
        if (!IsOn("Numbering"))
        {
            return prefix + Next(kind, string.Empty, floor, true, n => prefix + n.ToString("0000000", CultureInfo.InvariantCulture), isUsed).ToString("0000000", CultureInfo.InvariantCulture);
        }

        var key = year.ToString("0000", CultureInfo.InvariantCulture);
        var latest = _numbers.LatestKey(Unit, ShopId, "trade." + kind);
        ShopRefusal.Unless(string.CompareOrdinal(latest ?? string.Empty, key) <= 0, ShopErrors.ClockRollback);

        // "Last number used" was typed for the year it was typed in: next year starts at 001 again.
        var floorCounts = _settings.SavedAt(Unit, ShopId, floor)?.ToLocalTime().Year == year;
        string Text(long n) => prefix + n.ToString("000", CultureInfo.InvariantCulture) + "/" + (year % 100).ToString("00", CultureInfo.InvariantCulture);
        return Text(Next(kind, key, floor, floorCounts, Text, isUsed));
    }

    private string Running(string kind, string floor, string prefix, Func<string, string, bool> isUsed)
    {
        string Text(long n) => prefix + n.ToString(CultureInfo.InvariantCulture);
        return Text(Next(kind, string.Empty, floor, floor != null, Text, isUsed));
    }

    private long Next(string kind, string key, string floor, bool floorCounts, Func<long, string> text, Func<string, string, bool> isUsed)
    {
        if (floorCounts)
        {
            _numbers.RaiseTo(Unit, ShopId, "trade." + kind, key, (long)TradeMath.Number(Setting(floor)) + 1);
        }

        long number;
        do
        {
            number = _numbers.Allocate(Unit, ShopId, "trade." + kind, key);
        }
        while (isUsed(kind, text(number)));
        return number;
    }
}
