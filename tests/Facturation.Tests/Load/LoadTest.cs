using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Load;

/// <summary>
/// Opt-in speed test with a very large shop. It does nothing unless the environment variable FACTURATION_LOAD is set
/// (to a comma list of product counts, for example "1000,10000,100000,500000"), so the normal test run stays fast.
/// It fills a REAL encrypted database in a temporary folder (never the shop's real data), measures the reads the screens do,
/// and writes a report to the file named by FACTURATION_LOAD_REPORT (default: the temp folder).
/// </summary>
public class LoadTest
{
    private static readonly string[] Words = { "lait", "pain", "huile", "sucre", "farine", "café", "thé", "riz", "pâtes", "savon" };

    [Fact]
    public async Task Fill_the_database_and_measure_the_speed()
    {
        var plan = Environment.GetEnvironmentVariable("FACTURATION_LOAD");
        if (string.IsNullOrWhiteSpace(plan))
        {
            return;
        }

        var report = new StringBuilder();
        void Say(string line)
        {
            report.AppendLine(line);
            Console.WriteLine(line);
        }

        var h = new SecurityHarness();
        var catalog = new CatalogRepository();
        var customers = new CustomerRepository();
        var location = Guid.NewGuid().ToString();
        var shop = h.ShopId.ToString();
        var actor = h.OwnerId.ToString();
        var rnd = new Random(1);
        var filled = 0;
        long movementsTotal = 0;

        using (var c = h.Database.Open())
        {
            Exec(c, "INSERT INTO stock_location(id, shop_id, name) VALUES('" + location + "','" + shop + "','Principal')");
        }

        var targets = plan.Split(',').Select(p => int.Parse(p.Trim())).ToList();
        foreach (var target in targets)
        {
            var sw = Stopwatch.StartNew();
            using (var c = h.Database.Open())
            using (var tx = c.BeginTransaction())
            {
                using var insertProduct = Prepare(c, tx, "INSERT INTO catalog_item(id, shop_id, sku, barcode, label, stock_tracked, price_minor, tax_rate_scaled, active, created_at, updated_at) VALUES(@id,@shop,@sku,@barcode,@label,1,@price,1900,1,@now,@now)", "@id", "@shop", "@sku", "@barcode", "@label", "@price", "@now");
                using var insertBalance = Prepare(c, tx, "INSERT INTO stock_balance(item_id, location_id, condition, quantity_scaled, row_version) VALUES(@id,@loc,'Available',@qty,1)", "@id", "@loc", "@qty");
                using var insertMove = Prepare(c, tx, "INSERT INTO stock_movement(id, shop_id, item_id, location_id, actor_id, kind, condition, signed_qty_scaled, reason, recorded_at, command_id) VALUES(@mid,@shop,@id,@loc,@actor,'Receipt','Available',@qty,NULL,@now,@cmd)", "@mid", "@shop", "@id", "@loc", "@actor", "@qty", "@now", "@cmd");
                using var insertCustomer = Prepare(c, tx, "INSERT INTO customer(id, shop_id, customer_code, display_name, phone, address, notes, active, created_at, updated_at) VALUES(@id,@shop,@code,@name,@phone,'Alger','note',1,@now,@now)", "@id", "@shop", "@code", "@name", "@phone", "@now");
                const string Now = "2026-12-23T10:00:00Z";
                for (; filled < target; filled++)
                {
                    var id = Guid.NewGuid().ToString();
                    var qty = (long)rnd.Next(1, 100_000);
                    Set(insertProduct, ("@id", id), ("@shop", shop), ("@sku", "SKU-" + filled), ("@barcode", (6130000000000L + filled).ToString()), ("@label", "Produit numéro " + filled + " " + Words[filled % Words.Length]), ("@price", (long)rnd.Next(100, 5_000_000)), ("@now", Now));
                    insertProduct.ExecuteNonQuery();
                    Set(insertBalance, ("@id", id), ("@loc", location), ("@qty", qty));
                    insertBalance.ExecuteNonQuery();
                    Set(insertMove, ("@mid", Guid.NewGuid().ToString()), ("@shop", shop), ("@id", id), ("@loc", location), ("@actor", actor), ("@qty", qty), ("@now", Now), ("@cmd", Guid.NewGuid().ToString()));
                    insertMove.ExecuteNonQuery();
                    movementsTotal++;
                    Set(insertCustomer, ("@id", Guid.NewGuid().ToString()), ("@shop", shop), ("@code", "C-" + (filled + 1).ToString("D4")), ("@name", "Client numéro " + filled + " " + Words[filled % Words.Length]), ("@phone", "05" + (50000000 + filled)), ("@now", Now));
                    insertCustomer.ExecuteNonQuery();
                }

                tx.Commit();
            }

            var fillSeconds = sw.Elapsed.TotalSeconds;
            var size = new FileInfo(Path.Combine(h.Folder, "shop.db")).Length;
            Say("");
            Say("=== " + filled.ToString("N0") + " products + " + filled.ToString("N0") + " customers + " + movementsTotal.ToString("N0") + " stock movements ===");
            Say("added in this step: " + fillSeconds.ToString("F1") + " s; database file: " + (size / 1024.0 / 1024.0).ToString("F1") + " MB");

            List<ProductRecord> products;
            using (var unit = new UnitOfWork(h.Database, forReadingOnly: true))
            {
                sw.Restart();
                products = catalog.ListWithStock(unit);
                Say("list ALL products with stock (what the screen loads): " + sw.ElapsedMilliseconds + " ms (" + products.Count.ToString("N0") + " rows)");
                sw.Restart();
                var all = customers.List(unit);
                Say("list ALL customers: " + sw.ElapsedMilliseconds + " ms (" + all.Count.ToString("N0") + " rows)");
                sw.Restart();
                for (var i = 0; i < 200; i++)
                {
                    catalog.FindByBarcode(unit, (6130000000000L + rnd.Next(filled)).ToString());
                    catalog.FindBySku(unit, "sku-" + rnd.Next(filled));
                }

                Say("barcode + SKU lookup (the till scan): " + (sw.Elapsed.TotalMilliseconds / 400.0).ToString("F2") + " ms each (average of 400)");
            }

            var body = WireJson.Write(new ProductsInfo
            {
                Products = products.Select(p => new ProductSummary { Id = p.Id.ToString(), Label = p.Label, Sku = p.Sku, Barcode = p.Barcode, PriceMinor = p.PriceMinor, TaxRateScaled = p.TaxRateScaled, StockTracked = p.StockTracked, Active = p.Active, OnHandScaled = p.OnHandScaled }).ToList(),
            });
            var bytes = Encoding.UTF8.GetByteCount(body);
            Say("product list as sent over the pipe: " + (bytes / 1024.0 / 1024.0).ToString("F2") + " MB (limit 1 MB) -> " + (bytes <= 1024 * 1024 ? "fits" : "TOO BIG, the screen would get an error"));

            var fake = new FakeServiceClient { ProductsResult = ClientResult<ProductsInfo>.Success(WireJson.Read<ProductsInfo>(body)) };
            var vm = new ProductsViewModel(fake, "Owner");
            sw.Restart();
            await vm.LoadAsync();
            Say("screen model builds the rows: " + sw.ElapsedMilliseconds + " ms");
            sw.Restart();
            vm.Search = "numéro " + (filled / 2);
            Say("search typed in the box (filter " + filled.ToString("N0") + " rows): " + sw.ElapsedMilliseconds + " ms, " + vm.Products.Count + " match(es)");
            sw.Restart();
            for (var i = 1; i <= 6; i++)
            {
                vm.Search = "Produit".Substring(0, i);
            }

            Say("six keystrokes of a broad search (last shows " + vm.Products.Count.ToString("N0") + " rows): " + sw.ElapsedMilliseconds + " ms total");
            vm.Search = string.Empty;

            var item = products[rnd.Next(products.Count)].Id.ToString();
            sw.Restart();
            var outcome = h.Run(h.Owner, ReceiveStockHandler.CommandName, WireJson.Write(new StockEntryPayload { ItemId = item, QuantityScaled = 5000, Note = "charge" }));
            Say("receive stock through the full safe-save pipeline: " + sw.ElapsedMilliseconds + " ms (" + (outcome.Succeeded ? "ok" : outcome.ErrorCode) + ")");
            if (target != targets[targets.Count - 1])
            {
                continue; // the automatic code would take the next number the next fill step wants
            }

            sw.Restart();
            var made = h.Run(h.Owner, CreateCustomerHandler.CommandName, WireJson.Write(new CreateCustomerPayload { Name = "Nouveau client de charge" }));
            Say("create a customer (automatic code scans every code): " + sw.ElapsedMilliseconds + " ms (" + (made.Succeeded ? "ok" : made.ErrorCode) + ")");
            sw.Restart();
            var integrity = Convert.ToString(h.Scalar("PRAGMA quick_check"));
            Say("database quick integrity check: " + sw.ElapsedMilliseconds + " ms (" + integrity + ")");
        }

        var path = Environment.GetEnvironmentVariable("FACTURATION_LOAD_REPORT") ?? Path.Combine(Path.GetTempPath(), "facturation-load-report.txt");
        File.WriteAllText(path, report.ToString(), Encoding.UTF8);
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static SqliteCommand Prepare(SqliteConnection c, SqliteTransaction tx, string sql, params string[] names)
    {
        var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var n in names)
        {
            cmd.Parameters.Add(new SqliteParameter(n, null));
        }

        return cmd;
    }

    private static void Set(SqliteCommand cmd, params (string Name, object Value)[] values)
    {
        foreach (var (name, value) in values)
        {
            cmd.Parameters[name].Value = value;
        }
    }
}
