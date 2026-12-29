using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core.Commands;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>
/// Reads what changed in the shop since a screen last asked. One answer holds at most about half a megabyte, far under the message limit;
/// "HasMore" says to ask again. Each answer starts with the tables other tables point at, so nothing points at a row that was not sent.
/// What a person may not see is never sent: it is blanked or left out here, not hidden on the screen.
/// </summary>
internal sealed class ShopReader
{
    private const int RowsAtOnce = 400;
    private const int MostCharacters = 400_000;
    private readonly UnitOfWork _unit;
    private readonly Guid _shopId;
    private readonly Dictionary<string, ShopCursor> _cursors;
    private int _characters;
    private bool _hasMore;

    private ShopReader(UnitOfWork unit, Guid shopId, Dictionary<string, ShopCursor> cursors)
    {
        _unit = unit;
        _shopId = shopId;
        _cursors = cursors;
    }

    /// <summary>Reads the next part.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="shopId">The shop.</param>
    /// <param name="query">Where the screen is.</param>
    /// <param name="actor">Who asks.</param>
    internal static ShopChanges Read(UnitOfWork unit, Guid shopId, ShopChangesQuery query, ActorContext actor)
    {
        var seesCosts = actor.May(RightsCatalog.SeeCosts);
        var reader = new ShopReader(unit, shopId, query.Cursors ?? new Dictionary<string, ShopCursor>());
        var changes = new ShopChanges();
        reader.Take("Names", ShopTables.Names, changes.Names);
        reader.Take("Accounts", ShopTables.Accounts, changes.Accounts); // the names are needed to choose where a cheque goes
        reader.Take("Parties", ShopTables.Parties, changes.Parties, parties => Blank(parties, actor.May(RightsCatalog.Suppliers), HideDebt));
        reader.Take("Articles", ShopTables.Articles, changes.Articles, articles => Blank(articles, seesCosts, HideCosts));
        reader.Take("Documents", ShopTables.Documents, changes.Documents, documents =>
        {
            AddLines(unit, shopId, documents);
            Blank(documents, seesCosts, HideCosts);
        });
        reader.Take("Invoices", ShopTables.Invoices, changes.Invoices);
        if (actor.May(RightsCatalog.Expenses))
        {
            reader.Take("Expenses", ShopTables.Expenses, changes.Expenses);
        }

        reader.Take("Money", ShopTables.Money, changes.Money, money => HideMoney(money, actor));
        reader.Take("Shares", ShopTables.Shares, changes.Shares);
        reader.Take("Floats", ShopTables.Floats, changes.Floats);
        reader.Take("Closings", ShopTables.Closings, changes.Closings);
        if (actor.May(RightsCatalog.Bank))
        {
            reader.Take("BankLines", ShopTables.BankLines, changes.BankLines);
        }

        reader.Take("Counts", ShopTables.Counts, changes.Counts, counts => Blank(counts, seesCosts, c => c.CostMinor = 0));
        reader.Take("Photos", ShopTables.Photos, changes.Photos);
        if (actor.May(RightsCatalog.ActivityLog))
        {
            reader.Take("Activity", ShopTables.Activity, changes.Activity);
            reader.Take("Prices", ShopTables.PriceChanges, changes.Prices, prices => Blank(prices, seesCosts, p => p.CostBeforeMinor = p.CostAfterMinor = 0));
        }

        changes.Cursors = reader._cursors;
        changes.HasMore = reader._hasMore;
        return changes;
    }

    private static void Blank<T>(List<T> rows, bool seesCosts, Action<T> hide)
    {
        if (!seesCosts)
        {
            rows.ForEach(hide);
        }
    }

    private static void HideDebt(PartyRow party)
    {
        if (party.IsSupplier)
        {
            party.BalanceMinor = party.OpeningBalanceMinor = 0;
        }
    }

    /// <summary>
    /// The money of clients is for everybody who sells. Whoever counts the till needs every amount that went through it, but learns who was paid
    /// and what for only with the right to; for anybody else those amounts are zero.
    /// </summary>
    private static void HideMoney(List<MoneyRow> money, ActorContext actor)
    {
        var countsTill = actor.May(RightsCatalog.Till);
        foreach (var entry in money.Where(m => m.Kind is not ("Sale" or "ClientPayment" or "ClientRefund")))
        {
            var isKnown = entry.Kind switch
            {
                "Expense" => actor.May(RightsCatalog.Expenses),
                "SupplierPayment" or "SupplierRefund" => actor.May(RightsCatalog.Suppliers) || actor.May(RightsCatalog.PurchaseHistory),
                _ => countsTill,
            };
            if (!isKnown)
            {
                entry.Name = entry.Remark = entry.PartyBank = entry.PieceNumber = string.Empty;
                entry.PartyId = entry.DocumentId = entry.ExpenseId = null;
                entry.BalanceBeforeMinor = 0;
                entry.AmountMinor = countsTill ? entry.AmountMinor : 0;
            }
        }
    }

    private static void HideCosts(ArticleRow article) => article.CostMinor = article.LastCostMinor = 0;

    /// <summary>On a document with a supplier every amount is a cost.</summary>
    private static void HideCosts(DocumentRow document)
    {
        var isWithSupplier = document.Kind is "Purchase" or "SupplierReturn" or "Order";
        foreach (var line in document.Lines)
        {
            line.CostMinor = 0;
            line.PriceMinor = isWithSupplier ? 0 : line.PriceMinor;
        }

        if (isWithSupplier)
        {
            document.DiscountMinor = document.VatMinor = document.StampMinor = document.PaidMinor = 0;
        }
    }

    /// <summary>Reads the lines of many documents in one go.</summary>
    private static void AddLines(UnitOfWork unit, Guid shopId, List<DocumentRow> documents)
    {
        var lines = ShopTables.Lines.Where(unit, shopId, "document_id IN (SELECT value FROM json_each(@p0))", WireJson.Write(documents.Select(d => d.Id))).ToLookup(l => l.DocumentId);
        documents.ForEach(d => d.Lines = lines[d.Id].OrderBy(l => l.LineNo).ToList());
    }

    private void Take<T>(string name, ShopTable<T> table, List<T> into, Action<List<T>> complete = null)
        where T : ShopRow, new()
    {
        while (!_hasMore)
        {
            _cursors.TryGetValue(name, out var cursor);
            var rows = table.Since(_unit, _shopId, cursor?.ChangeNo ?? 0, cursor?.Id, RowsAtOnce);
            complete?.Invoke(rows);
            foreach (var row in rows)
            {
                if (_characters >= MostCharacters)
                {
                    _hasMore = true;
                    return;
                }

                _characters += WireJson.Write(row).Length;
                into.Add(row);
                _cursors[name] = new ShopCursor { ChangeNo = row.ChangeNo, Id = row.Id };
            }

            if (rows.Count < RowsAtOnce)
            {
                return;
            }
        }
    }
}
