using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Service.Shop;
using Xunit;

namespace Facturation.Tests.Support;

/// <summary>A real encrypted shop with short ways to add articles, clients and documents, and to read everything back as a screen would.</summary>
public sealed class ShopHarness : IDisposable
{
    private readonly SecurityHarness _security = new();
    private readonly Dictionary<Role, ActorContext> _actors = new();

    /// <summary>Opens a shop where photos of returns are optional; the tests about photos turn them on.</summary>
    public ShopHarness()
    {
        _security.Clock.UtcNow = new DateTimeOffset(2026, 12, 25, 11, 0, 0, TimeSpan.Zero); // the day of the documents below
        _actors[Role.Owner] = _security.Owner;
        Set(PhotoRules.Setting, "0");
    }

    /// <summary>The database, clock and pipeline below.</summary>
    public SecurityHarness Security => _security;

    /// <summary>Sends a command and expects it to be done; gives the result back.</summary>
    public string Do(string name, object payload, string secret = null, Role role = Role.Owner)
    {
        var outcome = Try(name, payload, secret, role);
        Assert.True(outcome.Succeeded, name + ": " + outcome.ErrorCode);
        return outcome.ResultRef;
    }

    /// <summary>Sends a command and expects a refusal that leaves nothing behind; gives the reason back.</summary>
    public string Refuse(string name, object payload, string secret = null, Role role = Role.Owner)
    {
        Actor(role);
        var before = Everything();
        var outcome = Try(name, payload, secret, role);
        Assert.False(outcome.Succeeded, name + " should be refused");
        Assert.Equal(before, Everything());
        return outcome.ErrorCode;
    }

    public CommandOutcome Try(string name, object payload, string secret = null, Role role = Role.Owner, Guid? id = null) =>
        _security.Run(Actor(role), name, WireJson.Write(payload), secret, id);

    /// <summary>Every row, as a screen that has nothing yet would read it. The owner reads unless somebody else is named.</summary>
    public ShopChanges Read(Dictionary<string, ShopCursor> cursors = null, ActorContext actor = null)
    {
        using var unit = new UnitOfWork(_security.Database, forReadingOnly: true);
        var all = new ShopChanges();
        var query = new ShopChangesQuery { Cursors = cursors ?? new Dictionary<string, ShopCursor>() };
        ShopChanges part;
        do
        {
            part = ShopReader.Read(unit, _security.ShopId, query, actor ?? _security.Owner);
            all.Articles.AddRange(part.Articles);
            all.Parties.AddRange(part.Parties);
            all.Accounts.AddRange(part.Accounts);
            all.Documents.AddRange(part.Documents);
            all.Invoices.AddRange(part.Invoices);
            all.Expenses.AddRange(part.Expenses);
            all.Money.AddRange(part.Money);
            all.Shares.AddRange(part.Shares);
            all.Floats.AddRange(part.Floats);
            all.Closings.AddRange(part.Closings);
            all.BankLines.AddRange(part.BankLines);
            all.Counts.AddRange(part.Counts);
            all.Photos.AddRange(part.Photos);
            all.Names.AddRange(part.Names);
            all.Activity.AddRange(part.Activity);
            all.Prices.AddRange(part.Prices);
            query.Cursors = part.Cursors;
        }
        while (part.HasMore);
        all.Cursors = query.Cursors;
        return all;
    }

    public ArticleRow Article(string id) => Read().Articles.Single(a => a.Id == id);

    public PartyRow Party(string id) => Read().Parties.Single(p => p.Id == id);

    public DocumentRow Document(string id) => Read().Documents.Single(d => d.Id == id);

    public string AddArticle(string code = "6001", long price = 800_000, long cost = 500_000, long stock = 10_000, long rate = 1900, int kind = 0) => Do("SaveArticles", new SaveArticlesPayload
    {
        Items = { new ArticleRow { Label = "Article " + code, Barcode = code, Sku = "REF-" + code, Family = "F1", PriceMinor = price, CostMinor = cost, StockScaled = stock, TaxRateScaled = rate, Kind = kind } },
    });

    public string AddParty(string name = "Client 1", bool isSupplier = false, long opening = 0, long limit = 0, bool hasTaxNumbers = true) => Do("SaveParties", new SavePartiesPayload
    {
        Items =
        {
            new PartyRow
            {
                Name = name, Code = name, IsSupplier = isSupplier, OpeningBalanceMinor = opening, CreditLimitMinor = limit,
                TradeRegister = "RC", TaxNumber = "NIF", TaxArticle = "AI", StatisticsNumber = hasTaxNumbers ? "NIS" : string.Empty,
            },
        },
    });

    public void Set(string name, string value) => Do("SaveSettings", new { values = new[] { new { name, value } } });

    /// <summary>A document with one line, not sent yet.</summary>
    public static RecordDocumentPayload Doc(string kind, string party, string article, long quantity, long price = 800_000, long cost = 500_000, long paid = 0, string number = null, string source = null) => new()
    {
        Document = new DocumentRow
        {
            Kind = kind, PartyId = party, Date = "2026-12-25T10:00:00.000", PaidMinor = paid, Number = number, SourceNumber = source,
            Lines = { new LineRow { ArticleId = article, QuantityScaled = quantity, PriceMinor = price, CostMinor = cost } },
        },
    };

    public void Dispose() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

    /// <summary>Checks that every running total equals the sum of its ledger. Called at the end of tests that move things.</summary>
    public void AssertBooksBalance()
    {
        Assert.Equal(0, _security.Count("party p WHERE p.balance_minor <> IFNULL((SELECT SUM(e.signed_amount_minor) FROM party_entry e WHERE e.party_id = p.id), 0)"));
        Assert.Equal(0, _security.Count("article_view a WHERE a.stock_scaled <> IFNULL((SELECT SUM(m.signed_qty_scaled) FROM stock_movement m WHERE m.item_id = a.id), 0)"));
        Assert.Equal(0, _security.Count("bank_line b JOIN money_entry m ON m.id = b.money_id WHERE m.cancelled = 1 AND b.cancelled = 0"));
    }

    private string Everything()
    {
        var all = Read();
        return WireJson.Write(all) + _security.Scalar("SELECT (SELECT count(*) FROM stock_movement) || '/' || (SELECT count(*) FROM party_entry) || '/' || (SELECT IFNULL(SUM(next_number),0) FROM number_series)");
    }

    private ActorContext Actor(Role role)
    {
        if (!_actors.TryGetValue(role, out var actor))
        {
            actor = new ActorContext(_security.AddUser("user" + role, role, role == Role.Cashier ? "4826" : "long-password-1"), role);
            _actors[role] = actor;
        }

        return actor;
    }
}
