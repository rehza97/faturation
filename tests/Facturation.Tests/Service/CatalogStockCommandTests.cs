using System;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

public class CatalogStockCommandTests
{
    private readonly SecurityHarness _h = new();

    private static string Product(string label = "Lait", string sku = null, string barcode = null, long price = 12000, long tax = 1900, bool tracked = true, bool active = true, string id = null) =>
        WireJson.Write(new SaveCatalogItemPayload { Id = id, Label = label, Sku = sku, Barcode = barcode, PriceMinor = price, TaxRateScaled = tax, StockTracked = tracked, Active = active });

    private static string Entry(string itemId, long qty, string note = null) => WireJson.Write(new StockEntryPayload { ItemId = itemId, QuantityScaled = qty, Note = note });

    private CommandOutcome Save(string payload, ActorContext actor = null) => _h.Run(actor ?? _h.Owner, SaveCatalogItemHandler.CommandName, payload);

    private string AddProduct(string label = "Lait", bool tracked = true, string sku = null, string barcode = null)
    {
        var outcome = Save(Product(label, sku, barcode, tracked: tracked));
        Assert.True(outcome.Succeeded, outcome.ErrorCode);
        return outcome.ResultRef;
    }

    private long OnHand(string itemId) => Convert.ToInt64(_h.Scalar("SELECT IFNULL(SUM(quantity_scaled),0) FROM stock_balance WHERE item_id='" + itemId + "'"));

    private ActorContext Manager() => new(_h.AddUser("manon", Role.Manager, "manager-pass-1"), Role.Manager);

    private ActorContext Cashier() => new(_h.AddUser("amine", Role.Cashier, "4829"), Role.Cashier);

    [Fact]
    public void Creating_a_product_saves_every_field_and_returns_its_id()
    {
        var id = AddProduct("Lait 1L", sku: "LAIT-1", barcode: "6130000000011");
        Assert.Equal(1, _h.Count("catalog_item WHERE id='" + id + "' AND label='Lait 1L' AND sku='LAIT-1' AND price_minor=12000 AND tax_rate_scaled=1900 AND stock_tracked=1 AND active=1"));
    }

    [Fact]
    public void Updating_changes_the_same_product_and_can_switch_it_off()
    {
        var id = AddProduct();
        var changed = Save(Product("Lait demi", price: 13000, tax: 900, active: false, id: id));

        Assert.True(changed.Succeeded);
        Assert.Equal(id, changed.ResultRef);
        Assert.Equal(1, _h.Count("catalog_item"));
        Assert.Equal(1, _h.Count("catalog_item WHERE label='Lait demi' AND price_minor=13000 AND tax_rate_scaled=900 AND active=0"));
    }

    [Theory]
    [InlineData("", "invalid_label")]
    [InlineData("x", "invalid_price")]
    public void Invalid_fields_are_refused_with_the_rule_code_and_nothing_is_saved(string label, string expected)
    {
        var outcome = Save(Product(label, price: expected == "invalid_price" ? -5 : 100));
        Assert.Equal(expected, outcome.ErrorCode);
        Assert.Equal(0, _h.Count("catalog_item"));
    }

    [Fact]
    public void A_tax_rate_above_one_hundred_percent_is_refused()
    {
        Assert.Equal("invalid_tax_rate", Save(Product(tax: 10_001)).ErrorCode);
    }

    [Fact]
    public void Updating_an_unknown_product_is_refused()
    {
        Assert.Equal(SaveCatalogItemHandler.ProductNotFound, Save(Product(id: Guid.NewGuid().ToString())).ErrorCode);
        Assert.Equal(SaveCatalogItemHandler.ProductNotFound, Save(Product(id: "not-a-guid")).ErrorCode);
    }

    [Fact]
    public void A_sku_or_barcode_already_used_by_another_product_is_refused_but_the_product_may_keep_its_own()
    {
        var id = AddProduct("a", sku: "ABC", barcode: "111");

        Assert.Equal(SaveCatalogItemHandler.SkuTaken, Save(Product("b", sku: "abc")).ErrorCode);
        Assert.Equal(SaveCatalogItemHandler.BarcodeTaken, Save(Product("b", barcode: "111")).ErrorCode);
        Assert.True(Save(Product("a renamed", sku: "ABC", barcode: "111", id: id)).Succeeded);
        Assert.Equal(1, _h.Count("catalog_item"));
    }

