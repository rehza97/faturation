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
            int total;
            using (var unit = new UnitOfWork(h.Database, forReadingOnly: true))
            {
                sw.Restart();
                products = catalog.Page(unit, "", 0, 100, out total);
                Say("FIRST PAGE of 100 products, no search (what the screen loads): " + sw.ElapsedMilliseconds + " ms (" + total.ToString("N0") + " products in all)");
                sw.Restart();
                var far = catalog.Page(unit, "", filled - 100, 100, out _);
                Say("LAST page (offset " + (filled - 100).ToString("N0") + "): " + sw.ElapsedMilliseconds + " ms (" + far.Count + " rows)");
                sw.Restart();
                var narrow = catalog.Page(unit, "NUMÉRO " + (filled / 2) + " ", 0, 100, out var narrowTotal);
                Say("search with accents and capitals that matches few ('NUMÉRO " + (filled / 2) + "'): " + sw.ElapsedMilliseconds + " ms (" + narrowTotal + " match, " + narrow.Count + " shown)");
                sw.Restart();
                catalog.Page(unit, "produit", 0, 100, out var broadTotal);
                Say("search matching EVERY product ('produit'): " + sw.ElapsedMilliseconds + " ms (" + broadTotal.ToString("N0") + " match, 100 shown)");
                sw.Restart();
                catalog.Page(unit, "6130000000" + (filled / 3).ToString("D3"), 0, 100, out _);
                Say("search by barcode text: " + sw.ElapsedMilliseconds + " ms");
                sw.Restart();
                customers.Page(unit, "", 0, 100, out var customerTotal);
                Say("FIRST PAGE of 100 customers: " + sw.ElapsedMilliseconds + " ms (" + customerTotal.ToString("N0") + " customers in all)");
                sw.Restart();
                customers.Page(unit, "0550", 0, 100, out _);
                Say("customer search by phone part: " + sw.ElapsedMilliseconds + " ms");
                sw.Restart();
                for (var i = 0; i < 200; i++)
                {
                    catalog.FindByBarcode(unit, h.ShopId, (6130000000000L + rnd.Next(filled)).ToString());
                    catalog.FindBySku(unit, h.ShopId, "sku-" + rnd.Next(filled));
                }

                Say("barcode + SKU lookup (the till scan): " + (sw.Elapsed.TotalMilliseconds / 400.0).ToString("F2") + " ms each (average of 400)");
            }

            var body = WireJson.Write(new ProductsInfo
            {
                Total = total,
                Products = products.Select(p => new ProductSummary { Id = p.Id.ToString(), Label = p.Label, Sku = p.Sku, Barcode = p.Barcode, PriceMinor = p.PriceMinor, TaxRateScaled = p.TaxRateScaled, StockTracked = p.StockTracked, Active = p.Active, OnHandScaled = p.OnHandScaled }).ToList(),
            });
            var bytes = Encoding.UTF8.GetByteCount(body);
            Say("one page as sent over the pipe: " + (bytes / 1024.0).ToString("F0") + " KB (limit 1 024 KB) -> " + (bytes <= 1024 * 1024 ? "fits" : "TOO BIG"));
            var maxBody = WireJson.Write(new ProductsInfo { Products = products.Concat(products).Take(ListQuery.MaxLimit).Select(p => new ProductSummary { Id = p.Id.ToString(), Label = p.Label, Sku = p.Sku, Barcode = p.Barcode }).ToList() });
            Say("the biggest page the service ever sends (" + ListQuery.MaxLimit + " rows): about " + (Encoding.UTF8.GetByteCount(maxBody) * 2 / 1024.0).ToString("F0") + " KB");

            var fake = new FakeServiceClient { ProductsResult = ClientResult<ProductsInfo>.Success(WireJson.Read<ProductsInfo>(body)) };
            var vm = new ProductsViewModel(fake, "Owner", TimeSpan.Zero);
            sw.Restart();
            await vm.LoadAsync();
            Say("screen model builds the 100 rows: " + sw.ElapsedMilliseconds + " ms");

            var item = products[rnd.Next(products.Count)].Id.ToString();
            sw.Restart();
            var outcome = h.Run(h.Owner, ReceiveStockHandler.CommandName, WireJson.Write(new StockEntryPayload { ItemId = item, QuantityScaled = 5000, Note = "charge" }));
            Say("receive stock through the full safe-save pipeline: " + sw.ElapsedMilliseconds + " ms (" + (outcome.Succeeded ? "ok" : outcome.ErrorCode) + ")");
            if (target != targets[targets.Count - 1])
            {
                continue; // the automatic code would take the next number the next fill step wants
            }

            using (var seed = h.Database.Open())
            {
                Exec(seed, "INSERT INTO number_series(id, shop_id, kind, series_key, next_number) VALUES('" + Guid.NewGuid() + "','" + shop + "','customer',''," + (filled + 1) + ")"); // as the migration seeds it
            }

            sw.Restart();
            var made = h.Run(h.Owner, CreateCustomerHandler.CommandName, WireJson.Write(new CreateCustomerPayload { Name = "Nouveau client de charge" }));
            Say("create a customer (automatic code from the counter): " + sw.ElapsedMilliseconds + " ms (" + (made.Succeeded ? "ok" : made.ErrorCode) + ")");
            sw.Restart();
            var integrity = Convert.ToString(h.Scalar("PRAGMA quick_check"));
            Say("database quick integrity check: " + sw.ElapsedMilliseconds + " ms (" + integrity + ")");
            await MeasureInvoicesAsync(h, products, Say);
        }

        var path = Environment.GetEnvironmentVariable("FACTURATION_LOAD_REPORT") ?? Path.Combine(Path.GetTempPath(), "facturation-load-report.txt");
        File.WriteAllText(path, report.ToString(), Encoding.UTF8);
    }

    /// <summary>Adds many invoices by bulk insert (3 lines, one card payment each; every tenth belongs to one customer) and measures the invoice screens and one real sale.</summary>
    private static async Task MeasureInvoicesAsync(SecurityHarness h, List<ProductRecord> products, Action<string> say)
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("FACTURATION_LOAD_INVOICES"), out var wanted) ? wanted : 100_000;
        if (count <= 0)
        {
            return;
        }

        var shop = h.ShopId.ToString();
        var actor = h.OwnerId.ToString();
        string customer;
        using (var c = h.Database.Open())
        {
            using var read = c.CreateCommand();
            read.CommandText = "SELECT id FROM customer ORDER BY customer_code LIMIT 1";
            customer = Convert.ToString(read.ExecuteScalar());
        }

        var sw = Stopwatch.StartNew();
        using (var c = h.Database.Open())
        using (var tx = c.BeginTransaction())
        {
            using var doc = Prepare(c, tx, "INSERT INTO document(id, shop_id, kind, series_key, number, number_text, customer_id, buyer_name, buyer_code, seller_name, business_date, issued_at, issuer_id, subtotal_minor, tax_minor, total_minor, command_id) VALUES(@id,@shop,'Invoice','2026',@n,@text,@cust,@bn,@bc,'Epicerie','2026-12-23','2026-12-23T10:00:00Z',@actor,@sub,@tax,@total,@cmd)", "@id", "@shop", "@n", "@text", "@cust", "@bn", "@bc", "@actor", "@sub", "@tax", "@total", "@cmd");
            using var line = Prepare(c, tx, "INSERT INTO document_line(id, document_id, line_no, item_id, label, sku, quantity_scaled, unit_price_minor, tax_rate_scaled, tax_minor, total_minor) VALUES(@id,@doc,@no,@item,@label,@sku,2000,@price,1900,@tax,@total)", "@id", "@doc", "@no", "@item", "@label", "@sku", "@price", "@tax", "@total");
            using var pay = Prepare(c, tx, "INSERT INTO payment(id, shop_id, customer_id, method, amount_minor, received_at, actor_id, command_id) VALUES(@id,@shop,@cust,'Card',@amount,'2026-12-23T10:00:00Z',@actor,@cmd)", "@id", "@shop", "@cust", "@amount", "@actor", "@cmd");
            using var alloc = Prepare(c, tx, "INSERT INTO payment_allocation(id, payment_id, document_id, amount_minor) VALUES(@id,@pay,@doc,@amount)", "@id", "@pay", "@doc", "@amount");
            using var entry = Prepare(c, tx, "INSERT INTO customer_account_entry(id, shop_id, customer_id, kind, signed_amount_minor, document_id, recorded_at, actor_id, command_id) VALUES(@id,@shop,@cust,'Sale',@amount,@doc,'2026-12-23T10:00:00Z',@actor,@cmd)", "@id", "@shop", "@cust", "@amount", "@doc", "@actor", "@cmd");
            for (var i = 1; i <= count; i++)
            {
                var docId = Guid.NewGuid().ToString();
                var named = i % 10 == 0;
                var total = 3 * 2 * 10_000L;
                Set(doc, ("@id", docId), ("@shop", shop), ("@n", (long)i), ("@text", "2026-" + i.ToString("D6")), ("@cust", named ? customer : null), ("@bn", named ? "Client numéro 0 lait" : null), ("@bc", named ? "C-0001" : null), ("@actor", actor), ("@sub", total - 9_580), ("@tax", 9_580L), ("@total", total), ("@cmd", Guid.NewGuid().ToString()));
                doc.ExecuteNonQuery();
                for (var l = 0; l < 3; l++)
                {
                    var product = products[(i + l) % products.Count];
                    Set(line, ("@id", Guid.NewGuid().ToString()), ("@doc", docId), ("@no", l + 1), ("@item", product.Id.ToString()), ("@label", product.Label), ("@sku", product.Sku), ("@price", 10_000L), ("@tax", 3_193L), ("@total", 20_000L));
                    line.ExecuteNonQuery();
                }

                var payId = Guid.NewGuid().ToString();
                Set(pay, ("@id", payId), ("@shop", shop), ("@cust", named ? customer : null), ("@amount", total), ("@actor", actor), ("@cmd", Guid.NewGuid().ToString()));
                pay.ExecuteNonQuery();
                Set(alloc, ("@id", Guid.NewGuid().ToString()), ("@pay", payId), ("@doc", docId), ("@amount", total));
                alloc.ExecuteNonQuery();
                if (named)
                {
                    Set(entry, ("@id", Guid.NewGuid().ToString()), ("@shop", shop), ("@cust", customer), ("@amount", total), ("@doc", docId), ("@actor", actor), ("@cmd", Guid.NewGuid().ToString()));
                    entry.ExecuteNonQuery();
                }
            }

            Exec(c, "INSERT INTO number_series(id, shop_id, kind, series_key, next_number) VALUES('" + Guid.NewGuid() + "','" + shop + "','invoice','2026'," + (count + 1) + ")");
            tx.Commit();
        }

        say("");
        say("=== " + count.ToString("N0") + " invoices (3 lines, 1 payment each; every 10th for one customer) added in " + sw.Elapsed.TotalSeconds.ToString("F1") + " s ===");
        var documents = new DocumentRepository();
        var accounts = new CustomerAccountRepository();
        using (var unit = new UnitOfWork(h.Database, forReadingOnly: true))
        {
            sw.Restart();
            var first = documents.Page(unit, h.ShopId, "", 0, 100, out var total);
            say("FIRST PAGE of 100 invoices (newest first): " + sw.ElapsedMilliseconds + " ms (" + total.ToString("N0") + " in all, newest " + first[0].NumberText + ")");
            sw.Restart();
            documents.Page(unit, h.ShopId, "", count - 100, 100, out _);
            say("LAST page of invoices: " + sw.ElapsedMilliseconds + " ms");
            sw.Restart();
            var byNumber = documents.Page(unit, h.ShopId, "2026-" + (count / 2).ToString("D6"), 0, 100, out var found);
            say("search by invoice number: " + sw.ElapsedMilliseconds + " ms (" + found + " found)");
            sw.Restart();
            documents.Page(unit, h.ShopId, "numero 0 lait", 0, 100, out var byName);
            say("search by customer name (matches every 10th): " + sw.ElapsedMilliseconds + " ms (" + byName.ToString("N0") + " found)");
            sw.Restart();
            var balance = accounts.Balance(unit, Guid.Parse(customer));
            say("balance of the customer with " + (count / 10).ToString("N0") + " entries: " + sw.ElapsedMilliseconds + " ms (" + balance + ")");
            var detail = documents.FindWithLines(unit, byNumber[0].Id);
            say("one invoice with its lines: " + detail.Lines.Count + " lines");
        }

        var item = products[0];
        long sold = 0;
        sw.Restart();
        for (var i = 0; i < 20; i++)
        {
            var sale = h.Run(h.Owner, IssueInvoiceHandler.CommandName, WireJson.Write(new IssueInvoicePayload
            {
                Lines = { new IssueInvoiceLine { ItemId = item.Id.ToString(), QuantityScaled = 1000, UnitPriceMinor = item.PriceMinor } },
                Payments = { new IssueInvoicePayment { Method = "Card", AmountMinor = item.PriceMinor } },
            }));
            sold += sale.Succeeded ? 1 : 0;
        }

        say("issue a real sale (full safe-save: number, stock, payment): " + (sw.Elapsed.TotalMilliseconds / 20.0).ToString("F0") + " ms each (" + sold + " of 20 succeeded)");
        sw.Restart();
        var integrity = Convert.ToString(h.Scalar("PRAGMA quick_check"));
        say("database quick integrity check with the invoices: " + sw.ElapsedMilliseconds + " ms (" + integrity + ")");
        await Task.CompletedTask;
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
            cmd.Parameters[name].Value = value ?? DBNull.Value;
        }
    }
}
