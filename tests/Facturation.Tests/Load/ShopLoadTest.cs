using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Shop;
using Facturation.Data.Unit;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Load;

/// <summary>
/// Opt-in speed test of a shop with years of sales. It does nothing unless FACTURATION_SHOP_LOAD holds a number of sales, for example "50000".
/// It fills a real encrypted database in a temporary folder and measures sign-in and one sale. The report goes to the file named by FACTURATION_LOAD_REPORT.
/// </summary>
[Collection("ShopBook")]
public sealed class ShopLoadTest
{
    [Fact]
    public async Task Measure_a_shop_with_years_of_sales()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("FACTURATION_SHOP_LOAD"), out var sales))
        {
            return;
        }

        var report = new StringBuilder();
        using var shop = await LiveShop.OpenAsync();
        await LiveShop.Saved(ShopDesk.SaveAsync(new ShopArticle("A", "A", "Article", "F", 1000m, 800m, 500m)));
        await LiveShop.Saved(ShopDesk.SaveAsync(false, new ShopParty("Client", 0m) { Code = "CL1" }));
        Fill(shop, sales);

        async Task Time(string what, Func<Task> action)
        {
            var watch = Stopwatch.StartNew();
            await action();
            report.AppendLine($"{what}: {watch.ElapsedMilliseconds} ms");
        }

        await Time("the service reading it all", () => Task.Run(() => ReadAll(shop)));
        await Time($"sign-in with {sales} sales of 3 lines", () => shop.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword));
        Assert.Equal(sales, ShopBook.Documents.Count);
        await Time("one sale", async () => await LiveShop.Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, ShopParty.Clients[1], new[] { new TradeLine(ShopArticle.All[0], 1m, 800m, 0m) }))));
        await Time("read nothing new", async () => Assert.Null(await ShopStore.Current.RefreshAsync()));
        await Time("stock window", () => Task.Run(() => StockLevel.All(DateTime.Today)));
        await Time("account of a client", () => Task.Run(() => ShopBook.Statement(ShopParty.Clients[1], true)));
        report.AppendLine($"memory in use: {GC.GetTotalMemory(true) / 1_000_000} MB");
        File.WriteAllText(Environment.GetEnvironmentVariable("FACTURATION_LOAD_REPORT") ?? Path.Combine(Path.GetTempPath(), "shop-load.txt"), report.ToString());
    }

    private static void ReadAll(LiveShop shop)
    {
        using var unit = new UnitOfWork(shop.Service.Database, forReadingOnly: true);
        var query = new ShopChangesQuery();
        ShopChanges part;
        do
        {
            part = ShopReader.Read(unit, shop.Service.ShopId, query, shop.Service.Owner);
            query.Cursors = part.Cursors;
        }
        while (part.HasMore);
    }

    /// <summary>Writes the sales straight in the tables: a tenth of them to a named client, all paid.</summary>
    private static void Fill(LiveShop shop, int sales)
    {
        using var connection = shop.Service.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $@"
BEGIN;
CREATE TEMP TABLE n AS WITH RECURSIVE c(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM c WHERE i < {sales}) SELECT i FROM c;
INSERT INTO trade_document(id, shop_id, change_no, kind, number, party_id, date, user_name, paid_minor, command_id)
  SELECT 'd' || i, s.id, 10 + i, 'Sale', 'N' || i, CASE WHEN i % 10 = 0 THEN (SELECT id FROM party LIMIT 1) END, '2026-01-01T10:00:00.000', 'boss', 240000, 'load' FROM n, shop s;
INSERT INTO trade_line(id, shop_id, change_no, document_id, line_no, article_id, label, quantity_scaled, price_minor, cost_minor, tax_rate_scaled, delivered)
  SELECT 'd' || i || '-' || k.k, s.id, 10 + i, 'd' || i, k.k, (SELECT id FROM catalog_item LIMIT 1), 'Article', 1000, 80000, 50000, 1900, 1 FROM n, shop s, (SELECT 1 k UNION SELECT 2 UNION SELECT 3) k;
INSERT INTO money_entry(id, shop_id, change_no, kind, date, user_name, name, amount_minor, number, document_id, command_id)
  SELECT 'm' || i, s.id, 10 + i, 'Sale', '2026-01-01T10:00:00.000', 'boss', '', 240000, 'N' || i, 'd' || i, 'load' FROM n, shop s;
INSERT INTO activity(id, shop_id, change_no, date, user_name, theme, what)
  SELECT 'a' || i, s.id, 10 + i, '2026-01-01T10:00:00.000', 'boss', 'Sale', 'N' || i FROM n, shop s;
UPDATE shop_change SET last_no = {sales} + 10;
COMMIT;";
        command.CommandTimeout = 0;
        command.ExecuteNonQuery();
    }
}
