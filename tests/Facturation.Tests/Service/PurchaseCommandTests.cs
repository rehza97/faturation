using System;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Changing and cancelling purchases and supplier returns: afterwards the shop must look as if the mistake had never been made.</summary>
public sealed class PurchaseCommandTests : IDisposable
{
    private readonly ShopHarness _shop = new();
    private readonly string _supplier;

    public PurchaseCommandTests() => _supplier = _shop.AddParty("F", true);

    public void Dispose()
    {
        _shop.AssertBooksBalance();
        _shop.Dispose();
    }

    [Fact]
    public void A_changed_purchase_leaves_the_shop_as_if_it_had_been_typed_right_the_first_time()
    {
        var article = _shop.AddArticle(stock: 10_000);
        var purchase = _shop.Do("RecordDocument", Buy(article, 10_000, 600_000, paid: 1_000_000));

        Change(purchase, article, 4_000, 700_000, paid: 500_000);

        var after = _shop.Article(article);
        Assert.Equal((14_000L, 557_143L, 700_000L), (after.StockScaled, after.CostMinor, after.LastCostMinor)); // (10 x 5000 + 4 x 7000) / 14
        Assert.Equal(2_300_000, _shop.Party(_supplier).BalanceMinor);
        Assert.Equal(-500_000, Assert.Single(_shop.Read().Money, m => !m.Cancelled).AmountMinor);
        Assert.Equal(("BR/1", 1), (_shop.Document(purchase).Number, _shop.Document(purchase).Lines.Count));
        Assert.Equal(1, _shop.Security.Count("purchase_version WHERE content LIKE '%600000%'"));
        Assert.Contains(_shop.Read().Activity, a => a.Theme == "DocumentChanged");
    }

    [Fact]
    public void Money_that_did_not_change_is_left_alone()
    {
        var article = _shop.AddArticle();
        var purchase = _shop.Do("RecordDocument", Buy(article, 1_000, 600_000, paid: 100_000));
        Change(purchase, article, 2_000, 600_000, paid: 100_000);
        Assert.False(Assert.Single(_shop.Read().Money).Cancelled);
        Assert.Equal(1_100_000, _shop.Party(_supplier).BalanceMinor);
    }

