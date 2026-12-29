using System;
using System.IO;
using System.Linq;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>Migration 009 on a shop that was already working: articles, stock, clients and debts must come through, and the new tables must stay fast.</summary>
public sealed class ShopMigrationTests : IDisposable
{
    private static readonly Guid Shop = Guid.NewGuid();

    private readonly ShopDatabase _database = new(Path.Combine(TempFolder.Create(), "old.db"), "test-key");

    public void Dispose() => SqliteConnection.ClearAllPools();

    [Fact]
    public void An_older_shop_keeps_its_articles_stock_clients_and_debts()
    {
        BringTo008();
        Run($@"
INSERT INTO shop(id, legal_name) VALUES('{Shop}', 'Ancien');
INSERT INTO app_user(id, shop_id, username, password_hash, role, created_at) VALUES('u', '{Shop}', 'boss', 'x', 'Owner', '2026-01-01');
INSERT INTO stock_location(id, shop_id, name) VALUES('l', '{Shop}', 'Principal');
INSERT INTO catalog_item(id, shop_id, sku, barcode, label, stock_tracked, price_minor, tax_rate_scaled) VALUES
  ('a1', '{Shop}', 'S1', 'B1', 'Avec TVA', 1, 119000, 1900), ('a2', '{Shop}', NULL, NULL, 'Service', 0, 5000, 0), ('a3', '{Shop}', NULL, NULL, 'Sans mouvement', 1, 10000, 900);
INSERT INTO stock_movement(id, shop_id, item_id, location_id, actor_id, kind, signed_qty_scaled, recorded_at, command_id) VALUES('m', '{Shop}', 'a1', 'l', 'u', 'Receipt', 2500, '2026-01-01', 'c');
INSERT INTO stock_balance(item_id, location_id, quantity_scaled) VALUES('a1', 'l', 2500);
INSERT INTO customer(id, shop_id, customer_code, display_name, phone, active) VALUES
  ('c1', '{Shop}', 'C-0001', 'Ali', '0550', 1), ('c2', '{Shop}', 'C-0002', 'ALI', NULL, 1), ('c3', '{Shop}', 'C-0003', 'Parti', NULL, 0);
INSERT INTO customer_account_entry(id, shop_id, customer_id, kind, signed_amount_minor, recorded_at, actor_id, command_id) VALUES
  ('e1', '{Shop}', 'c1', 'Sale', 30000, '2026-01-01', 'u', 'c'), ('e2', '{Shop}', 'c1', 'Payment', -10000, '2026-01-01', 'u', 'c');");

        _database.Migrate();

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var read = ShopReader.Read(unit, Shop, new(), new Facturation.Core.Commands.ActorContext(System.Guid.NewGuid(), Facturation.Core.Role.Owner));
        var article = read.Articles.Single(a => a.Id == "a1");
        Assert.Equal((100000L, 2500L, 2500L, 0), (article.PriceMinor, article.StockScaled, article.OpeningStockScaled, article.Kind));
        Assert.Equal((5000L, 1), (read.Articles.Single(a => a.Id == "a2").PriceMinor, read.Articles.Single(a => a.Id == "a2").Kind));
        Assert.Equal(9174L, read.Articles.Single(a => a.Id == "a3").PriceMinor);

        var clients = read.Parties.OrderBy(p => p.Id).ToList();
        Assert.Equal(new[] { "Ali", "ALI (C-0002)", "Parti" }, clients.Select(c => c.Name));
        Assert.Equal((-20000L, -20000L, "0550"), (clients[0].BalanceMinor, clients[0].OpeningBalanceMinor, clients[0].Phone));
        Assert.False(clients[2].Active);
        Assert.Equal(-20000L, new ShopLedgerRepository().Number(unit, Shop, "SELECT SUM(signed_amount_minor) FROM party_entry WHERE shop_id=@shop AND party_id=@value", "c1"));
    }

    [Fact]
    public void Moves_between_accounts_made_before_are_joined_and_other_bank_lines_are_not()
    {
        BringTo(14);
        Run($@"
INSERT INTO shop(id, legal_name) VALUES('{Shop}', 'Ancien');
INSERT INTO bank_account(id, shop_id, change_no, bank, number, active) VALUES('b1', '{Shop}', 1, 'B', '1', 1), ('b2', '{Shop}', 1, 'B', '2', 1);
INSERT INTO bank_line(id, shop_id, change_no, number, date, account_id, amount_minor) VALUES
  ('in', '{Shop}', 2, 1, '2026-12-01', 'b1', 700), ('from', '{Shop}', 3, 2, '2026-12-01', 'b1', -300), ('to', '{Shop}', 3, 3, '2026-12-01', 'b2', 300),
  ('out', '{Shop}', 4, 4, '2026-12-01', 'b1', -50), ('other', '{Shop}', 5, 5, '2026-12-01', 'b2', 50);");

        _database.Migrate();

        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var lines = ShopTables.BankLines.Where(unit, Shop, "1=1").ToDictionary(l => l.Id, l => l.TransferId);
        Assert.Equal((null, "from", "from", null, null), (lines["in"], lines["from"], lines["to"], lines["out"], lines["other"]));
    }

    [Fact]
    public void An_older_shop_without_anything_in_it_can_be_brought_up_to_date()
    {
        BringTo008();
        _database.Migrate();
        _database.Migrate();
        Assert.True(_database.SchemaVersion() >= 9);
    }

    [Theory]
    [InlineData("trade_document", "(change_no, id) > (1, '') ORDER BY change_no, id LIMIT 400")]
    [InlineData("trade_line", "document_id='x' ORDER BY line_no")]
    [InlineData("trade_line", "document_id IN (SELECT value FROM json_each('[]'))")]
    [InlineData("trade_document", "kind='Sale' AND number='1'")]
    [InlineData("trade_document", "invoice_number='1'")]
    [InlineData("trade_document", "source_number='1'")]
    [InlineData("money_entry", "document_id='x'")]
    [InlineData("money_entry", "party_id='x'")]
    [InlineData("money_entry", "(change_no, id) > (1, '') ORDER BY change_no, id LIMIT 400")]
    [InlineData("bank_line", "money_id='x'")]
    [InlineData("party_entry", "party_id='x'")]
    [InlineData("proof_photo", "(change_no, id) > (1, '') ORDER BY change_no, id LIMIT 400")]
    [InlineData("proof_photo", "document_id IS NULL AND count_id IS NULL AND date<'2026'")]
    [InlineData("article_view", "id='x'")]
    [InlineData("article_view", "(change_no, id) > (1, '') ORDER BY change_no, id LIMIT 400")]
    public void A_lookup_goes_through_an_index_and_never_reads_the_whole_table(string table, string condition)
    {
        _database.Migrate();
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"EXPLAIN QUERY PLAN SELECT * FROM {table} WHERE {(condition.StartsWith("(change_no") ? "+" : string.Empty)}shop_id='s' AND {condition}";
        using var reader = command.ExecuteReader();
        var plan = string.Empty;
        while (reader.Read())
        {
            plan += reader.GetString(3) + "; ";
        }

        Assert.DoesNotContain("SCAN", plan.Replace("SCAN json_each", string.Empty));
        Assert.DoesNotContain("TEMP B-TREE", plan);
        Assert.DoesNotContain("(shop_id=?);", plan); // the shop alone narrows nothing down: there is one shop
    }

    /// <summary>The database as it was before this migration.</summary>
    private void BringTo008() => BringTo(8);

    /// <summary>Runs the scripts of an older program, up to a number.</summary>
    private void BringTo(int last)
    {
        Run("CREATE TABLE schema_version(name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)");
        var assembly = typeof(ShopDatabase).Assembly;
        foreach (var script in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.Ordinal)).OrderBy(n => n).Take(last))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(script));
            Run(reader.ReadToEnd() + $"; INSERT INTO schema_version VALUES('{script}', 'x')");
        }
    }

    private void Run(string sql)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
