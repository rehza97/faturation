using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

public class InvoiceCommandTests
{
    private readonly SecurityHarness _h = new();

    private string AddProduct(string label, long price, long tax = 1900, bool tracked = true, string sku = null)
    {
        var outcome = _h.Run(_h.Owner, SaveCatalogItemHandler.CommandName,
            WireJson.Write(new SaveCatalogItemPayload { Label = label, Sku = sku, PriceMinor = price, TaxRateScaled = tax, StockTracked = tracked, Active = true }));
        Assert.True(outcome.Succeeded, outcome.ErrorCode);
        return outcome.ResultRef;
    }

    private void Receive(string itemId, long qty) =>
        Assert.True(_h.Run(_h.Owner, ReceiveStockHandler.CommandName, WireJson.Write(new StockEntryPayload { ItemId = itemId, QuantityScaled = qty })).Succeeded);

    private string AddCustomer(string name = "Karim") =>
        _h.Run(_h.Owner, CreateCustomerHandler.CommandName, WireJson.Write(new CreateCustomerPayload { Name = name })).ResultRef;

    private void OpenSession(long floatMinor = 5000) =>
        Assert.True(_h.Run(_h.Owner, OpenCashSessionHandler.CommandName, WireJson.Write(new OpenCashSessionPayload { FloatMinor = floatMinor })).Succeeded);

    private static IssueInvoiceLine Line(string item, long qty, long price) => new() { ItemId = item, QuantityScaled = qty, UnitPriceMinor = price };

    private static IssueInvoicePayment Pay(string method, long amount) => new() { Method = method, AmountMinor = amount };

    private CommandOutcome Sell(string customer, IssueInvoiceLine[] lines, IssueInvoicePayment[] payments, ActorContext actor = null, Guid? id = null) =>
        _h.Run(actor ?? _h.Owner, IssueInvoiceHandler.CommandName,
            WireJson.Write(new IssueInvoicePayload { CustomerId = customer, Lines = lines.ToList(), Payments = payments.ToList() }), null, id);

    private long Count(string table) => _h.Count(table);

    private long OnHand(string itemId) => Convert.ToInt64(_h.Scalar("SELECT IFNULL(SUM(quantity_scaled),0) FROM stock_balance WHERE item_id='" + itemId + "'"));

    private long Balance(string customer) => Convert.ToInt64(_h.Scalar("SELECT IFNULL(SUM(signed_amount_minor),0) FROM customer_account_entry WHERE customer_id='" + customer + "'"));

    private string Everything() =>
        string.Join("|", new[] { "document", "document_line", "payment", "payment_allocation", "customer_account_entry", "cash_movement", "stock_movement WHERE kind='Sale'", "number_series WHERE kind='invoice'" }.Select(t => Count(t)));

    private const string NothingWritten = "0|0|0|0|0|0|0|0";

    private ActorContext Cashier() => new(_h.AddUser("amine", Role.Cashier, "4829"), Role.Cashier);

    [Fact]
    public void A_cash_sale_writes_the_invoice_lines_stock_payment_and_cash_movement_together()
    {
        var milk = AddProduct("Lait", 12_000, sku: "LAIT-1");
        var bread = AddProduct("Pain", 1_000, 900);
        Receive(milk, 10_000);
        OpenSession();

        var outcome = Sell(null, new[] { Line(milk, 2_000, 12_000), Line(bread, 3_000, 1_000) }, new[] { Pay("Cash", 27_000) });

        Assert.True(outcome.Succeeded, outcome.ErrorCode);
        var doc = outcome.ResultRef;
        Assert.Equal(1, Count("document WHERE id='" + doc + "' AND number_text='2026-000001' AND series_key='2026' AND number=1 AND total_minor=27000 AND customer_id IS NULL AND seller_name='Epicerie Test' AND business_date='2026-12-21'"));
        Assert.Equal(2, Count("document_line WHERE document_id='" + doc + "'"));
        Assert.Equal(1, Count("document_line WHERE document_id='" + doc + "' AND line_no=1 AND label='Lait' AND sku='LAIT-1' AND quantity_scaled=2000 AND unit_price_minor=12000 AND tax_rate_scaled=1900 AND total_minor=24000 AND tax_minor=3832"));
        Assert.Equal(8_000, OnHand(milk));
        Assert.Equal(1, Count("stock_movement WHERE document_id='" + doc + "' AND kind='Sale' AND signed_qty_scaled=-2000"));
        Assert.Equal(1, Count("payment WHERE method='Cash' AND amount_minor=27000"));
        Assert.Equal(1, Count("payment_allocation WHERE document_id='" + doc + "' AND amount_minor=27000"));
        Assert.Equal(1, Count("cash_movement WHERE signed_amount_minor=27000 AND kind='SaleCash'"));
        Assert.Equal(0, Count("customer_account_entry"));
    }

