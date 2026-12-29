using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Photos;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Shop;
using Facturation.Tests.Support;
using Xunit;
using static Facturation.Tests.Support.LiveShop;

namespace Facturation.Tests.App;

/// <summary>What the lists show after a sale, a return, a purchase, a payment or a cancellation was really saved.</summary>
[Collection("ShopBook")]
public sealed class ShopBookTests
{
    private static readonly string Cash = MoneyLists.Modes[0];
    private static readonly string Cheque = MoneyLists.Modes[2];

    [Fact]
    public async Task Photos_go_first_then_the_return_and_a_second_try_sends_none_twice()
    {
        using var shop = await LiveShop.OpenAsync();
        Assert.Null(await SettingsStore.Current.SaveAsync(new Dictionary<string, string> { [PhotoRules.Setting] = "1" }));
        await LiveShop.Saved(ShopDesk.SaveAsync(new ShopArticle("6001", "R1", "Clavier", "F", 5m, 800m, 500m)));
        var article = ShopArticle.All.Single();
        var back = new TradeDocument(TradeKind.CustomerReturn, null, ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 800m, 0m) }) { Refunded = true };
        var basket = new PhotoBasket(new[] { article });
        Assert.NotNull((await ShopDesk.RecordAsync(back)).Problem);

        var picture = new byte[] { 0xFF, 0xD8, 0xFF, 7, 8, 9 };
        basket.TryAdd(article, picture);
        await ShopDesk.WithPhotosAsync(basket.Photos, _ => Task.FromResult(ShopResult.Failed("refused")));
        var first = basket.Photos[0].Id;
        var saved = await LiveShop.SavedDocument(ShopDesk.WithPhotosAsync(basket.Photos, ids => ShopDesk.RecordAsync(back, photoIds: ids)));

        var kept = Assert.Single(ShopBook.PhotosOf(saved.Id));
        Assert.Equal(first, kept.Id);
        Assert.Equal(picture, await ShopStore.Current.PhotoAsync(kept.Id));
        Assert.StartsWith("Clavier", ShopBook.CaptionOf(kept));

        // The same after a restart, when everything is read again.
        await shop.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Single(ShopBook.PhotosOf(saved.Id));
    }

    [Fact]
    public async Task A_service_is_in_no_stock_list()
    {
        using var shop = await OpenAsync();
        await Saved(ShopDesk.SaveAsync(new ShopArticle("6001", "R1", "Clavier", "F", 5m, 800m, 500m)));
        await Saved(ShopDesk.SaveAsync(new ShopArticle("6002", "R2", "Réparation", "F", 0m, 1000m, 0m) { Kind = ArticleLists.Kinds[1] }));
        var service = ShopArticle.All.Single(a => a.Name == "Réparation");
        await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, ShopParty.Anonymous, new[] { new TradeLine(service, 1m, 1000m, 0m) }) { Paid = 1000m }));

        Assert.False(service.IsCounted);
        Assert.Equal("Clavier", Assert.Single(StockLevel.All(DateTime.Today)).Article.Name);
        Assert.Empty(ShopBook.Movements());
        Assert.Equal(1000m, MoneyLists.CashNow());
    }

    [Theory]
    [InlineData("", "Appelez le support.")]
    [InlineData("Samir, 0555", "Appelez le support : Samir, 0555.")]
    public void A_text_says_who_to_call(string contact, string expected) => Assert.Equal(expected, Texts.WithSupport("Appelez [support].", contact));

    [Fact]
    public async Task A_new_shop_is_empty_but_ready()
    {
        using var shop = await OpenAsync();

        Assert.Empty(ShopArticle.All);
        Assert.Equal(new[] { ShopParty.Anonymous }, ShopParty.Clients);
        Assert.Equal(new[] { ShopParty.OpeningStock }, ShopParty.Suppliers);
        Assert.Equal(5, ShopBook.ExpenseTypes.Count);
        Assert.Equal("Divers", ShopBook.ExpenseTypes[0]);
        Assert.StartsWith("001/", ShopBook.NextNumber(TradeKind.Sale));
    }

    [Fact]
    public async Task An_unpaid_sale_lowers_the_stock_and_the_client_owes_the_rest_until_it_is_cancelled()
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(10m), await NewClient());
        var expected = ShopBook.NextNumber(TradeKind.Sale);
        var sale = await Sell(client, 1000m, new TradeLine(article, 3m, 800m, 0m));

        Assert.Equal(expected, sale.Number);
        Assert.Equal(7m, article.Stock);
        Assert.Equal(-1400m, client.Balance);
        Assert.Equal(1000m, ShopBook.Money.Single(m => m.Source == sale).Amount);
        Assert.Equal(900m, sale.Profit);

        await Saved(ShopDesk.CancelAsync(sale));
        Assert.Equal(Texts.Get("Err.already_done"), (await ShopDesk.CancelAsync(sale)).Problem);

        Assert.True(sale.Cancelled);
        Assert.Equal(10m, article.Stock);
        Assert.Equal(0m, client.Balance);
        Assert.DoesNotContain(ShopBook.Money, m => m.Source == sale);
    }

    [Fact]
    public async Task Everything_is_still_there_after_signing_in_again()
    {
        using var shop = await OpenAsync();
        var client = await NewClient();
        await Sell(client, 100m, new TradeLine(await NewArticle(10m), 1m, 800m, 0m));
        await Saved(ShopDesk.SaveAsync(new ExpenseRecord { Date = DateTime.Now, Type = "Loyer", Recipient = "R", Amount = 40m, Mode = Cash }));

        await shop.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

        Assert.NotSame(client, ShopParty.Clients[1]);
        Assert.Equal(-700m, ShopParty.Clients[1].Balance);
        Assert.Equal(9m, Assert.Single(ShopArticle.All).Stock);
        Assert.Same(ShopParty.Clients[1], Assert.Single(ShopBook.Documents).Party);
        Assert.Same(Assert.Single(ShopBook.Expenses), ShopBook.Money.Single(m => m.Kind == MoneyKind.Expense).Source);
    }

    [Fact]
    public async Task Goods_not_delivered_stay_in_stock_until_they_are_handed_over()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle(5m);
        var sale = await Sell(await NewClient(), 1600m, new TradeLine(article, 2m, 800m, 0m, delivered: false));
        Assert.Equal(5m, article.Stock);

        await Saved(ShopDesk.DeliverAsync(sale.Lines[0]));

        Assert.True(sale.Lines[0].Delivered);
        Assert.Equal(3m, article.Stock);
    }

    [Theory]
    [InlineData(true, 0, -800)]
    [InlineData(false, 800, 0)]
    public async Task A_customer_return_is_paid_back_or_goes_on_the_account(bool refunded, int balance, int money)
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(5m), await NewClient());
        await Saved(ShopDesk.MoveSafeAsync(5000m, string.Empty));
        var back = await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.CustomerReturn, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) }) { Refunded = refunded }));

        Assert.Equal(6m, article.Stock);
        Assert.Equal(balance, client.Balance);
        Assert.Equal(money, ShopBook.Money.Where(m => m.Source == back).Sum(m => m.Amount));
    }

    [Fact]
    public async Task A_purchase_averages_the_cost_and_the_unpaid_part_becomes_a_debt()
    {
        using var shop = await OpenAsync();
        var (article, supplier) = (await NewArticle(10m), await NewSupplier());
        await Saved(ShopDesk.MoveSafeAsync(5000m, string.Empty));
        await Saved(Buy(supplier, "A1", 1000m, new TradeLine(article, 30m, 900m, 700m)));

        Assert.Equal(40m, article.Stock);
        Assert.Equal(650m, article.Cost);
        Assert.Equal(700m, article.LastCost);
        Assert.Equal(900m, article.Price);
        Assert.Equal(20000m, supplier.Balance);
        Assert.Equal(Texts.Get("Err.already_used"), (await Buy(supplier, "A1", 0m, new TradeLine(article, 1m, 900m, 700m))).Problem);
    }

    [Fact]
    public async Task The_last_line_of_an_account_is_always_the_balance_now()
    {
        using var shop = await OpenAsync();
        var (article, client, supplier) = (await NewArticle(100m), await NewClient(-250m), await NewSupplier());
        var account = await NewAccount();
        await Saved(ShopDesk.MoveSafeAsync(5000m, string.Empty));
        await Sell(client, 300m, new TradeLine(article, 2m, 800m, 0m));
        await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = client, Amount = 400m, Mode = Cash }));
        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.CustomerReturn, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) })));
        await Saved(ShopDesk.CancelAsync(await Sell(client, 0m, new TradeLine(article, 9m, 800m, 0m))));
        var purchase = await SavedDocument(Buy(supplier, "T2", 500m, new TradeLine(article, 10m, 900m, 700m)));
        await Saved(ReturnTo(purchase, 1m));
        await Saved(ShopDesk.MoveBankAsync(account, null, 9000m, Cash, DateTime.Now, string.Empty));
        await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = supplier, Amount = 1000m, Mode = Cheque, PieceNumber = "7" }, account));

        Assert.Equal(-250m - 1300m + 400m + 800m, client.Balance);
        Assert.Equal(7000m - 500m - 700m - 1000m, supplier.Balance);
        Assert.Equal(client.Balance, ShopBook.Statement(client, true).Last().Balance);
        Assert.Equal(supplier.Balance, ShopBook.Statement(supplier, false).Last().Balance);
    }

    [Fact]
    public async Task The_stock_window_adds_up_to_the_quantity_on_hand_even_after_a_count()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle(20m);
        await Sell(await NewClient(), 1600m, new TradeLine(article, 2m, 800m, 0m));
        await Saved(ShopDesk.CountAsync(new[] { article }, 15m, "Casse", string.Empty));

        var level = Assert.Single(StockLevel.All(DateTime.Today));
        Assert.Equal(20m, level.In);
        Assert.Equal(5m, level.Out);
        Assert.Equal(15m, article.Stock);
        Assert.Equal(article.Stock, level.Quantity);
    }

    [Fact]
    public async Task Several_notes_make_one_invoice_that_keeps_the_client_as_it_was()
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(10m), await NewClient());
        var notes = new[] { await Sell(client, 0m, new TradeLine(article, 1m, 5000m, 0m)), await Sell(client, 0m, new TradeLine(article, 1m, 3000m, 0m)) };
        var expected = ShopBook.NextInvoiceNumber();
        await Saved(ShopDesk.MakeInvoiceAsync(notes));
        var invoice = new SalesInvoice(notes);

        Assert.Equal(expected, invoice.Number);
        Assert.Equal((8000m, 1520m), (invoice.Net, invoice.Vat));
        Assert.Equal(-invoice.Gross, client.Balance);

        var renamed = client.Copy();
        renamed.Name = "Autre nom";
        await Saved(ShopDesk.SaveAsync(false, renamed));
        Assert.Equal("Autre nom", client.Name);
        Assert.Equal("Client", new SalesInvoice(notes).Party.Name);

        await Saved(ShopDesk.CancelAsync(invoice));
        Assert.NotEqual(expected, ShopBook.NextInvoiceNumber());
    }

    [Fact]
    public async Task A_sale_paid_and_invoiced_at_once_comes_back_with_both_numbers()
    {
        using var shop = await OpenAsync();
        var line = new TradeLine(await NewArticle(10m), 1.5m, 1000.35m, 0m);
        var asked = new TradeDocument(TradeKind.Sale, null, await NewClient(), new[] { line }) { Mode = Cash };
        asked.Vat = ShopTaxes.Vat(new[] { new TaxedAmount(asked.Net, 19m) });
        asked.Stamp = ShopTaxes.Stamp(asked.Net + asked.Vat);
        asked.Paid = asked.Gross;
        var sale = await SavedDocument(ShopDesk.RecordAsync(asked, wantsInvoice: true));

        Assert.NotNull(sale.InvoiceNumber);
        Assert.Equal((asked.Gross, asked.Vat, asked.Stamp), (sale.Gross, sale.Vat, sale.Stamp));
        Assert.Equal(0m, sale.Party.Balance);
    }

    [Fact]
    public async Task A_cheque_goes_in_the_bank_book_and_leaves_it_when_the_sale_is_cancelled()
    {
        using var shop = await OpenAsync();
        var account = await NewAccount();
        var client = await NewClient();
        var sale = await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, client, new[] { new TradeLine(await NewArticle(5m), 1m, 1000m, 0m) })
        {
            Paid = 1000m, Mode = Cheque, Account = account, PieceNumber = "CHQ 7",
        }));

        var line = Assert.Single(ShopBook.Bank);
        Assert.Equal((1000m, "CHQ 7"), (line.Amount, line.PieceNumber));
        await Saved(ShopDesk.CancelAsync(sale));
        Assert.Empty(ShopBook.Bank);

        var payment = ShopBook.MoneyWith(await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = client, Amount = 50m, Mode = Cheque, PieceNumber = "V1" }, account)));
        Assert.Same(payment, Assert.Single(ShopBook.Bank).Source);
        await Saved(ShopDesk.CancelPaymentAsync(payment));
        Assert.Empty(ShopBook.Bank);
    }

    [Fact]
    public async Task A_supplier_return_cannot_exceed_what_was_received_and_is_still_there()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle(0m);
        var purchase = await SavedDocument(Buy(await NewSupplier(), "T4", 0m, new TradeLine(article, 10m, 900m, 700m)));
        Assert.Equal(10m, PurchaseLists.Returnable(purchase.Lines[0]));

        await Saved(ReturnTo(purchase, 4m));
        Assert.Equal(6m, PurchaseLists.Returnable(purchase.Lines[0]));

        await Saved(ShopDesk.CountAsync(new[] { article }, 2m, "Casse", string.Empty));
        Assert.Equal(2m, PurchaseLists.Returnable(purchase.Lines[0]));
    }

    [Fact]
    public async Task A_refused_change_leaves_the_screens_as_they_were_and_says_why()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle(5m);
        var copy = article.Copy();
        (copy.Name, copy.Price) = (string.Empty, 1m);
        Assert.Equal(Texts.Get("Err.invalid_field"), (await ShopDesk.SaveAsync(copy)).Problem);
        Assert.Equal(800m, article.Price);

        var walkIn = new TradeDocument(TradeKind.Sale, null, ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 800m, 0m) });
        Assert.Equal(Texts.Get("Err.unpaid_needs_customer"), (await ShopDesk.RecordAsync(walkIn)).Problem);
        Assert.Empty(ShopBook.Documents);
        Assert.Equal(5m, article.Stock);
    }

    [Fact]
    public async Task The_credit_code_is_checked_by_the_service_and_never_comes_back()
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(5m), await NewClient());
        await Saved(ShopDesk.SaveWithCodeAsync(client.Copy(), "2468"));
        Assert.True(client.HasCreditCode);
        Assert.Null(await SettingsStore.Current.SaveAsync(new Dictionary<string, string> { ["Credit"] = "2" }));

        TradeDocument Unpaid() => new(TradeKind.Sale, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) });
        Assert.Equal(Texts.Get("Err.credit_code_wrong"), (await ShopDesk.RecordAsync(Unpaid(), creditCode: "1111")).Problem);
        await Saved(ShopDesk.RecordAsync(Unpaid(), creditCode: "2468"));
        Assert.Equal(-800m, client.Balance);

        await Saved(ShopDesk.SaveWithCodeAsync(client.Copy(), string.Empty));
        Assert.False(client.HasCreditCode);
    }

    [Fact]
    public async Task Removed_articles_and_clients_leave_the_lists()
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(5m), await NewClient());
        await Saved(ShopDesk.RemoveAsync(article));
        await Saved(ShopDesk.RemoveAsync(client));
        Assert.Empty(ShopArticle.All);
        Assert.Equal(new[] { ShopParty.Anonymous }, ShopParty.Clients);
    }

    [Fact]
    public async Task A_quote_can_be_changed_and_keeps_its_number()
    {
        using var shop = await OpenAsync();
        var (article, client) = (await NewArticle(5m), await NewClient());
        var quote = await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Quote, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) })));
        var number = quote.Number;
        var again = await SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Quote, null, client, new[] { new TradeLine(article, 4m, 700m, 0m) }) { Id = quote.Id }));

        Assert.Same(quote, again);
        Assert.Equal((number, 2800m), (quote.Number, quote.Net));
        Assert.Equal(5m, article.Stock);
    }

    [Theory]
    [InlineData(100, 5)]
    [InlineData(30000, 300)]
    [InlineData(100000, 1500)]
    [InlineData(200000, 4000)]
    [InlineData(0, 0)]
    public void The_stamp_duty_follows_the_example_brackets(int gross, int stamp) => Assert.Equal(stamp, ShopTaxes.Stamp(gross));

    [Fact]
    public void Vat_inside_a_price_is_taken_out_and_not_added()
    {
        var sale = new TradeDocument(TradeKind.Sale, "X", new ShopParty("C", 0m), new[] { new TradeLine(new ShopArticle("T", "T", "A", "F", 1m, 800m, 500m), 1m, 1190m, 500m) }) { Vat = ShopTaxes.Vat(new[] { new TaxedAmount(1190m, 19m) }, isInside: true), IsTaxIncluded = true };

        Assert.Equal(190m, sale.Vat);
        Assert.Equal(1000m, sale.Net);
        Assert.Equal(1190m, sale.Gross);
    }

    [Theory]
    [InlineData("Day", "2026-12-25", true)]
    [InlineData("Day", "2026-12-24", false)]
    [InlineData("Month", "2026-12-31", true)]
    [InlineData("Month", "2026-11-30", false)]
    [InlineData("Year", "2026-01-01", true)]
    [InlineData("Year", "2025-12-31", false)]
    [InlineData("All", "1999-01-01", true)]
    [InlineData("Range", "2026-12-12", true)]
    [InlineData("Range", "2026-12-13", false)]
    public void A_period_holds_its_first_and_last_day(string kind, string day, bool expected)
    {
        var period = new ScreenPeriod((PeriodKind)Enum.Parse(typeof(PeriodKind), kind), new DateTime(2026, 12, 25), new DateTime(2026, 12, 12), new DateTime(2026, 12, 10));

        Assert.Equal(expected, period.Contains(DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture).AddHours(23)));
    }

    /// <summary>Draws every list with every choice of every filter, so a column, filter or total that fails is found without opening the window.</summary>
    [Fact]
    public async Task Every_list_can_be_drawn_with_every_filter()
    {
        using var shop = await OpenAsync();
        var (article, supplier, account) = (await NewArticle(50m), await NewSupplier(), await NewAccount());
        var partner = new ShopParty("Client", 0m) { Code = "CL9", TradePartner = supplier, TradeRegister = "1", TaxNumber = "2", TaxArticle = "3", StatisticsNumber = "4" };
        await Saved(ShopDesk.SaveAsync(false, partner));
        var client = ShopParty.Clients[1];
        await Saved(ShopDesk.MoveSafeAsync(5000m, string.Empty));
        await Saved(ShopDesk.SaveAsync(new ExpenseRecord { Date = DateTime.Now, Type = "Loyer", Recipient = "Exemple", Amount = 100m, Mode = Cash }));
        await Saved(ShopDesk.MoveBankAsync(account, null, 50m, Cash, DateTime.Now, string.Empty));
        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Order, null, supplier, new[] { ShopBook.LineOf(article, 1m) })));
        var sale = await Sell(client, 100m, new TradeLine(article, 2m, 800m, 0m));
        await Saved(ShopDesk.MakeInvoiceAsync(new[] { sale }));
        await Sell(client, 0m, new TradeLine(article, 1m, 800m, 0m, delivered: false));
        var credited = new TradeDocument(TradeKind.CustomerReturn, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) }) { SourceNumber = sale.Number };
        credited.Vat = ShopTaxes.Vat(credited.TaxedLines);
        await Saved(ShopDesk.RecordAsync(credited, true));
        await Saved(ShopDesk.SaveAsync(new TillFloat { Day = DateTime.Today, User = ShopBook.User, Amount = 100m }));
        await Saved(ShopDesk.CloseTillAsync(new TillClosing { Day = DateTime.Today, User = ShopBook.User, Float = 100m, Cash = ShopBook.CashOf(ShopBook.User, DateTime.Today), Counted = 90m }));
        await Saved(ShopDesk.RecordAsync(new TradeDocument(TradeKind.CustomerReturn, null, client, new[] { new TradeLine(article, 1m, 800m, 0m) })));
        await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = client, Amount = 10m, Mode = Cash }));
        var purchase = await SavedDocument(Buy(supplier, "A1", 100m, new TradeLine(article, 5m, 900m, 700m)));
        await Saved(ReturnTo(purchase, 1m));
        await Saved(ShopDesk.PayAsync(new MoneyEntry { Party = supplier, Amount = 10m, Mode = Cash }));
        await Saved(ShopDesk.CountAsync(new[] { article }, 40m, "Casse", string.Empty));
        var lists = new List<RecordListDefinition>
        {
            SalesLists.LinesOf(sale), PurchaseLists.History(), PurchaseLists.ReturnHistory(), ArticleLists.ReceiptsOf(article), StockLists.Global(), StockLists.Count(), StockLists.Trace(article),
            ArticleLists.Dictionary(), ArticleLists.Prices(), PartyLists.Clients(), PartyLists.Suppliers(), AccountLists.Statement(client, true), AccountLists.BarterStatement(client),
            MoneyLists.Expenses(), MoneyLists.Bank(), IntentLists.For(TradeKind.Order), IntentLists.For(TradeKind.Quote), HelpScreens.ActivityLog(),
        };
        lists.AddRange(SalesLists.History().Concat(StockLists.Movements()).Concat(AccountLists.All()).Concat(TillLists.All()).Concat(SoldLists.All()).Concat(ReceivedLists.All()));

        foreach (var list in lists)
        {
            var all = (list.RecordsIn?.Invoke(new ScreenPeriod(PeriodKind.All, DateTime.Today)) ?? list.Records()).ToList();
            Assert.True(all.Count > 0 || list.Key is "Quotes" or "RcvUnsold" or "RcvInvoiced", list.Key + " is empty");
            all.ForEach(r => list.DateOf?.Invoke(r));
            foreach (var filter in list.Filters)
            {
                Assert.InRange(filter.Selected, 0, filter.Options.Length - 1);
                for (var option = 0; option < filter.Options.Length; option++)
                {
                    var shown = filter.Apply(option, all).ToList();
                    Assert.All(shown, r => Assert.Equal(list.Columns.Count, new RecordRow(r, list.Columns).Cells.Count(c => c.Text != null)));
                    list.Totals.ForEach(t => Assert.NotNull(t.Value(shown)));
                }
            }
        }
    }

    [Fact]
    public async Task Imported_articles_need_a_name_must_be_new_and_are_saved()
    {
        using var shop = await OpenAsync();
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "designation", "CODE BARRE", "Prix de Vente", "Quantité", "Famille" },
            new[] { "Article importé", "C1", "12.5", "3", "Nouvelle" },
            new[] { "Même code", "c1", "1", "1", string.Empty },
            new[] { string.Empty, "x", "1", "1", string.Empty },
            new[] { "Sans code", string.Empty, "1", "1", string.Empty },
        };

        var read = SpreadsheetTransfer.ReadArticles(rows);
        Assert.Equal(new[] { "C1", "6001" }, read.Select(a => a.Code));
        await Saved(ShopDesk.SaveAsync(read.ToArray()));

        Assert.Equal((12.5m, 3m), (ShopArticle.Find("C1").Price, ShopArticle.Find("C1").Stock));
        Assert.Contains("Nouvelle", ShopBook.Families);
        Assert.Empty(SpreadsheetTransfer.ReadArticles(rows.Take(2).ToList()));
        Assert.Null(SpreadsheetTransfer.ReadArticles(new List<IReadOnlyList<string>> { new[] { "Autre" } }));
    }

    [Fact]
    public async Task The_client_list_sent_to_excel_can_be_imported_again()
    {
        using var shop = await OpenAsync();
        var rows = new List<IReadOnlyList<string>> { new[] { "Code", "Clients", "Villes", "Solde" }, new[] { "T9", "Client importé", "VILLE C", "-1 250.50" } };

        await Saved(ShopDesk.SaveAsync(false, SpreadsheetTransfer.ReadParties(rows, true).ToArray()));

        var client = ShopParty.Clients.Single(c => c.Name == "Client importé");
        Assert.Equal(("VILLE C", -1250.5m), (client.City, client.Balance));
        Assert.Empty(SpreadsheetTransfer.ReadParties(rows, true));
    }

    [Fact]
    public void A_payment_typed_as_it_is_shown_leaves_no_hidden_rest()
    {
        ShopSettings.Save(new Dictionary<string, string> { ["Decimals"] = "0" });
        try
        {
            Assert.Equal(9615.4m, ScreenAmounts.Typed("9 615", 9615.4m));
            Assert.Equal(9000m, ScreenAmounts.Typed("9 000", 9615.4m));
        }
        finally
        {
            ShopSettings.Load(Array.Empty<KeyValuePair<string, string>>());
        }
    }

    private static async Task<ShopArticle> NewArticle(decimal stock)
    {
        await Saved(ShopDesk.SaveAsync(new ShopArticle("T", "T", "Article de test", "Famille 1", stock, 800m, 500m)));
        return ShopArticle.All.Last();
    }

    private static async Task<ShopParty> NewClient(decimal opening = 0m)
    {
        await Saved(ShopDesk.SaveAsync(false, new ShopParty("Client", 0m) { Code = "CL1", OpeningBalance = opening, TradeRegister = "1", TaxNumber = "2", TaxArticle = "3", StatisticsNumber = "4" }));
        return ShopParty.Clients.Last();
    }

    private static async Task<ShopParty> NewSupplier()
    {
        await Saved(ShopDesk.SaveAsync(true, new ShopParty("Fournisseur", 0m) { Code = "FR1" }));
        return ShopParty.Suppliers[0];
    }

    private static async Task<BankAccount> NewAccount()
    {
        await Saved(ShopDesk.SaveAsync(new BankAccount { Bank = "Banque", Number = "1", Address = string.Empty }));
        return ShopBook.Accounts.Last();
    }

    private static Task<TradeDocument> Sell(ShopParty client, decimal paid, params TradeLine[] lines) =>
        SavedDocument(ShopDesk.RecordAsync(new TradeDocument(TradeKind.Sale, null, client, lines) { Paid = paid, Mode = Cash }));

    private static Task<ShopResult> Buy(ShopParty supplier, string number, decimal paid, params TradeLine[] lines) =>
        ShopDesk.RecordAsync(new TradeDocument(TradeKind.Purchase, number, supplier, lines) { Paid = paid, Mode = Cash });

    private static Task<ShopResult> ReturnTo(TradeDocument purchase, decimal quantity) =>
        ShopDesk.RecordAsync(new TradeDocument(TradeKind.SupplierReturn, null, purchase.Party, new[] { new TradeLine(purchase.Lines[0].Article, quantity, purchase.Lines[0].Price, purchase.Lines[0].Cost) }) { SourceNumber = purchase.Number });
}
