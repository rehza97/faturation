using System;
using System.Linq;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>Real encrypted database, real triggers. No mocks.</summary>
public class CatalogStockDatabaseTests
{
    private readonly SecurityHarness _h = new();
    private readonly CatalogRepository _catalog = new();
    private readonly StockRepository _stock = new();

    private ProductRecord NewProduct(string label = "Lait", string sku = null, string barcode = null, bool tracked = true) => new()
    {
        Id = Guid.NewGuid(),
        ShopId = _h.ShopId,
        Label = label,
        Sku = sku,
        Barcode = barcode,
        PriceMinor = 12000,
        TaxRateScaled = 1900,
        StockTracked = tracked,
        Active = true,
    };

    private void Add(ProductRecord product)
    {
        using var unit = new UnitOfWork(_h.Database);
        _catalog.Insert(unit, product, _h.Clock.UtcNow);
        unit.Commit();
    }

    private void Move(Guid item, StockMovementKind kind, long qty, string reason = null)
    {
        using var unit = new UnitOfWork(_h.Database);
        var location = _stock.EnsureDefaultLocation(unit, _h.ShopId);
        _stock.Post(unit, _h.ShopId, item, location, _h.OwnerId, kind, qty, reason, Guid.NewGuid(), _h.Clock.UtcNow);
        unit.Commit();
    }

    [Fact]
    public void A_product_round_trips_with_every_field_and_can_be_found_by_id_sku_and_barcode_ignoring_case()
    {
        var product = NewProduct("Lait 1L", "LAIT-1", "6130000000011");
        Add(product);

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        foreach (var found in new[] { _catalog.FindById(unit, product.Id), _catalog.FindBySku(unit, _h.ShopId, "lait-1"), _catalog.FindByBarcode(unit, _h.ShopId, "6130000000011") })
        {
            Assert.Equal(product.Id, found.Id);
            Assert.Equal("Lait 1L", found.Label);
            Assert.Equal(12000, found.PriceMinor);
            Assert.Equal(1900, found.TaxRateScaled);
            Assert.True(found.StockTracked);
            Assert.True(found.Active);
        }

        Assert.Null(_catalog.FindBySku(unit, _h.ShopId, "other"));
        Assert.Null(_catalog.FindById(unit, Guid.NewGuid()));
    }

    [Fact]
    public void Update_changes_the_details_and_can_switch_a_product_off_without_deleting_it()
    {
        var product = NewProduct();
        Add(product);
        product.Label = "Lait demi-écrémé";
        product.PriceMinor = 13000;
        product.Active = false;
        using (var unit = new UnitOfWork(_h.Database))
        {
            _catalog.Update(unit, product, _h.Clock.UtcNow);
            unit.Commit();
        }

        using var read = new UnitOfWork(_h.Database, forReadingOnly: true);
        var found = _catalog.FindById(read, product.Id);
        Assert.Equal("Lait demi-écrémé", found.Label);
        Assert.Equal(13000, found.PriceMinor);
        Assert.False(found.Active);
    }

    [Fact]
    public void Two_products_cannot_share_a_sku_or_a_barcode_even_in_another_letter_case_but_many_may_have_none()
    {
        Add(NewProduct("a", "ABC", "111"));
        Assert.Throws<SqliteException>(() => Add(NewProduct("b", "abc", null)));
        Assert.Throws<SqliteException>(() => Add(NewProduct("c", null, "111")));

        Add(NewProduct("d"));
        Add(NewProduct("e")); // no codes at all: fine
    }

    [Fact]
    public void The_ledger_refuses_to_be_edited_or_deleted()
    {
        var product = NewProduct();
        Add(product);
        Move(product.Id, StockMovementKind.Receipt, 5000);

        foreach (var sql in new[] { "UPDATE stock_movement SET signed_qty_scaled=9", "DELETE FROM stock_movement" })
        {
            using var connection = _h.Database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            var error = Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
            Assert.Contains("append-only", error.Message);
        }

        Assert.Equal(1, _h.Count("stock_movement"));
    }