    [Fact]
    public void Numbers_are_continuous_and_a_refused_sale_does_not_use_one()
    {
        var item = AddProduct("Lait", 1_000);
        for (var i = 1; i <= 3; i++)
        {
            Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).Succeeded);
        }

        Assert.Equal("price_changed", Sell(null, new[] { Line(item, 1_000, 999) }, new[] { Pay("Card", 999) }).ErrorCode);
        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).Succeeded);

        Assert.Equal(4, Count("document WHERE series_key='2026' AND number_text IN ('2026-000001','2026-000002','2026-000003','2026-000004')"));
        Assert.Equal(5, Convert.ToInt32(_h.Scalar("SELECT next_number FROM number_series WHERE kind='invoice' AND series_key='2026'")));
    }

    [Fact]
    public void E22_a_new_year_starts_a_new_series_and_a_clock_that_went_back_a_year_is_refused()
    {
        var item = AddProduct("Lait", 1_000);
        _h.Clock.UtcNow = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).Succeeded);

        _h.Clock.UtcNow = new DateTimeOffset(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).Succeeded);
        Assert.Equal(1, Count("document WHERE number_text='2027-000001'"));

        _h.Clock.UtcNow = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var before = Everything();
        Assert.Equal("clock_rollback", Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal(before, Everything());
    }

    [Fact]
    public void E10_an_issued_invoice_does_not_change_when_the_product_or_customer_changes_later()
    {
        var item = AddProduct("Lait", 1_000);
        var customer = AddCustomer("Karim");
        var doc = Sell(customer, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ResultRef;

        _h.Run(_h.Owner, SaveCatalogItemHandler.CommandName, WireJson.Write(new SaveCatalogItemPayload { Id = item, Label = "Lait entier", PriceMinor = 2_000, TaxRateScaled = 900, StockTracked = true, Active = true }));
        _h.Run(_h.Owner, UpdateCustomerHandler.CommandName, WireJson.Write(new UpdateCustomerPayload { Id = customer, Name = "Karim Benali", Active = true }));

        Assert.Equal(1, Count("document_line WHERE document_id='" + doc + "' AND label='Lait' AND unit_price_minor=1000 AND tax_rate_scaled=1900"));
        Assert.Equal(1, Count("document WHERE id='" + doc + "' AND buyer_name='Karim' AND buyer_code='C-0001'"));
    }

    [Fact]
    public void Stock_is_taken_once_per_tracked_product_even_when_it_is_on_two_lines_and_services_take_none()
    {
        var milk = AddProduct("Lait", 1_000);
        var service = AddProduct("Livraison", 500, tracked: false);
        Receive(milk, 10_000);

        Assert.True(Sell(null, new[] { Line(milk, 1_000, 1_000), Line(service, 1_000, 500), Line(milk, 2_500, 1_000) }, new[] { Pay("Card", 4_000) }).Succeeded);

        Assert.Equal(6_500, OnHand(milk));
        Assert.Equal(1, Count("stock_movement WHERE kind='Sale' AND item_id='" + milk + "' AND signed_qty_scaled=-3500"));
        Assert.Equal(0, Count("stock_movement WHERE item_id='" + service + "'"));
    }

    [Fact]
    public void A_sale_may_take_stock_below_zero_because_the_owner_allows_it()
    {
        var item = AddProduct("Lait", 1_000);
        Receive(item, 1_000);

        Assert.True(Sell(null, new[] { Line(item, 3_000, 1_000) }, new[] { Pay("Card", 3_000) }).Succeeded);

        Assert.Equal(-2_000, OnHand(item));
    }

    [Fact]
    public void When_the_shop_forbids_negative_stock_the_sale_is_refused_and_nothing_is_written()
    {
        var item = AddProduct("Lait", 1_000);
        Receive(item, 1_000);
        _h.StockSettings.AllowNegativeStock = false;
        var before = Everything();

        Assert.Equal("stock_would_go_negative", Sell(null, new[] { Line(item, 3_000, 1_000) }, new[] { Pay("Card", 3_000) }).ErrorCode);

        Assert.Equal(before, Everything());
        Assert.Equal(1_000, OnHand(item));
    }

    [Fact]
    public void A_price_that_differs_from_the_catalogue_is_refused_with_nothing_written()
    {
        var item = AddProduct("Lait", 1_000);
        var before = Everything();

        Assert.Equal("price_changed", Sell(null, new[] { Line(item, 1_000, 900) }, new[] { Pay("Card", 900) }).ErrorCode);

        Assert.Equal(before, Everything());
        Assert.Equal(NothingWritten, before);
    }

    [Fact]
    public void E23_an_anonymous_sale_must_be_paid_in_full_but_a_named_customer_may_owe_the_rest()
    {
        var item = AddProduct("Lait", 10_000, 0);
        var customer = AddCustomer();

        Assert.Equal("unpaid_needs_customer", Sell(null, new[] { Line(item, 1_000, 10_000) }, new[] { Pay("Card", 4_000) }).ErrorCode);
        Assert.Equal("unpaid_needs_customer", Sell(null, new[] { Line(item, 1_000, 10_000) }, new IssueInvoicePayment[0]).ErrorCode);
        Assert.Equal(NothingWritten, Everything());

        var outcome = Sell(customer, new[] { Line(item, 1_000, 10_000) }, new[] { Pay("Card", 4_000) });
        Assert.True(outcome.Succeeded);
        Assert.Equal(6_000, Balance(customer));
        Assert.Equal(1, Count("customer_account_entry WHERE kind='Sale' AND signed_amount_minor=10000"));
        Assert.Equal(1, Count("customer_account_entry WHERE kind='Payment' AND signed_amount_minor=-4000"));
    }

    [Fact]
    public void A_fully_unpaid_sale_to_a_named_customer_adds_the_whole_total_to_their_account()
    {
        var item = AddProduct("Lait", 10_000, 0);
        var customer = AddCustomer();

        Assert.True(Sell(customer, new[] { Line(item, 1_000, 10_000) }, new IssueInvoicePayment[0]).Succeeded);

        Assert.Equal(10_000, Balance(customer));
        Assert.Equal(0, Count("payment"));
    }

    [Fact]
    public void A_fully_paid_sale_to_a_named_customer_leaves_their_balance_at_zero()
    {
        var item = AddProduct("Lait", 10_000, 0);
        var customer = AddCustomer();

        Assert.True(Sell(customer, new[] { Line(item, 1_000, 10_000) }, new[] { Pay("Card", 10_000) }).Succeeded);

        Assert.Equal(0, Balance(customer));
    }

    [Fact]
    public void A_missing_unknown_or_switched_off_customer_is_refused()
    {
        var item = AddProduct("Lait", 1_000);
        var customer = AddCustomer();
        _h.Run(_h.Owner, UpdateCustomerHandler.CommandName, WireJson.Write(new UpdateCustomerPayload { Id = customer, Name = "Karim", Active = false }));

        Assert.Equal("customer_inactive", Sell(customer, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal("customer_not_found", Sell(Guid.NewGuid().ToString(), new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal("invalid_payload", Sell("not-an-id", new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void Overpaying_an_unknown_method_and_bad_amounts_are_refused()
    {
        var item = AddProduct("Lait", 1_000);
        var line = new[] { Line(item, 1_000, 1_000) };

        Assert.Equal("overpaid", Sell(null, line, new[] { Pay("Card", 1_001) }).ErrorCode);
        Assert.Equal("invalid_payload", Sell(null, line, new[] { Pay("Bitcoin", 1_000) }).ErrorCode);
        Assert.Equal("payment_invalid", Sell(null, line, new[] { Pay("Card", 0) }).ErrorCode);
        Assert.Equal("payment_invalid", Sell(null, line, new[] { Pay("Card", -5), Pay("Card", 1_005) }).ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void E13_empty_zero_negative_and_huge_lines_are_refused()
    {
        var item = AddProduct("Lait", 1_000);

        Assert.Equal("invalid_lines", Sell(null, new IssueInvoiceLine[0], new IssueInvoicePayment[0]).ErrorCode);
        Assert.Equal("invalid_quantity", Sell(null, new[] { Line(item, 0, 1_000) }, new[] { Pay("Card", 1) }).ErrorCode);
        Assert.Equal("invalid_quantity", Sell(null, new[] { Line(item, -1_000, 1_000) }, new[] { Pay("Card", 1) }).ErrorCode);
        Assert.Equal("invalid_quantity", Sell(null, new[] { Line(item, long.MaxValue, 1_000) }, new[] { Pay("Card", 1) }).ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void E15_a_total_above_the_limit_is_refused()
    {
        var item = AddProduct("Or", 100_000_000_000, 0);

        Assert.Equal("total_overflow", Sell(AddCustomer(), new[] { Line(item, 2_000, 100_000_000_000) }, new IssueInvoicePayment[0]).ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void E14_fractional_quantities_and_mixed_tax_rates_are_exact()
    {
        var a = AddProduct("Fromage", 1_000, 1900);
        var b = AddProduct("Pain", 1_000, 900);
        var c = AddProduct("Eau", 1_000, 0);

        var doc = Sell(null, new[] { Line(a, 2_625, 1_000), Line(b, 333, 1_000), Line(c, 1_000, 1_000) }, new[] { Pay("Card", 2_625 + 333 + 1_000) }).ResultRef;

        Assert.Equal(1, Count("document WHERE id='" + doc + "' AND total_minor=3958 AND tax_minor=" + (419 + 27 + 0) + " AND subtotal_minor=" + (3958 - 446)));
    }

    [Fact]
    public void An_unknown_inactive_or_foreign_product_is_refused()
    {
        var item = AddProduct("Lait", 1_000);
        _h.Run(_h.Owner, SaveCatalogItemHandler.CommandName, WireJson.Write(new SaveCatalogItemPayload { Id = item, Label = "Lait", PriceMinor = 1_000, TaxRateScaled = 1900, StockTracked = true, Active = false }));

        Assert.Equal("product_inactive", Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal("product_not_found", Sell(null, new[] { Line(Guid.NewGuid().ToString(), 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void A_cash_payment_without_an_open_session_is_refused_and_nothing_at_all_is_written()
    {
        var item = AddProduct("Lait", 1_000);
        Receive(item, 5_000);
        var before = Everything();

        Assert.Equal("no_open_session", Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Cash", 1_000) }).ErrorCode);

        Assert.Equal(before, Everything());
        Assert.Equal(5_000, OnHand(item));
        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }).Succeeded);
    }

    [Fact]
    public void A_split_payment_writes_each_payment_and_only_the_cash_part_enters_the_drawer()
    {
        var item = AddProduct("Lait", 10_000, 0);
        OpenSession();

        Assert.True(Sell(null, new[] { Line(item, 1_000, 10_000) }, new[] { Pay("Cash", 3_000), Pay("Card", 5_000), Pay("Bank", 2_000) }).Succeeded);

        Assert.Equal(3, Count("payment"));
        Assert.Equal(3, Count("payment_allocation"));
        Assert.Equal(1, Count("cash_movement"));
        Assert.Equal(3_000, Convert.ToInt64(_h.Scalar("SELECT SUM(signed_amount_minor) FROM cash_movement")));
        Assert.Equal(1, Count("payment WHERE method='Cash' AND session_id IS NOT NULL"));
        Assert.Equal(2, Count("payment WHERE method<>'Cash' AND session_id IS NULL"));
    }

    [Fact]
    public void E16_E19_sending_the_same_command_twice_issues_one_invoice_with_the_same_answer()
    {
        var item = AddProduct("Lait", 1_000);
        Receive(item, 5_000);
        var id = Guid.NewGuid();
        var lines = new[] { Line(item, 1_000, 1_000) };
        var pay = new[] { Pay("Card", 1_000) };

        var first = Sell(null, lines, pay, null, id);
        var second = Sell(null, lines, pay, null, id);

        Assert.True(second.IsReplay);
        Assert.Equal(first.ResultRef, second.ResultRef);
        Assert.Equal(1, Count("document"));
        Assert.Equal(4_000, OnHand(item));
    }

    [Fact]
    public void E18_the_same_command_id_with_different_content_is_refused()
    {
        var item = AddProduct("Lait", 1_000);
        var id = Guid.NewGuid();
        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }, null, id).Succeeded);

        var other = Sell(null, new[] { Line(item, 2_000, 1_000) }, new[] { Pay("Card", 2_000) }, null, id);

        Assert.Equal(CommandErrors.CommandIdReused, other.ErrorCode);
        Assert.Equal(1, Count("document"));
    }

    [Fact]
    public void E17_many_sales_at_the_same_time_get_different_continuous_numbers()
    {
        var item = AddProduct("Lait", 1_000);
        var results = new List<CommandOutcome>();
        var gate = new object();
        var threads = Enumerable.Range(0, 8).Select(_ => new System.Threading.Thread(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                var outcome = Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) });
                lock (gate)
                {
                    results.Add(outcome);
                }
            }
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        Assert.All(results, r => Assert.True(r.Succeeded, r.ErrorCode));
        Assert.Equal(40, Count("document"));
        Assert.Equal(40, Convert.ToInt32(_h.Scalar("SELECT count(DISTINCT number) FROM document")));
        Assert.Equal(1, Convert.ToInt32(_h.Scalar("SELECT min(number) FROM document")));
        Assert.Equal(40, Convert.ToInt32(_h.Scalar("SELECT max(number) FROM document")));
    }

    [Fact]
    public void E42_a_failure_in_the_middle_of_a_sale_undoes_all_of_it()
    {
        var item = AddProduct("Lait", 1_000);
        Receive(item, 5_000);
        OpenSession();
        var before = Everything();
        using (var connection = _h.Database.Open())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TRIGGER sabotage BEFORE INSERT ON cash_movement BEGIN SELECT RAISE(ABORT,'disk broke'); END;";
            command.ExecuteNonQuery();
        }

        var outcome = Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Cash", 1_000) });

        Assert.False(outcome.Succeeded);
        Assert.Equal(before, Everything());
        Assert.Equal(5_000, OnHand(item));
        Assert.Equal(0, Count("command_receipt WHERE result_ref IS NOT NULL AND result_ref IN (SELECT id FROM document)"));
    }

    [Theory]
    [InlineData("UPDATE document SET total_minor=1")]
    [InlineData("DELETE FROM document")]
    [InlineData("UPDATE document_line SET label='x'")]
    [InlineData("DELETE FROM document_line")]
    [InlineData("UPDATE payment SET amount_minor=1")]
    [InlineData("DELETE FROM payment")]
    [InlineData("UPDATE payment_allocation SET amount_minor=1")]
    [InlineData("DELETE FROM payment_allocation")]
    [InlineData("UPDATE customer_account_entry SET signed_amount_minor=1")]
    [InlineData("DELETE FROM customer_account_entry")]
    [InlineData("UPDATE cash_movement SET signed_amount_minor=1")]
    [InlineData("DELETE FROM cash_movement")]
    [InlineData("UPDATE stock_movement SET signed_qty_scaled=1")]
    public void E20_the_database_itself_refuses_to_change_or_delete_what_was_recorded(string sql)
    {
        var item = AddProduct("Lait", 10_000, 0);
        var customer = AddCustomer();
        OpenSession();
        Assert.True(Sell(customer, new[] { Line(item, 1_000, 10_000) }, new[] { Pay("Cash", 4_000) }).Succeeded);

        using var connection = _h.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        var error = Assert.ThrowsAny<Exception>(() => command.ExecuteNonQuery());
        Assert.Contains("append-only", error.Message);
    }

    [Fact]
    public void A_cashier_may_sell_but_not_open_the_drawer_and_the_refusal_is_audited()
    {
        var item = AddProduct("Lait", 1_000);
        var cashier = Cashier();

        Assert.True(Sell(null, new[] { Line(item, 1_000, 1_000) }, new[] { Pay("Card", 1_000) }, cashier).Succeeded);
        Assert.Equal(CommandErrors.PermissionDenied, _h.Run(cashier, OpenCashSessionHandler.CommandName, WireJson.Write(new OpenCashSessionPayload { FloatMinor = 0 })).ErrorCode);

        Assert.Equal(1, _h.Count("audit_event WHERE outcome='rejected' AND action='OpenCashSession'"));
        Assert.Equal(0, Count("cash_session"));
        Assert.Equal(1, Count("document WHERE issuer_id='" + cashier.Id + "'"));
    }

    [Fact]
    public void Only_one_drawer_session_can_be_open_and_the_float_is_checked()
    {
        OpenSession(2_500);

        Assert.Equal("session_already_open", _h.Run(_h.Owner, OpenCashSessionHandler.CommandName, WireJson.Write(new OpenCashSessionPayload { FloatMinor = 100 })).ErrorCode);
        Assert.Equal(1, Count("cash_session WHERE opening_float_minor=2500 AND closed_at IS NULL"));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(1_000_000_001L)]
    public void A_negative_or_huge_float_is_refused(long amount)
    {
        Assert.Equal("invalid_float", _h.Run(_h.Owner, OpenCashSessionHandler.CommandName, WireJson.Write(new OpenCashSessionPayload { FloatMinor = amount })).ErrorCode);
        Assert.Equal("invalid_payload", _h.Run(_h.Owner, OpenCashSessionHandler.CommandName, "{}").ErrorCode);
        Assert.Equal(0, Count("cash_session"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"lines\":\"x\"}")]
    [InlineData("{\"lines\":[1]}")]
    [InlineData("{\"lines\":[{\"itemId\":\"x\",\"quantityScaled\":1,\"unitPriceMinor\":1}]}")]
    [InlineData("{\"lines\":[{\"itemId\":\"00000000-0000-0000-0000-000000000001\",\"quantityScaled\":1.5,\"unitPriceMinor\":1}]}")]
    [InlineData("{\"lines\":[],\"payments\":\"x\"}")]
    public void A_damaged_payload_is_a_refusal_not_a_crash(string payload)
    {
        var outcome = _h.Run(_h.Owner, IssueInvoiceHandler.CommandName, payload);
        Assert.False(outcome.Succeeded);
        Assert.NotEqual(CommandErrors.InternalError, outcome.ErrorCode);
        Assert.Equal(NothingWritten, Everything());
    }

    [Fact]
    public void The_audit_and_receipt_text_holds_no_customer_name_or_product_names()
    {
        var item = AddProduct("Produit-Secret-Zed", 1_000);
        var customer = AddCustomer("Client-Secret-Yan");
        Assert.True(Sell(customer, new[] { Line(item, 1_000, 1_000) }, new IssueInvoicePayment[0]).Succeeded);

        var text = _h.AllStoredText();
        Assert.DoesNotContain("Secret", text);
    }
}
