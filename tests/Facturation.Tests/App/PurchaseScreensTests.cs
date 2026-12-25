using System;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;
using Facturation.Tests.Support;
using Xunit;
using static Facturation.Tests.Support.LiveShop;

namespace Facturation.Tests.App;

/// <summary>What the purchase windows work out, and what the lists show after a purchase was changed or a return cancelled.</summary>
[Collection("ShopBook")]
public sealed class PurchaseScreensTests
{
    [Theory]
    [InlineData(5950, true, 0, 5000)]
    [InlineData(5000, false, 0, 5000)]
    [InlineData(5000, false, 10, 4500)]
    [InlineData(5950, true, 10, 4500)]
    [InlineData(100, false, 150, 0)]
    public void The_purchase_price_is_kept_before_tax_and_after_discount(int typed, bool holdsVat, int discount, int expected) =>
        Assert.Equal(expected, PurchaseLine.NetCost(typed, 19m, holdsVat, discount));

    [Fact]
    public void The_margin_gives_the_sale_price() => Assert.Equal((6500m, 5950m), (PurchaseLine.PriceFor(5000m, 30m), PurchaseLine.WithVat(5000m, 19m)));

    [Fact]
    public void The_settlement_counts_only_what_is_ticked()
    {
        var lines = new[] { new TaxedAmount(1000m, 19m), new TaxedAmount(1000m, 9m) };

        Assert.Equal(2000m, new PurchaseSettlement(lines, 0m, true, false, false).Final);
        Assert.Equal(280m, new PurchaseSettlement(lines, 0m, true, true, false).Vat);
        var percent = new PurchaseSettlement(lines, 10m, true, true, true);
        var amount = new PurchaseSettlement(lines, 200m, false, true, true);
        Assert.Equal((200m, percent.Vat, percent.Stamp, percent.Final), (amount.Discount, amount.Vat, amount.Stamp, amount.Final));
        Assert.Equal(ShopTaxes.Stamp(1800m + percent.Vat), percent.Stamp);
        Assert.Equal(0m, new PurchaseSettlement(lines, 5000m, false, true, true).Final);
    }

    [Fact]
    public async Task A_changed_purchase_replaces_the_old_one_on_every_screen()
    {
        using var shop = await OpenAsync();
        var (article, supplier) = await NewShop();
        var old = await SavedDocument(Buy(supplier, "A1", null, new TradeLine(article, 10m, 900m, 700m)));

        var changed = await SavedDocument(Buy(supplier, "A2", old.Id, new TradeLine(article, 4m, 900m, 600m)));

        Assert.Same(changed, Assert.Single(ShopBook.Of(TradeKind.Purchase)));
        Assert.Equal(("A2", 4m, 2400m), (changed.Number, article.Stock, supplier.Balance));
        Assert.True(PurchaseScreen.IsFreeNumber("A1"));
        Assert.False(PurchaseScreen.IsFreeNumber("A2"));
        Assert.True(PurchaseScreen.IsFreeNumber("A2", changed));
        Assert.False(PurchaseScreen.IsFreeNumber(" "));
    }

    [Fact]
    public async Task An_invoice_paid_in_cash_is_saved_with_its_vat_and_stamp_duty()
    {
        using var shop = await OpenAsync();
        var (article, supplier) = await NewShop();
        var amounts = new PurchaseSettlement(new[] { new TaxedAmount(7000m, article.VatRate) }, 10m, true, true, true);
        var purchase = new TradeDocument(TradeKind.Purchase, "A1", supplier, new[] { new TradeLine(article, 10m, 900m, 700m) })
        {
            InvoiceNumber = "F7", Discount = amounts.Discount, Vat = amounts.Vat, Stamp = amounts.Stamp, Mode = MoneyLists.Modes[0],
        };

        var saved = await SavedDocument(ShopDesk.RecordAsync(purchase));

        Assert.True(saved.Stamp > 0);
        Assert.Equal(amounts.Final, saved.Gross);
        Assert.Equal(amounts.Final, supplier.Balance);
    }