    [Fact]
    public void Receiving_stock_adds_exactly_including_fractions()
    {
        var id = AddProduct();
        Assert.Equal("2500", _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 2500, "bon 12")).ResultRef);
        Assert.Equal("2625", _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 125)).ResultRef); // E14: 2,5 + 0,125
        Assert.Equal(2625, OnHand(id));
        Assert.Equal(1, _h.Count("stock_movement WHERE reason='bon 12' AND kind='Receipt'"));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1000L)]
    [InlineData(StockRules.MaxMovementScaled + 1)]
    public void A_receipt_with_a_bad_quantity_is_refused(long quantity)
    {
        var id = AddProduct();
        Assert.Equal(StockRules.InvalidQuantity, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, quantity)).ErrorCode);
        Assert.Equal(0, _h.Count("stock_movement"));
    }

    [Fact]
    public void A_correction_needs_a_reason_and_may_take_stock_below_zero_by_the_owners_choice()
    {
        var id = AddProduct();
        _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 10_000));

        Assert.Equal(StockRules.ReasonRequired, _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, -5000)).ErrorCode);
        Assert.Equal("5000", _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, -5000, "casse")).ResultRef);
        Assert.Equal("-15000", _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, -20_000, "inventaire faux")).ResultRef);
        Assert.Equal(-15000, OnHand(id));
    }

    [Fact]
    public void When_the_policy_forbids_negative_stock_the_correction_is_refused_and_nothing_changes()
    {
        _h.StockSettings.AllowNegativeStock = false;
        var id = AddProduct();
        _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 3000));

        Assert.Equal(StockRules.StockWouldGoNegative, _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, -5000, "x")).ErrorCode);
        Assert.Equal(3000, OnHand(id));
        Assert.Equal(1, _h.Count("stock_movement"));
    }

    [Fact]
    public void A_zero_correction_is_refused()
    {
        var id = AddProduct();
        Assert.Equal(StockRules.InvalidQuantity, _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, 0, "x")).ErrorCode);
    }

    [Fact]
    public void E15_stock_that_would_overflow_is_refused()
    {
        var id = AddProduct();
        // Put the stock right at the limit directly (1000 real commands would only make the test slow).
        using (var unit = new Facturation.Data.Unit.UnitOfWork(_h.Database))
        {
            var stock = new Facturation.Data.Repositories.StockRepository();
            var location = stock.EnsureDefaultLocation(unit, _h.ShopId);
            stock.Post(unit, _h.ShopId, Guid.Parse(id), location, _h.OwnerId, StockMovementKind.Receipt, StockRules.MaxBalanceScaled, null, Guid.NewGuid(), _h.Clock.UtcNow);
            unit.Commit();
        }

        Assert.Equal(StockRules.MaxBalanceScaled, OnHand(id));
        Assert.Equal(StockRules.QuantityOverflow, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 1)).ErrorCode);
        Assert.Equal(StockRules.MaxBalanceScaled, OnHand(id));
    }

    [Fact]
    public void A_service_has_no_stock_and_an_unknown_or_switched_off_product_takes_none()
    {
        var service = AddProduct("Livraison", tracked: false);
        var off = Save(Product("Vieux", active: false)).ResultRef;

        Assert.Equal(StockRules.ItemNotTracked, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(service, 1000)).ErrorCode);
        Assert.Equal(StockPoster.ProductInactive, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(off, 1000)).ErrorCode);
        Assert.Equal(StockPoster.ProductNotFound, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(Guid.NewGuid().ToString(), 1000)).ErrorCode);
        Assert.Equal(StockPoster.ProductNotFound, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry("junk", 1000)).ErrorCode);
        Assert.Equal(0, _h.Count("stock_movement"));
    }

    [Fact]
    public void Counted_or_service_cannot_be_flipped_once_the_product_has_stock_history()
    {
        var id = AddProduct();
        Assert.True(Save(Product(tracked: false, id: id)).Succeeded, "no movements yet: allowed");
        Assert.True(Save(Product(tracked: true, id: id)).Succeeded);
        _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 1000));

        Assert.Equal(SaveCatalogItemHandler.TrackingLocked, Save(Product(tracked: false, id: id)).ErrorCode);
        Assert.True(Save(Product("renamed", tracked: true, id: id)).Succeeded, "other changes stay allowed");
    }

    [Fact]
    public void E122_the_same_command_id_twice_changes_stock_once()
    {
        var id = AddProduct();
        var commandId = Guid.NewGuid();

        var first = _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 4000), id: commandId);
        var second = _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 4000), id: commandId);

        Assert.True(first.Succeeded);
        Assert.True(second.IsReplay);
        Assert.Equal(first.ResultRef, second.ResultRef);
        Assert.Equal(4000, OnHand(id));
        Assert.Equal(1, _h.Count("stock_movement"));
        Assert.Equal(CommandErrors.CommandIdReused, _h.Run(_h.Owner, ReceiveStockHandler.CommandName, Entry(id, 9000), id: commandId).ErrorCode);
    }

    [Fact]
    public void A_cashier_cannot_save_receive_or_correct_and_each_refusal_is_audited_while_a_manager_can()
    {
        var id = AddProduct();
        var cashier = Cashier();

        Assert.Equal(CommandErrors.PermissionDenied, Save(Product("x"), cashier).ErrorCode);
        Assert.Equal(CommandErrors.PermissionDenied, _h.Run(cashier, ReceiveStockHandler.CommandName, Entry(id, 1000)).ErrorCode);
        Assert.Equal(CommandErrors.PermissionDenied, _h.Run(cashier, AdjustStockHandler.CommandName, Entry(id, -1000, "x")).ErrorCode);
        Assert.Equal(3, _h.Count("audit_event WHERE outcome='rejected' AND actor_id='" + cashier.Id + "'"));
        Assert.Equal(0, _h.Count("stock_movement"));

        var manager = Manager();
        Assert.True(Save(Product("par manager"), manager).Succeeded);
        Assert.True(_h.Run(manager, ReceiveStockHandler.CommandName, Entry(id, 1000)).Succeeded);
        Assert.True(_h.Run(manager, AdjustStockHandler.CommandName, Entry(id, -500, "casse")).Succeeded);
    }

    [Fact]
    public void Broken_payloads_are_refused_without_an_error_report()
    {
        foreach (var name in new[] { SaveCatalogItemHandler.CommandName, ReceiveStockHandler.CommandName, AdjustStockHandler.CommandName })
        {
            foreach (var payload in new[] { "not json", "[]", "{}", "{\"label\":5}", "{\"itemId\":\"x\",\"quantityScaled\":\"1\"}" })
            {
                Assert.Equal(CommandPayload.Invalid, _h.Run(_h.Owner, name, payload).ErrorCode);
            }
        }

        Assert.Empty(System.IO.Directory.Exists(_h.ReportFolder) ? System.IO.Directory.GetFiles(_h.ReportFolder) : new string[0]);
    }

    [Fact]
    public void The_audit_trail_names_the_commands_but_never_the_content()
    {
        var id = AddProduct("Secret Label 123");
        _h.Run(_h.Owner, AdjustStockHandler.CommandName, Entry(id, -1000, "motif confidentiel"));

        var stored = _h.AllStoredText();
        Assert.Contains("AdjustStock", stored);
        Assert.DoesNotContain("Secret Label 123", stored);
        Assert.DoesNotContain("motif confidentiel", stored);
    }

    /// <summary>A handler that posts stock like the real one and then fails, to prove the pipeline undoes the movement AND the balance (test E42).</summary>
    private sealed class PostThenCrash : ICommandHandler
    {
        private readonly StockPoster _poster;

        public PostThenCrash(StockPoster poster) => _poster = poster;

        public string Name => "PostThenCrash";

        public HandlerResult Handle(Facturation.Data.Unit.UnitOfWork unit, CommandRequest request)
        {
            var payload = CommandPayload.Parse(request.Payload);
            _poster.Post(unit, request, payload.Id("itemId"), StockMovementKind.Receipt, 5000, null);
            throw new InvalidOperationException("power cut simulated after the stock rows were written");
        }
    }

    [Fact]
    public void E42_a_failure_after_the_stock_rows_are_written_leaves_no_movement_and_no_balance()
    {
        var id = AddProduct();
        var permissions = new Facturation.Core.Security.CommandPermissions().Allow("PostThenCrash", Role.Manager);
        var reporter = new Facturation.Platform.Reporting.ErrorReporter(new Facturation.Platform.Reporting.ReporterInfo("service", "1.0", "inst-0123456789", "Test"),
            new Facturation.Platform.Reporting.ReportQueue(_h.ReportFolder, _h.Clock), new Facturation.Platform.Reporting.BreadcrumbTrail(_h.Clock), new RecordingLog(), _h.Clock);
        var pipeline = new CommandPipeline(_h.Database, permissions, new ICommandHandler[] { new PostThenCrash(new StockPoster(_h.Clock, _h.StockSettings)) }, _h.Clock, reporter);

        var outcome = pipeline.Execute(new CommandRequest(Guid.NewGuid(), _h.ShopId, Guid.NewGuid(), _h.Owner, "PostThenCrash", Entry(id, 0)));

        Assert.Equal(CommandErrors.InternalError, outcome.ErrorCode);
        Assert.Equal(0, _h.Count("stock_movement"));
        Assert.Equal(0, _h.Count("stock_balance"));
    }
}