    [Fact]
    public void A_zero_movement_is_refused_by_the_database_itself()
    {
        var product = NewProduct();
        Add(product);
        Assert.Throws<SqliteException>(() => Move(product.Id, StockMovementKind.Adjustment, 0, "x"));
    }

    [Fact]
    public void The_balance_always_equals_the_sum_of_the_ledger_after_many_random_movements()
    {
        var items = Enumerable.Range(0, 4).Select(i => NewProduct("p" + i)).ToList();
        items.ForEach(Add);
        var random = new Random(42);
        for (var i = 0; i < 150; i++)
        {
            var item = items[random.Next(items.Count)];
            var qty = random.Next(1, 20_000);
            if (random.Next(3) == 0)
            {
                Move(item.Id, StockMovementKind.Adjustment, -qty, "test");
            }
            else
            {
                Move(item.Id, StockMovementKind.Receipt, qty);
            }
        }

        using var connection = _h.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*) FROM stock_balance b WHERE b.quantity_scaled <> (SELECT SUM(m.signed_qty_scaled) FROM stock_movement m WHERE m.item_id=b.item_id AND m.location_id=b.location_id AND m.condition=b.condition)";
        Assert.Equal(0L, command.ExecuteScalar());
        Assert.Equal(150, _h.Count("stock_movement"));
        Assert.Equal(4, _h.Count("stock_balance"));
    }

    [Fact]
    public void A_rolled_back_transaction_leaves_neither_a_movement_nor_a_balance()
    {
        var product = NewProduct();
        Add(product);
        using (var unit = new UnitOfWork(_h.Database))
        {
            var location = _stock.EnsureDefaultLocation(unit, _h.ShopId);
            _stock.Post(unit, _h.ShopId, product.Id, location, _h.OwnerId, StockMovementKind.Receipt, 5000, null, Guid.NewGuid(), _h.Clock.UtcNow);
            // no Commit: disposed means rolled back
        }

        Assert.Equal(0, _h.Count("stock_movement"));
        Assert.Equal(0, _h.Count("stock_balance"));
    }

    [Fact]
    public void The_default_location_is_created_once_and_reused()
    {
        Guid first;
        using (var unit = new UnitOfWork(_h.Database))
        {
            first = _stock.EnsureDefaultLocation(unit, _h.ShopId);
            Assert.Equal(first, _stock.EnsureDefaultLocation(unit, _h.ShopId));
            unit.Commit();
        }

        using (var again = new UnitOfWork(_h.Database))
        {
            Assert.Equal(first, _stock.EnsureDefaultLocation(again, _h.ShopId));
        }

        Assert.Equal(1, _h.Count("stock_location"));
    }

    [Fact]
    public void The_list_shows_stock_on_hand_and_services_show_zero()
    {
        var milk = NewProduct("Lait");
        var service = NewProduct("Livraison", tracked: false);
        Add(milk);
        Add(service);
        Move(milk.Id, StockMovementKind.Receipt, 10_000);
        Move(milk.Id, StockMovementKind.Adjustment, -2_500, "casse");

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        var list = _catalog.Page(unit, "", 0, 100, out _);

        Assert.Equal(new[] { "Lait", "Livraison" }, list.Select(p => p.Label).ToArray());
        Assert.Equal(7_500, list[0].OnHandScaled);
        Assert.Equal(0, list[1].OnHandScaled);
        Assert.True(_stock.HasMovements(unit, milk.Id));
        Assert.False(_stock.HasMovements(unit, service.Id));
    }

    [Fact]
    public void Migration_004_applies_on_top_of_existing_data()
    {
        // The harness already ran every migration over a database that held a shop and a user; the new tables exist and the old data survived.
        Assert.Equal(1, _h.Count("shop"));
        Assert.Equal(1, _h.Count("app_user WHERE role='Owner'"));
        Assert.True(_h.Database.SchemaVersion() >= 4);
    }

    [Fact]
    public void Page_returns_the_matching_rows_in_name_order_with_the_total_ignoring_case_and_accents()
    {
        foreach (var label in new[] { "Épicerie fine", "Café noir", "Cafetière", "Thé vert", "Sucre" })
        {
            Add(NewProduct(label, sku: "S-" + label, barcode: "BC-" + label));
        }

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        var all = _catalog.Page(unit, null, 0, 100, out var allTotal);
        Assert.Equal(5, allTotal);
        Assert.Equal(5, all.Count);

        var cafe = _catalog.Page(unit, "CAFE", 0, 100, out var cafeTotal);
        Assert.Equal(2, cafeTotal);
        Assert.Equal(new[] { "Cafetière", "Café noir" }, cafe.Select(p => p.Label).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Single(_catalog.Page(unit, "epicerie", 0, 100, out _));
        Assert.Empty(_catalog.Page(unit, "zzz", 0, 100, out var none));
        Assert.Equal(0, none);
    }

    [Fact]
    public void Page_cuts_the_list_with_limit_and_offset_and_still_reports_the_full_total()
    {
        for (var i = 0; i < 25; i++)
        {
            Add(NewProduct("Produit " + i.ToString("D2")));
        }

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        var first = _catalog.Page(unit, "", 0, 10, out var total);
        var third = _catalog.Page(unit, "", 20, 10, out var totalThird);

        Assert.Equal(25, total);
        Assert.Equal(25, totalThird);
        Assert.Equal(10, first.Count);
        Assert.Equal("Produit 00", first[0].Label);
        Assert.Equal(5, third.Count);
        Assert.Equal("Produit 24", third[4].Label);
        Assert.Empty(_catalog.Page(unit, "", 100, 10, out _));
    }

    [Fact]
    public void Page_matches_the_sku_and_barcode_and_FindWithStock_returns_one_row_with_its_stock()
    {
        var milk = NewProduct("Lait", "LAIT-1", "6130000000011");
        Add(milk);
        Add(NewProduct("Pain", "PAIN", null));
        Move(milk.Id, StockMovementKind.Receipt, 4_000);

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        Assert.Equal("Lait", Assert.Single(_catalog.Page(unit, "6130", 0, 100, out _)).Label);
        Assert.Equal("Pain", Assert.Single(_catalog.Page(unit, "pain", 0, 100, out _)).Label);
        Assert.Equal(4_000, _catalog.FindWithStock(unit, milk.Id).OnHandScaled);
        Assert.Null(_catalog.FindWithStock(unit, Guid.NewGuid()));
    }

    [Fact]
    public void The_lookups_are_scoped_to_the_shop_and_ignore_products_without_a_code()
    {
        Add(NewProduct("Sans code"));
        Add(NewProduct("Avec", "ABC", "123"));

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        Assert.NotNull(_catalog.FindBySku(unit, _h.ShopId, "abc"));
        Assert.Null(_catalog.FindBySku(unit, Guid.NewGuid(), "abc"));
        Assert.Null(_catalog.FindByBarcode(unit, Guid.NewGuid(), "123"));
    }

    [Fact]
    public void E_perf_the_lookups_use_an_index_instead_of_reading_the_whole_table()
    {
        using var connection = _h.Database.Open();
        foreach (var sql in new[]
        {
            "SELECT * FROM catalog_item WHERE shop_id=@s AND sku IS NOT NULL AND lower(sku)=lower(@c)",
            "SELECT * FROM catalog_item WHERE shop_id=@s AND barcode IS NOT NULL AND lower(barcode)=lower(@c)",
            "SELECT * FROM customer WHERE shop_id=@s AND lower(customer_code)=lower(@c)",
        })
        {
            using var command = connection.CreateCommand();
            command.CommandText = "EXPLAIN QUERY PLAN " + sql;
            command.Parameters.AddWithValue("@s", "x");
            command.Parameters.AddWithValue("@c", "y");
            using var reader = command.ExecuteReader();
            var plan = string.Empty;
            while (reader.Read())
            {
                plan += reader.GetString(3) + "; ";
            }

            Assert.Contains("USING INDEX", plan.ToUpperInvariant());
            Assert.DoesNotContain("SCAN catalog_item", plan);
            Assert.DoesNotContain("SCAN customer", plan);
        }
    }
}
