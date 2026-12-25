using System;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;
using Xunit;
using static Facturation.Tests.Support.LiveShop;

namespace Facturation.Tests.App;

/// <summary>What the payment, return, sold-article and till windows work out and show.</summary>
[Collection("ShopBook")]
public sealed class DebtScreensTests
{
    private static string Cash => MoneyLists.Modes[0];

    [Fact]
    public async Task A_payment_goes_to_the_oldest_notes_first_and_the_last_one_may_be_paid_in_part()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        var first = await Sell(client, article, 1m, DateTime.Now.AddDays(-2));
        var second = await Sell(client, article, 1m, DateTime.Now.AddDays(-1));

        var parts = PaymentPlan.Share(PaymentPlan.NotesOf(client, true, null), 1200m);
        Assert.Equal((800m, 400m), (parts[first], parts[second]));
        var payment = ShopBook.MoneyWith(await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = client, Amount = 1200m, Mode = Cash }, null, parts)));

        Assert.Equal((0m, 400m), (ShopBook.LeftOn(first), ShopBook.LeftOn(second)));
        Assert.Equal((800m, 400m), (ShopBook.PaidOn(first), ShopBook.PaidOn(second)));
        Assert.Same(second, Assert.Single(PaymentPlan.NotesOf(client, true, null)).Document);
        Assert.Contains(ShopDocuments.Voucher(payment).Notes, n => n.Contains(first.Number) && n.Contains(second.Number));

        // Correcting the payment offers its own notes again, with what they had left before it.
        var again = PaymentPlan.NotesOf(client, true, payment);
        Assert.Equal(new[] { 800m, 800m }, again.Select(n => n.Left));
        Assert.All(again, n => Assert.True(n.IsChosen));

        await Saved(ShopDesk.CancelPaymentAsync(payment));
        Assert.Equal((800m, 800m, -1600m), (ShopBook.LeftOn(first), ShopBook.LeftOn(second), client.Balance));
    }

    [Fact]
    public async Task A_corrected_payment_replaces_the_old_one_in_every_list()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        await Sell(client, article, 1m, DateTime.Now);
        var wrong = ShopBook.MoneyWith(await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = client, Amount = 300m, Mode = Cash })));

        var right = ShopBook.MoneyWith(await Saved(ShopDesk.PayAsync(new MoneyEntry { Id = wrong.Id, Party = client, Amount = 500m, Mode = Cash })));

        Assert.Same(right, Assert.Single(ShopBook.Money));
        Assert.Equal((wrong.Number, -300m), (right.Number, client.Balance));
        Assert.Equal(-300m, ShopBook.Statement(client, true).Last().Balance);
    }

    [Fact]
    public async Task A_credit_note_is_listed_and_printed_and_does_not_take_an_invoice_number()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        var note = await Sell(client, article, 2m, DateTime.Now, invoiced: true);
        var next = ShopBook.NextInvoiceNumber();

        var back = await SavedDocument(ShopDesk.RecordAsync(ReturnOf(note, article, 1m, withVat: true), true));

        Assert.Equal(next, ShopBook.NextInvoiceNumber());
        Assert.Equal(note.InvoiceNumber, ShopBook.InvoiceCorrectedBy(back.InvoiceNumber));
        Assert.Same(back, Assert.Single(ReturnLists.CreditNotes().Records()));
        Assert.Equal((800m, 152m, 952m), (back.Net, back.Vat, back.Gross));
        var paper = ShopDocuments.CreditNote(back);
        Assert.Contains(note.InvoiceNumber, paper.Concerning);
        Assert.Contains(paper.Figures, f => f.IsStrong && f.Value == ShopDocuments.Dinars(952m));

        await Saved(ShopDesk.CancelAsync(back));
        Assert.True(back.Cancelled);
        Assert.Same(back, Assert.Single(ReturnLists.CreditNotes().Records()));
        Assert.Contains(Texts.Get("Credit2.CancelledStamp"), ShopDocuments.CreditNote(back).Notes);
        Assert.Equal(note.Gross, ShopBook.LeftOn(note));
    }

    [Fact]
    public async Task The_statistics_take_off_what_was_brought_back_and_the_discount()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        var note = await Sell(client, article, 4m, DateTime.Now, discount: 320m);
        var back = ReturnOf(note, article, 1m, withVat: false);
        Assert.Equal(80m, back.Discount);
        await Saved(ShopDesk.RecordAsync(back));

        var list = SoldLists.All().Single(l => l.Key == "SoldStatistics");
        var total = Assert.IsType<SoldTotal>(Assert.Single(list.RecordsIn(new ScreenPeriod(PeriodKind.Day, DateTime.Today))));

        Assert.Equal((4m, 1m, 3m), (total.Sold, total.Returned, total.Kept));
        Assert.Equal((2160m, 1500m, 660m, 100m), (total.Turnover, total.Cost, total.Profit, total.Share));
        Assert.Equal(660m, ProfitLine.All().Sum(p => p.Profit));
    }

    [Fact]
    public async Task Goods_come_back_at_the_cost_they_were_sold_at()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        var note = await Sell(client, article, 1m, DateTime.Now);
        article.Cost = article.LastCost = 700m;
        await Saved(ShopDesk.SaveAsync(article));

        await Saved(ShopDesk.RecordAsync(ReturnOf(note, article, 1m, withVat: false)));

        Assert.Equal(0m, ProfitLine.All().Sum(p => p.Profit));
    }

    [Fact]
    public async Task Closing_a_till_compares_the_count_with_the_float_and_the_cash()
    {
        using var shop = await OpenAsync();
        var (article, _) = await NewShop();
        var me = ShopBook.User;
        await Saved(ShopDesk.SaveAsync(new TillFloat { Day = DateTime.Today, User = me, Amount = 1000m }));
        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 800m, 0m) }) { Paid = 800m }));
        Assert.Equal((1000m, 800m), (ShopBook.FloatOf(me, DateTime.Today), ShopBook.CashOf(me, DateTime.Today)));

        await Saved(ShopDesk.CloseTillAsync(new TillClosing { Day = DateTime.Today, User = me, Float = 1000m, Cash = 800m, Counted = 1750m }));

        var closing = Assert.Single(ShopBook.Closings);
        Assert.Equal((1800m, -50m, 0m), (closing.Expected, closing.Gap, closing.Since));
        var day = Assert.Single(TillDay.All());
        Assert.Equal((800m, -50m, 750m), (day.FromClients, day.Of(MoneyKind.TillGap), day.Cash));

        await Saved(ShopDesk.MoveSafeAsync(-100m, string.Empty, DateTime.Now));
        Assert.Equal(-100m, closing.Since);

        await Saved(ShopDesk.ReopenTillAsync(closing));
        Assert.Empty(ShopBook.Closings);
        Assert.DoesNotContain(ShopBook.Money, m => m.Kind == MoneyKind.TillGap);
    }

    [Fact]
    public async Task The_profit_summary_gives_the_debts_and_the_stock_of_its_last_day()
    {
        using var shop = await OpenAsync();
        var (article, client) = await NewShop();
        await Sell(client, article, 2m, DateTime.Now.AddDays(-3));
        await Sell(client, article, 1m, DateTime.Now);

        var past = DateTime.Today.AddDays(-2);
        var figures = ShopDocuments.ProfitSummary(new ScreenPeriod(PeriodKind.Range, DateTime.Today, past.AddDays(-5), past)).Figures;

        Assert.Equal(ShopDocuments.Dinars(1600m), figures[0].Value);
        Assert.Equal(new[] { 1600m, 0m, 48m * 500m }.Select(ShopDocuments.Dinars), figures.Skip(4).Select(f => f.Value));
    }

    [Fact]
    public async Task A_client_who_is_a_supplier_has_one_list_with_one_balance()
    {
        using var shop = await OpenAsync();
        var (article, _) = await NewShop();
        await Saved(ShopDesk.SaveAsync(true, new ShopParty("Fournisseur", 0m) { Code = "F1" }));
        var supplier = ShopParty.Suppliers[0];
        await Saved(ShopDesk.SaveAsync(false, new ShopParty("Double", 0m) { Code = "C2", TradePartner = supplier }));
        var client = ShopParty.Clients.Single(c => c.Name == "Double");
        await Sell(client, article, 1m, DateTime.Now.AddHours(-1));
        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Purchase, "A1", supplier, new[] { new TradeLine(article, 2m, 800m, 500m) })));

        var lines = AccountLists.BarterLines(client);

        Assert.Equal(new[] { -800m, 200m }, lines.Select(l => l.Balance));
        Assert.Equal(client.Balance + supplier.Balance, lines.Last().Balance);
    }

    private static async Task<(ShopArticle Article, ShopParty Client)> NewShop()
    {
        await Saved(ShopDesk.SaveAsync(new ShopArticle("6001", "REF-001", "Article", string.Empty, 50m, 800m, 500m)));
        await Saved(ShopDesk.SaveAsync(false, new ShopParty("Client", 0m) { Code = "C1", TradeRegister = "1", TaxNumber = "2", TaxArticle = "3", StatisticsNumber = "4" }));
        return (ShopArticle.All[0], ShopParty.Clients.Single(c => c.Name == "Client"));
    }

    private static async Task<TradeDocument> Sell(ShopParty client, ShopArticle article, decimal quantity, DateTime date, decimal discount = 0m, bool invoiced = false)
    {
        var sale = new TradeDocument(TradeKind.Sale, null, client, new[] { new TradeLine(article, quantity, 800m, 0m) }) { Date = date, Discount = discount, Mode = MoneyLists.Modes[6] };
        sale.Vat = invoiced ? ShopTaxes.Vat(sale.TaxedLines, discount) : 0m;
        return await SavedDocument(ShopDesk.RecordAsync(sale, invoiced));
    }

    private static TradeDocument ReturnOf(TradeDocument note, ShopArticle article, decimal quantity, bool withVat)
    {
        var back = new TradeDocument(TradeKind.CustomerReturn, null, note.Party, new[] { new TradeLine(article, quantity, 800m, 0m) }) { SourceNumber = note.Number };
        back.Discount = ShopTaxes.Share(note.Discount, back.LinesTotal, note.LinesTotal);
        back.Vat = withVat ? ShopTaxes.Vat(back.TaxedLines, back.Discount) : 0m;
        return back;
    }
}