    [Fact]
    public void A_correction_is_carried_through_later_sales_and_purchases()
    {
        var (wrong, right) = (_shop.AddArticle("1", stock: 10_000), _shop.AddArticle("2", stock: 10_000));
        var purchase = _shop.Do("RecordDocument", Buy(wrong, 10_000, 900_000, "W"));
        _shop.Do("RecordDocument", Buy(right, 6_000, 600_000, "R"));
        foreach (var article in new[] { wrong, right })
        {
            _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 3_000, paid: 2_700_000, price: 900_000));
            _shop.Do("RecordDocument", Buy(article, 5_000, 650_000, "L" + article.Substring(0, 8)));
        }

        Assert.NotEqual(_shop.Article(right).CostMinor, _shop.Article(wrong).CostMinor);
        Change(purchase, wrong, 6_000, 600_000, number: "W");

        var (corrected, expected) = (_shop.Article(wrong), _shop.Article(right));
        Assert.Equal((expected.StockScaled, expected.CostMinor, expected.LastCostMinor), (corrected.StockScaled, corrected.CostMinor, corrected.LastCostMinor));
        Assert.Equal(650_000, corrected.LastCostMinor);
    }

    [Fact]
    public void A_cancelled_purchase_leaves_the_costs_too()
    {
        var article = _shop.AddArticle(stock: 10_000);
        var purchase = _shop.Do("RecordDocument", Buy(article, 10_000, 600_000));
        _shop.Do("CancelDocument", new RowPayload { Id = purchase });
        Assert.Equal((10_000L, 500_000L, 500_000L), (_shop.Article(article).StockScaled, _shop.Article(article).CostMinor, _shop.Article(article).LastCostMinor));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("RecordDocument", Changed(purchase, article, 1_000, 600_000)));
    }

    [Fact]
    public void A_cost_typed_by_hand_afterwards_is_respected()
    {
        var article = _shop.AddArticle(stock: 10_000);
        var purchase = _shop.Do("RecordDocument", Buy(article, 10_000, 600_000));
        var typed = _shop.Article(article);
        typed.CostMinor = 123_400;
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { typed } });
        Change(purchase, article, 5_000, 700_000);
        Assert.Equal(123_400, _shop.Article(article).CostMinor);
    }

    [Fact]
    public void An_article_can_be_replaced_by_another_and_the_debt_moves_to_another_supplier()
    {
        var (first, second, other) = (_shop.AddArticle("1", stock: 0), _shop.AddArticle("2", stock: 0), _shop.AddParty("G", true));
        var purchase = _shop.Do("RecordDocument", Buy(first, 2_000, 600_000));
        var changed = Changed(purchase, second, 3_000, 700_000);
        (changed.Document.PartyId, changed.Document.Number) = (other, "BR/77");
        _shop.Do("RecordDocument", changed);

        Assert.Equal((0L, 500_000L), (_shop.Article(first).StockScaled, _shop.Article(first).CostMinor));
        Assert.Equal((3_000L, 700_000L), (_shop.Article(second).StockScaled, _shop.Article(second).CostMinor));
        Assert.Equal((0L, 2_100_000L), (_shop.Party(_supplier).BalanceMinor, _shop.Party(other).BalanceMinor));
        Assert.Equal("BR/77", _shop.Document(purchase).Number);
    }

    [Fact]
    public void Only_a_sale_price_that_was_changed_on_the_purchase_reaches_the_article()
    {
        var article = _shop.AddArticle();
        var purchase = _shop.Do("RecordDocument", Buy(article, 1_000, 600_000));
        var repriced = _shop.Article(article);
        repriced.PriceMinor = 950_000;
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { repriced } });

        Change(purchase, article, 2_000, 600_000);
        Assert.Equal(950_000, _shop.Article(article).PriceMinor);
        var changed = Changed(purchase, article, 2_000, 600_000);
        changed.Document.Lines[0].PriceMinor = 990_000;
        _shop.Do("RecordDocument", changed);
        Assert.Equal(990_000, _shop.Article(article).PriceMinor);
    }

    [Fact]
    public void Goods_that_went_back_limit_what_can_change_until_the_return_is_cancelled()
    {
        var article = _shop.AddArticle(stock: 0);
        var purchase = _shop.Do("RecordDocument", Buy(article, 5_000, 600_000));
        var back = _shop.Do("RecordDocument", ShopHarness.Doc("SupplierReturn", _supplier, article, 3_000, cost: 600_000, source: "BR/1"));
        Assert.Equal((2_000L, 1_200_000L), (_shop.Article(article).StockScaled, _shop.Party(_supplier).BalanceMinor));

        Assert.Equal(ShopErrors.BelowReturned, _shop.Refuse("RecordDocument", Changed(purchase, article, 2_000, 600_000)));
        Assert.Equal(ShopErrors.HasReturns, _shop.Refuse("RecordDocument", Changed(purchase, article, 5_000, 600_000, number: "BR/2")));
        Change(purchase, article, 3_000, 600_000);
        Assert.Equal(ShopErrors.HasReturns, _shop.Refuse("CancelDocument", new RowPayload { Id = purchase }));

        _shop.Do("CancelDocument", new RowPayload { Id = back });
        Assert.Equal((3_000L, 1_800_000L), (_shop.Article(article).StockScaled, _shop.Party(_supplier).BalanceMinor));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("CancelDocument", new RowPayload { Id = back }));
        _shop.Do("CancelDocument", new RowPayload { Id = purchase });
        Assert.Equal((0L, 0L), (_shop.Article(article).StockScaled, _shop.Party(_supplier).BalanceMinor));
    }

    [Fact]
    public void A_refunded_return_that_is_cancelled_takes_the_money_back_out_of_the_till()
    {
        var article = _shop.AddArticle(stock: 0);
        _shop.Do("RecordDocument", Buy(article, 5_000, 600_000));
        var back = ShopHarness.Doc("SupplierReturn", _supplier, article, 1_000, cost: 600_000, source: "BR/1");
        back.Document.Refunded = true;
        var saved = _shop.Do("RecordDocument", back);
        Assert.Equal(600_000, Assert.Single(_shop.Read().Money).AmountMinor);
        _shop.Do("CancelDocument", new RowPayload { Id = saved });
        Assert.True(Assert.Single(_shop.Read().Money).Cancelled);
        Assert.Equal(3_000_000, _shop.Party(_supplier).BalanceMinor);
    }

    [Fact]
    public void A_cash_invoice_from_a_supplier_may_hold_the_stamp_duty()
    {
        var article = _shop.AddArticle();
        var payload = Buy(article, 1_000, 1_000_000);
        var stamp = (long)TradeMath.Stamp(1_190_000, n => Facturation.Contracts.Settings.SettingsCatalog.Find(n).Default);
        Assert.True(stamp > 0);
        (payload.Document.InvoiceNumber, payload.Document.VatMinor, payload.Document.StampMinor) = ("F-1", 190_000, stamp + 1);
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", payload));
        payload.Document.StampMinor = stamp;
        (payload.Document.InvoiceNumber, payload.Document.Mode) = ("F-1", 2);
        Assert.Equal(ShopErrors.AmountsDiffer, _shop.Refuse("RecordDocument", payload));
        payload.Document.Mode = PayModes.Cash;
        _shop.Do("RecordDocument", payload);
        Assert.Equal(1_190_000 + stamp, _shop.Party(_supplier).BalanceMinor);
    }

    [Fact]
    public void The_vat_rate_of_the_day_of_the_purchase_stays()
    {
        var article = _shop.AddArticle(rate: 1900);
        var purchase = _shop.Do("RecordDocument", Buy(article, 1_000, 600_000));
        var changed = _shop.Article(article);
        changed.TaxRateScaled = 900;
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { changed } });
        var payload = Changed(purchase, article, 1_000, 600_000);
        (payload.Document.InvoiceNumber, payload.Document.VatMinor) = ("F-1", 114_000);
        _shop.Do("RecordDocument", payload);
        Assert.Equal(1900, _shop.Document(purchase).Lines[0].TaxRateScaled);
    }

    [Fact]
    public void The_database_refuses_a_change_whose_old_version_was_not_kept()
    {
        var article = _shop.AddArticle();
        var purchase = _shop.Do("RecordDocument", Buy(article, 1_000, 600_000));
        void Refused(string sql) => Assert.Throws<SqliteException>(() => _shop.Security.Scalar(sql));
        Refused($"UPDATE trade_document SET paid_minor=5 WHERE id='{purchase}'");
        Refused($"DELETE FROM trade_line WHERE document_id='{purchase}'");
        Change(purchase, article, 2_000, 600_000);
        Refused($"UPDATE trade_document SET paid_minor=5 WHERE id='{purchase}'");
        Refused($"DELETE FROM trade_line WHERE document_id='{purchase}'");
        Refused("DELETE FROM purchase_version");
        Refused("UPDATE purchase_version SET content='x'");
    }

    [Fact]
    public void A_cashier_cannot_change_a_purchase_and_a_sale_cannot_be_replaced()
    {
        var article = _shop.AddArticle();
        var purchase = _shop.Do("RecordDocument", Buy(article, 1_000, 600_000));
        Assert.Equal("permission_denied", _shop.Refuse("RecordDocument", Changed(purchase, article, 2_000, 600_000), role: Role.Cashier));
        var sale = _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000));
        var changed = ShopHarness.Doc("Sale", null, article, 1_000, paid: 800_000);
        changed.Document.Id = sale;
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", changed));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", Changed(sale, article, 1_000, 600_000)));
    }

    [Fact]
    public void A_supplier_sheet_keeps_the_day_it_was_made()
    {
        var sheet = _shop.Party(_supplier);
        var made = sheet.RegisteredOn;
        Assert.NotNull(made);
        (sheet.Fax, sheet.Swift, sheet.RegisteredOn) = ("021", "ABCDDZAL", "2001-01-01");
        _shop.Do("SaveParties", new SavePartiesPayload { Items = { sheet } });
        Assert.Equal(("021", "ABCDDZAL", made), (_shop.Party(_supplier).Fax, _shop.Party(_supplier).Swift, _shop.Party(_supplier).RegisteredOn));
    }

    private RecordDocumentPayload Buy(string article, long quantity, long cost, string number = "BR/1", long paid = 0) =>
        ShopHarness.Doc("Purchase", _supplier, article, quantity, cost: cost, paid: paid, number: number);

    private RecordDocumentPayload Changed(string id, string article, long quantity, long cost, string number = "BR/1", long paid = 0)
    {
        var payload = Buy(article, quantity, cost, number, paid);
        payload.Document.Id = id;
        return payload;
    }

    private void Change(string id, string article, long quantity, long cost, string number = "BR/1", long paid = 0) =>
        Assert.Equal(id, _shop.Do("RecordDocument", Changed(id, article, quantity, cost, number, paid)));
}
