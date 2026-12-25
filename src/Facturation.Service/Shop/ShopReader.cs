using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;

namespace Facturation.Service.Shop;

/// <summary>
/// Reads what changed in the shop since a screen last asked. One answer holds at most about half a megabyte, far under the message limit;
/// "HasMore" says to ask again. Each answer starts with the tables other tables point at, so nothing points at a row that was not sent.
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
    internal static ShopChanges Read(UnitOfWork unit, Guid shopId, ShopChangesQuery query)
    {
        var reader = new ShopReader(unit, shopId, query.Cursors ?? new Dictionary<string, ShopCursor>());
        var changes = new ShopChanges();
        reader.Take("Names", ShopTables.Names, changes.Names);
        reader.Take("Accounts", ShopTables.Accounts, changes.Accounts);
        reader.Take("Parties", ShopTables.Parties, changes.Parties);
        reader.Take("Articles", ShopTables.Articles, changes.Articles);
        reader.Take("Documents", ShopTables.Documents, changes.Documents, documents => AddLines(unit, shopId, documents));
        reader.Take("Invoices", ShopTables.Invoices, changes.Invoices);
        reader.Take("Expenses", ShopTables.Expenses, changes.Expenses);
        reader.Take("Money", ShopTables.Money, changes.Money);
        reader.Take("Shares", ShopTables.Shares, changes.Shares);
        reader.Take("Floats", ShopTables.Floats, changes.Floats);
        reader.Take("Closings", ShopTables.Closings, changes.Closings);
        reader.Take("BankLines", ShopTables.BankLines, changes.BankLines);
        reader.Take("Counts", ShopTables.Counts, changes.Counts);
        reader.Take("Photos", ShopTables.Photos, changes.Photos);
        reader.Take("Activity", ShopTables.Activity, changes.Activity);
        changes.Cursors = reader._cursors;
        changes.HasMore = reader._hasMore;
        return changes;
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
