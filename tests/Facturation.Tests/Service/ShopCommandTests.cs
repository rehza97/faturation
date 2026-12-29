using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>What the shop commands do and refuse, on a real encrypted database (ADR 0019).</summary>
public sealed class ShopCommandTests : IDisposable
{
    private readonly ShopHarness _shop = new();

    public void Dispose() => _shop.Dispose();

    [Fact]
    public void A_sale_takes_the_stock_the_money_and_the_unpaid_part_goes_on_the_account()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var sale = _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 2_000, paid: 600_000), role: Role.Cashier));

        Assert.Equal("001/" + Year, sale.Number);
        Assert.Equal((8_000, -1_000_000), (_shop.Article(article).StockScaled, _shop.Party(client).BalanceMinor));
        var money = Assert.Single(_shop.Read().Money);
        Assert.Equal(("Sale", 600_000L, sale.Id, "userCashier"), (money.Kind, money.AmountMinor, money.DocumentId, money.UserName));
        Assert.Equal(500_000, sale.Lines[0].CostMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void An_amount_that_is_not_the_one_worked_out_is_refused()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var vat = ShopHarness.Doc("Sale", client, article, 1_000);
        vat.Document.VatMinor = 1;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", vat));

        var stamp = ShopHarness.Doc("Sale", client, article, 1_000);
        stamp.Document.StampMinor = 100;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", stamp));

        var invoice = ShopHarness.Doc("Sale", client, article, 1_000);
        invoice.WantsInvoice = true;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", invoice));

        var change = ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_001);
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", change));
    }

    [Fact]
    public void A_cash_invoice_adds_vat_and_stamp_duty_and_keeps_what_it_said()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var payload = ShopHarness.Doc("Sale", client, article, 1_000);
        payload.WantsInvoice = true;
        payload.Document.VatMinor = 152_000;
        payload.Document.StampMinor = 9_500;
        _shop.Do("RecordDocument", payload);

        var row = _shop.Read().Parties.Single();
        row.Name = "Nouveau nom";
        _shop.Do("SaveParties", new SavePartiesPayload { Items = { row } });
        var invoice = Assert.Single(_shop.Read().Invoices);
        Assert.Equal(("001/" + Year, "Client 1", 800_000L, 152_000L, 9_500L, 961_500L), (invoice.Number, invoice.BuyerName, invoice.NetMinor, invoice.VatMinor, invoice.StampMinor, invoice.TotalMinor));
        Assert.Equal(-961_500, _shop.Party(client).BalanceMinor);
    }

    [Fact]
    public void Several_notes_become_one_invoice_and_its_number_is_never_used_again()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var notes = Enumerable.Range(0, 2).Select(_ => _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000))).ToList();
        var invoice = _shop.Do("MakeInvoice", new RowsPayload { Ids = notes });

        Assert.Equal(-(1_600_000 + 304_000 + 19_000), _shop.Party(client).BalanceMinor);
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("MakeInvoice", new RowsPayload { Ids = notes }));
        Assert.Equal(ShopErrors.Invoiced, _shop.Refuse("CancelDocument", new RowPayload { Id = notes[0] }));

        _shop.Do("CancelInvoice", new RowPayload { Id = invoice });
        Assert.Equal((0L, 10_000L), (_shop.Party(client).BalanceMinor, _shop.Article(article).StockScaled));
        Assert.All(_shop.Read().Documents, d => Assert.True(d.Cancelled));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("CancelInvoice", new RowPayload { Id = invoice }));

        var next = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000));
        _shop.Do("MakeInvoice", new RowsPayload { Ids = { next } });
        Assert.Equal("002/" + Year, _shop.Document(next).InvoiceNumber);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void An_invoice_needs_every_tax_number_and_may_be_too_large_for_cash()
    {
        var article = _shop.AddArticle();
        var client = _shop.AddParty(hasTaxNumbers: false);
        var note = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000));
        Assert.Equal(ShopErrors.TaxNumbersMissing, _shop.Refuse("MakeInvoice", new RowsPayload { Ids = { note } }));
        Assert.Equal(ShopErrors.TaxNumbersMissing, _shop.Refuse("MakeInvoice", new RowsPayload { Ids = { _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000)) } }));

        _shop.Set("CashInvoiceMax", "9000");
        var other = _shop.AddParty("Client 2");
        var large = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", other, article, 1_000));
        Assert.Equal(ShopErrors.TooMuchCash, _shop.Refuse("MakeInvoice", new RowsPayload { Ids = { large } }));
    }

    [Fact]
    public void The_credit_rules_of_the_settings_are_kept()
    {
        var article = _shop.AddArticle();
        var sale = ShopHarness.Doc("Sale", null, article, 1_000);
        Assert.Equal(ShopErrors.UnpaidNeedsClient, _shop.Refuse("RecordDocument", sale));

        var client = _shop.AddParty(limit: 700_000);
        sale.Document.PartyId = client;
        _shop.Set("CreditLimitBlock", "1");
        Assert.Equal(ShopErrors.CreditLimit, _shop.Refuse("RecordDocument", sale));
        _shop.Set("Credit", "0");
        Assert.Equal(ShopErrors.CreditRefused, _shop.Refuse("RecordDocument", sale));

        _shop.Set("CreditLimitBlock", "0");
        _shop.Set("Credit", "2");
        Assert.Equal(ShopErrors.CreditCode, _shop.Refuse("RecordDocument", sale, "7788"));
        _shop.Do("SaveParties", new SavePartiesPayload { Items = { _shop.Party(client) }, HasNewCreditCode = true }, "7788");
        Assert.True(_shop.Party(client).HasCreditCode);
        Assert.Equal(ShopErrors.CreditCode, _shop.Refuse("RecordDocument", sale, "1111"));
        _shop.Do("RecordDocument", sale, "7788");
        Assert.DoesNotContain("7788", _shop.Security.AllStoredText());
        Assert.NotEqual("7788", _shop.Security.Scalar("SELECT credit_code_hash FROM party WHERE credit_code_hash IS NOT NULL"));
    }

    [Fact]
    public void The_stock_can_be_protected_and_goods_can_be_handed_over_later()
    {
        var (article, client) = (_shop.AddArticle(stock: 3_000), _shop.AddParty());
        _shop.Set("BlockStock", "1");
        var sale = ShopHarness.Doc("Sale", client, article, 2_000);
        sale.Document.Lines.Add(new LineRow { ArticleId = article, QuantityScaled = 2_000, PriceMinor = 800_000 });
        Assert.Equal(ShopErrors.NotEnoughStock, _shop.Refuse("RecordDocument", sale));

        sale.Document.Lines[1].Delivered = false;
        var saved = _shop.Document(_shop.Do("RecordDocument", sale));
        Assert.Equal(1_000, _shop.Article(article).StockScaled);
        Assert.Equal(ShopErrors.NotEnoughStock, _shop.Refuse("DeliverLine", new RowPayload { Id = saved.Lines[1].Id }));

        _shop.Set("BlockStock", "0");
        _shop.Do("DeliverLine", new RowPayload { Id = saved.Lines[1].Id }, role: Role.Cashier);
        Assert.Equal(-1_000, _shop.Article(article).StockScaled);
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("DeliverLine", new RowPayload { Id = saved.Lines[1].Id }));
        _shop.Do("CancelDocument", new RowPayload { Id = saved.Id });
        Assert.Equal(3_000, _shop.Article(article).StockScaled);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void No_more_comes_back_than_was_sold_and_then_the_sale_cannot_be_cancelled()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var sale = _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 3_000)));
        _shop.Do("RecordDocument", ShopHarness.Doc("CustomerReturn", client, article, 2_000, source: sale.Number));
        Assert.Equal((9_000L, -800_000L), (_shop.Article(article).StockScaled, _shop.Party(client).BalanceMinor));
        Assert.Equal(ShopErrors.TooManyReturned, _shop.Refuse("RecordDocument", ShopHarness.Doc("CustomerReturn", client, article, 2_000, source: sale.Number)));
        Assert.Equal(ShopErrors.HasReturns, _shop.Refuse("CancelDocument", new RowPayload { Id = sale.Id }));

        var refund = ShopHarness.Doc("CustomerReturn", null, article, 1_000);
        Assert.Equal(ShopErrors.UnpaidNeedsClient, _shop.Refuse("RecordDocument", refund));
        refund.Document.Refunded = true;
        _shop.Do("RecordDocument", refund);
        Assert.Equal(-800_000, _shop.Read().Money.Single(m => m.Kind == "ClientRefund").AmountMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void Goods_without_an_old_note_can_come_back_at_a_price_that_holds_the_vat()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var back = ShopHarness.Doc("CustomerReturn", client, article, 1_000);
        back.Document.IsTaxIncluded = true;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", back)); // the VAT inside must be named

        back.Document.VatMinor = 127_731; // 8 000.00 at 19 %
        _shop.Do("RecordDocument", back);
        Assert.Equal(800_000, _shop.Party(client).BalanceMinor);
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_purchase_moves_the_average_cost_the_debt_and_the_bank_and_can_be_cancelled()
    {
        var (article, supplier) = (_shop.AddArticle(stock: 10_000), _shop.AddParty("F", true));
        var account = _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = "1" });
        var payload = ShopHarness.Doc("Purchase", supplier, article, 10_000, price: 900_000, cost: 600_000, paid: 1_000_000, number: "BR/1");
        (payload.Document.Mode, payload.Document.AccountId) = (2, account);
        var purchase = _shop.Do("RecordDocument", payload);

        var after = _shop.Article(article);
        Assert.Equal((20_000L, 550_000L, 600_000L, 900_000L), (after.StockScaled, after.CostMinor, after.LastCostMinor, after.PriceMinor));
        Assert.Equal(5_000_000, _shop.Party(supplier).BalanceMinor);
        Assert.Equal(-1_000_000, Assert.Single(_shop.Read().BankLines).AmountMinor);
        Assert.Equal(ShopErrors.Taken, _shop.Refuse("RecordDocument", payload));
        Assert.Equal(ShopErrors.InUse, _shop.Refuse("RemoveAccount", new RowPayload { Id = account }));

        _shop.Do("CancelDocument", new RowPayload { Id = purchase });
        Assert.Equal((10_000L, 0L, true), (_shop.Article(article).StockScaled, _shop.Party(supplier).BalanceMinor, _shop.Read().BankLines[0].Cancelled));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void Goods_go_back_to_a_supplier_only_from_a_purchase()
    {
        var (article, supplier) = (_shop.AddArticle(stock: 0), _shop.AddParty("F", true));
        _shop.Do("RecordDocument", ShopHarness.Doc("Purchase", supplier, article, 5_000, number: "BR/1"));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", ShopHarness.Doc("SupplierReturn", supplier, article, 1_000)));
        _shop.Do("RecordDocument", ShopHarness.Doc("SupplierReturn", supplier, article, 2_000, source: "BR/1"));
        Assert.Equal((3_000L, 1_500_000L), (_shop.Article(article).StockScaled, _shop.Party(supplier).BalanceMinor));
        Assert.Equal(ShopErrors.TooManyReturned, _shop.Refuse("RecordDocument", ShopHarness.Doc("SupplierReturn", supplier, article, 4_000, source: "BR/1")));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_quote_moves_nothing_and_keeps_its_number_when_changed()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var quote = _shop.Do("RecordDocument", ShopHarness.Doc("Quote", client, article, 1_000), role: Role.Cashier);
        var changed = ShopHarness.Doc("Quote", client, article, 4_000);
        changed.Document.Id = quote;
        _shop.Do("RecordDocument", changed);

        var saved = Assert.Single(_shop.Read().Documents);
        Assert.Equal(("FP/1", 4_000L), (saved.Number, Assert.Single(saved.Lines).QuantityScaled));
        Assert.Equal((10_000L, 0L), (_shop.Article(article).StockScaled, _shop.Party(client).BalanceMinor));
        _shop.Do("CancelDocument", new RowPayload { Id = quote });
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("RecordDocument", changed));
    }

    [Fact]
    public void A_payment_goes_on_the_account_and_can_be_cancelled_once()
    {
        var client = _shop.AddParty(opening: -500_000);
        var payment = _shop.Do("RecordPayment", new RecordPaymentPayload { PartyId = client, AmountMinor = 500_000, Date = "2026-12-25T10:00:00.000" }, role: Role.Cashier);
        Assert.Equal((0L, "VR/1"), (_shop.Party(client).BalanceMinor, _shop.Read().Money[0].Number));
        _shop.Do("CancelPayment", new RowPayload { Id = payment });
        Assert.Equal(-500_000, _shop.Party(client).BalanceMinor);
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("CancelPayment", new RowPayload { Id = payment }));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordPayment", new RecordPaymentPayload { PartyId = client, AmountMinor = -1, Date = "2026-12-25" }));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void The_safe_the_expenses_and_the_bank_follow_the_money_that_is_there()
    {
        Assert.Equal(ShopErrors.NotEnoughCash, _shop.Refuse("MoveSafe", new MoveSafePayload { AmountMinor = -1 }));
        _shop.Do("MoveSafe", new MoveSafePayload { AmountMinor = 10_000 });
        var expense = _shop.Do("SaveExpense", new ExpenseRow { Date = "2026-12-25", Type = "Loyer", AmountMinor = 4_000 });
        _shop.Do("SaveExpense", new ExpenseRow { Id = expense, Date = "2026-12-25", Type = "Loyer", AmountMinor = 5_000 });
        Assert.Equal(5_000, _shop.Read().Money.Where(m => !m.Cancelled).Sum(m => m.AmountMinor));
        _shop.Do("RemoveExpense", new RowPayload { Id = expense });
        Assert.Equal(10_000, _shop.Read().Money.Where(m => !m.Cancelled).Sum(m => m.AmountMinor));

        var accounts = new[] { "1", "2" }.Select(n => _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = n })).ToList();
        _shop.Set("BankBlock", "1");
        Assert.Equal(ShopErrors.NotEnoughInBank, _shop.Refuse("MoveBank", new MoveBankPayload { AccountId = accounts[0], AmountMinor = -1, Date = "2026-12-25" }));
        _shop.Do("MoveBank", new MoveBankPayload { AccountId = accounts[0], AmountMinor = 700, Date = "2026-12-25" });
        _shop.Do("MoveBank", new MoveBankPayload { AccountId = accounts[0], TargetId = accounts[1], AmountMinor = -300, Date = "2026-12-25" });
        Assert.Equal(new long[] { 400, 300 }, accounts.Select(a => _shop.Read().BankLines.Where(l => l.AccountId == a).Sum(l => l.AmountMinor)));
    }

    [Fact]
    public void Cancelling_a_move_between_two_accounts_cancels_both_sides()
    {
        var accounts = new[] { "1", "2" }.Select(n => _shop.Do("SaveAccount", new BankAccountRow { Bank = "B", Number = n })).ToList();
        _shop.Do("MoveBank", new MoveBankPayload { AccountId = accounts[0], AmountMinor = 700, Date = "2026-12-25" });
        long[] Balances() => accounts.Select(a => _shop.Read().BankLines.Where(l => l.AccountId == a && !l.Cancelled).Sum(l => l.AmountMinor)).ToArray();
        for (var side = 0; side < 2; side++)
        {
            _shop.Do("MoveBank", new MoveBankPayload { AccountId = accounts[0], TargetId = accounts[1], AmountMinor = -300, Date = "2026-12-25" });
            _shop.Do("CancelBankLine", new RowPayload { Id = _shop.Read().BankLines.Single(l => l.AccountId == accounts[side] && !l.Cancelled && l.TransferId != null).Id });
            Assert.Equal(new long[] { 700, 0 }, Balances());
        }
    }

    [Fact]
    public void A_return_takes_the_vat_rate_of_the_sale_even_when_the_rate_changed()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var sold = ShopHarness.Doc("Sale", client, article, 1_000);
        sold.Document.VatMinor = 152_000;
        var sale = _shop.Document(_shop.Do("RecordDocument", sold));
        var changed = _shop.Article(article);
        changed.TaxRateScaled = 900;
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { changed } });

        var back = ShopHarness.Doc("CustomerReturn", client, article, 1_000, source: sale.Number);
        back.Document.VatMinor = 72_000;
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", back));
        back.Document.VatMinor = 152_000;
        Assert.Equal(1900, _shop.Document(_shop.Do("RecordDocument", back)).Lines[0].TaxRateScaled);
        Assert.Equal(0, _shop.Party(client).BalanceMinor);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_stamp_duty_of_an_invoice_does_not_follow_the_order_of_its_notes(bool cashFirst)
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var byCheque = ShopHarness.Doc("Sale", client, article, 1_000);
        byCheque.Document.Mode = 2;
        var notes = new List<string> { _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000)), _shop.Do("RecordDocument", byCheque) };
        if (!cashFirst)
        {
            notes.Reverse();
        }

        _shop.Do("MakeInvoice", new RowsPayload { Ids = notes });
        Assert.Equal(9_500, Assert.Single(_shop.Read().Invoices).StampMinor);
    }

    [Fact]
    public void Dates_to_come_and_dates_that_break_the_order_of_the_invoices_are_refused()
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        RecordDocumentPayload On(string day, bool isInvoice = false)
        {
            var payload = ShopHarness.Doc("Sale", client, article, 1_000);
            payload.Document.Date = day + "T10:00:00.000";
            payload.WantsInvoice = isInvoice;
            (payload.Document.VatMinor, payload.Document.StampMinor) = isInvoice ? (152_000, 9_500) : (0, 0);
            return payload;
        }

        Assert.Equal(ShopErrors.DateRefused, _shop.Refuse("RecordDocument", On("2026-12-26")));
        Assert.Equal(ShopErrors.DateRefused, _shop.Refuse("RecordDocument", On("2026-12-23"), role: Role.Cashier));
        _shop.Do("RecordDocument", On("2026-12-24"), role: Role.Cashier);
        _shop.Do("RecordDocument", On("2025-06-01"));
        Assert.Equal(ShopErrors.InvoiceDateRefused, _shop.Refuse("RecordDocument", On("2025-06-01", true)));
        _shop.Do("RecordDocument", On("2026-12-20", true));
        Assert.Equal(ShopErrors.InvoiceDateRefused, _shop.Refuse("RecordDocument", On("2026-12-19", true)));
        _shop.Do("RecordDocument", On("2026-12-20", true));
    }

    [Fact]
    public void A_service_is_sold_without_any_stock()
    {
        _shop.Set("BlockStock", "1");
        var service = _shop.AddArticle(stock: 0, kind: 1);
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, service, 3_000, paid: 2_400_000));
        Assert.Equal(0, _shop.Article(service).StockScaled);
    }

    [Fact]
    public void Articles_keep_unique_codes_and_stay_when_they_were_sold()
    {
        var article = _shop.AddArticle();
        Assert.Equal(ShopErrors.Taken, _shop.Refuse("SaveArticles", new SaveArticlesPayload { Items = { new ArticleRow { Label = "X" }, new ArticleRow { Label = "Y", Barcode = "6001" } } }));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("SaveArticles", new SaveArticlesPayload { Items = { new ArticleRow { Label = " " } } }));

        var unused = _shop.AddArticle("6002");
        _shop.Do("RemoveArticle", new RowPayload { Id = unused });
        _shop.AddArticle("6002");
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000));
        Assert.Equal(ShopErrors.InUse, _shop.Refuse("RemoveArticle", new RowPayload { Id = article }));

        var changed = _shop.Article(article);
        (changed.StockScaled, changed.OpeningStockScaled, changed.PriceMinor) = (99, 99, 1_000);
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { changed } });
        Assert.Equal((9_000L, 10_000L, 1_000L), (_shop.Article(article).StockScaled, _shop.Article(article).OpeningStockScaled, _shop.Article(article).PriceMinor));
    }

    [Fact]
    public void A_count_sets_the_stock_and_a_family_is_renamed_everywhere()
    {
        var article = _shop.AddArticle();
        _shop.Do("CountStock", new CountStockPayload { Items = { new CountRow { ArticleId = article, AfterScaled = 7_500, Reason = "Casse" } } });
        var count = Assert.Single(_shop.Read().Counts);
        Assert.Equal((7_500L, 10_000L, "Casse"), (_shop.Article(article).StockScaled, count.BeforeScaled, count.Reason));

        _shop.Do("SaveName", new SaveNamePayload { Kind = "Family", OldName = "F1", Name = "F2" });
        Assert.Equal("F2", _shop.Article(article).Family);
        Assert.Equal(ShopErrors.InUse, _shop.Refuse("RemoveName", new SaveNamePayload { Kind = "Family", Name = "F2" }));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void A_cashier_sells_but_does_not_buy_cancel_or_set_credit()
    {
        var (article, client, supplier) = (_shop.AddArticle(), _shop.AddParty(), _shop.AddParty("F", true));
        foreach (var (name, payload) in new (string, object)[]
        {
            ("SaveArticles", new SaveArticlesPayload { Items = { new ArticleRow { Label = "X" } } }),
            ("RecordDocument", ShopHarness.Doc("Purchase", supplier, article, 1_000, number: "BR/9")),
            ("RecordDocument", ShopHarness.Doc("CustomerReturn", client, article, 1_000)),
            ("RecordPayment", new RecordPaymentPayload { PartyId = supplier, AmountMinor = 1, Date = "2026-12-25" }),
            ("SaveParties", new SavePartiesPayload { Items = { new PartyRow { Name = "N", Code = "N", CreditLimitMinor = 5 } } }),
            ("SaveParties", new SavePartiesPayload { Items = { new PartyRow { Name = "N", Code = "N", IsSupplier = true } } }),
            ("MoveSafe", new MoveSafePayload { AmountMinor = 1 }),
        })
        {
            Assert.Equal("permission_denied", _shop.Refuse(name, payload, role: Role.Cashier));
        }

        _shop.Do("SaveParties", new SavePartiesPayload { Items = { new PartyRow { Name = "N", Code = "N" } } }, role: Role.Cashier);
    }

    [Fact]
    public void Sending_the_same_sale_twice_saves_it_once()
    {
        var article = _shop.AddArticle();
        var id = Guid.NewGuid();
        var sale = ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000);
        var first = _shop.Try("RecordDocument", sale, id: id);
        var second = _shop.Try("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000), id: id);
        Assert.Equal((first.ResultRef, true), (second.ResultRef, second.IsReplay));
        Assert.Single(_shop.Read().Documents);
    }

    [Fact]
    public void Numbers_start_after_the_last_one_in_the_settings_and_can_run_on_forever()
    {
        var article = _shop.AddArticle();
        string Sell() => _shop.Document(_shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000))).Number;
        _shop.Set("LastNote", "41");
        Assert.Equal(new[] { "042/" + Year, "043/" + Year }, new[] { Sell(), Sell() });
        _shop.Set("Numbering", "0");
        Assert.Equal("0000042", Sell());
    }

    [Fact]
    public void A_screen_reads_only_what_changed_since_it_last_asked()
    {
        var first = _shop.AddArticle();
        var known = _shop.Read().Cursors;
        Assert.Empty(_shop.Read(Copy(known)).Articles);
        var second = _shop.AddArticle("6002");
        Assert.Equal(second, Assert.Single(_shop.Read(Copy(known)).Articles).Id);
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, first, 1_000, paid: 800_000));
        Assert.Equal(new[] { first, second }.OrderBy(i => i), _shop.Read(Copy(known)).Articles.Select(a => a.Id).OrderBy(i => i));
    }

    [Theory]
    [InlineData("UPDATE trade_document SET paid_minor = 0")]
    [InlineData("DELETE FROM trade_document")]
    [InlineData("UPDATE trade_line SET price_minor = 1")]
    [InlineData("DELETE FROM trade_line")]
    [InlineData("UPDATE money_entry SET amount_minor = 1")]
    [InlineData("DELETE FROM money_entry")]
    [InlineData("UPDATE sale_invoice SET total_minor = 1")]
    [InlineData("UPDATE trade_document SET vat_minor = 1")]
    [InlineData("UPDATE party_entry SET signed_amount_minor = 1")]
    [InlineData("DELETE FROM activity")]
    public void The_database_itself_refuses_to_change_the_past(string sql)
    {
        var (article, client) = (_shop.AddArticle(), _shop.AddParty());
        var note = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", client, article, 1_000, paid: 100));
        _shop.Do("MakeInvoice", new RowsPayload { Ids = { note } });
        Assert.Throws<SqliteException>(() => _shop.Security.Scalar(sql));
    }

    private const string Year = "26";

    private static Dictionary<string, ShopCursor> Copy(Dictionary<string, ShopCursor> cursors) => new(cursors);
}