    [Fact]
    public async Task A_cancelled_return_no_longer_counts()
    {
        using var shop = await OpenAsync();
        var (article, supplier) = await NewShop();
        var purchase = await SavedDocument(Buy(supplier, "A1", null, new TradeLine(article, 10m, 900m, 700m)));
        var back = await SavedDocument(ShopDesk.RecordAsync(
            new TradeDocument(TradeKind.SupplierReturn, null, supplier, new[] { new TradeLine(article, 3m, 900m, 700m) }) { SourceNumber = purchase.Number }));
        var total = new ReceivedTotal(article.Name, ReceivedLists.Entries());
        Assert.Equal((10m, 3m, 7m, 4900m), (total.Received, total.Returned, total.Kept, total.Amount));
        Assert.Single(ShopBook.ReturnsOf(purchase));

        await Saved(ShopDesk.CancelAsync(back));

        Assert.Empty(ShopBook.ReturnsOf(purchase));
        Assert.Single(ReceivedLists.Entries());
        Assert.Equal((10m, 7000m), (article.Stock, supplier.Balance));
    }

    [Fact]
    public async Task An_article_is_unsold_until_it_is_sold_after_its_arrival()
    {
        using var shop = await OpenAsync();
        var (article, supplier) = await NewShop();
        await Saved(Buy(supplier, "A1", null, new TradeLine(article, 10m, 900m, 700m)));
        var ever = new ScreenPeriod(PeriodKind.All, DateTime.Today);
        Assert.Same(article, Assert.Single(ReceivedLists.UnsoldIn(ever)).Article);

        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 900m, 0m) }) { Paid = 900m, Mode = MoneyLists.Modes[0] }));

        Assert.Empty(ReceivedLists.UnsoldIn(ever));
    }

    [Fact]
    public async Task The_whole_supplier_sheet_is_saved()
    {
        using var shop = await OpenAsync();
        await Saved(ShopDesk.SaveAsync(true, new ShopParty("Fournisseur", 0m)
        {
            Code = "FR1", Fax = "021", Swift = "ABCD", TaxArticle = "3", StatisticsNumber = "4", OpeningBalance = -500m,
        }));

        await shop.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

        var saved = ShopParty.Suppliers.Single(s => s.Code == "FR1");
        Assert.Equal(("021", "ABCD", "3", "4", -500m), (saved.Fax, saved.Swift, saved.TaxArticle, saved.StatisticsNumber, saved.Balance));
        Assert.NotNull(saved.RegisteredOn);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, true, false)]
    [InlineData(3, false, true)]
    public void The_received_note_shows_only_the_prices_asked_for(int prices, bool showsCost, bool showsSale)
    {
        var article = new ShopArticle("6001", "R1", "Article", "F", 10m, 911m, 722m);
        var purchase = new TradeDocument(TradeKind.Purchase, "1", new ShopParty("Fournisseur", 0m), new[] { new TradeLine(article, 1m, 911m, 722m) }) { Paid = 722m };

        var model = ShopDocuments.Receipt(purchase, (ReceiptPrices)prices);

        var text = string.Join("|", model.Rows.SelectMany(r => r).Concat(model.Figures.Select(f => f.Value)));
        Assert.Equal(showsCost, text.Contains("722"));
        Assert.Equal(showsSale, text.Contains("911"));
        Assert.All(model.Rows, r => Assert.Equal(model.Columns.Count, r.Count));
    }

    private static async Task<(ShopArticle Article, ShopParty Supplier)> NewShop()
    {
        await Saved(ShopDesk.SaveAsync(new ShopArticle("T", "T", "Article de test", "Famille 1", 0m, 800m, 500m)));
        await Saved(ShopDesk.SaveAsync(true, new ShopParty("Fournisseur", 0m) { Code = "FR1" }));
        return (ShopArticle.All.Last(), ShopParty.Suppliers.Single(s => s.Code == "FR1"));
    }

    private static Task<ShopResult> Buy(ShopParty supplier, string number, string id, TradeLine line) =>
        ShopDesk.RecordAsync(new TradeDocument(TradeKind.Purchase, number, supplier, new[] { line }) { Id = id, Mode = MoneyLists.Modes[0] });
}
