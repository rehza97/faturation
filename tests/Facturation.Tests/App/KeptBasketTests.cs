using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Baskets;
using Facturation.App.Views.Replica.Screens;
using Facturation.Platform.Logging;
using Xunit;
using static Facturation.Tests.Support.LiveShop;

namespace Facturation.Tests.App;

/// <summary>An unfinished basket survives a closed program, and never becomes a second sale.</summary>
[Collection("ShopBook")]
public sealed class KeptBasketTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "baskets-" + Guid.NewGuid().ToString("N"))).FullName;

    private BasketFile File => new(_folder, NullLog.Instance);

    [Fact]
    public async Task A_basket_comes_back_as_it_was_left()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle("6001", 1000m);
        Assert.Null(await Problem(ShopDesk.SaveAsync(false, new ShopParty("Client 1", 0m) { Code = "C1" })));
        var client = ShopParty.Clients.Single(c => c.Name == "Client 1");
        var basket = new Basket { Client = client, Discount = 50m };
        basket.Lines.Add(new SaleLine(article, false) { Quantity = 2.5m, UnitPrice = 900m, Delivered = false });

        var (back, notes) = Reopen(basket);

        Assert.Empty(notes);
        Assert.Equal((client, 50m), (back.Client, back.Discount));
        var line = Assert.Single(back.Lines);
        Assert.Equal((article, 2.5m, 900m, false), (line.Article, line.Quantity, line.UnitPrice, line.Delivered));
    }

    [Fact]
    public async Task Only_a_price_nobody_typed_follows_the_price_list()
    {
        using var shop = await OpenAsync();
        var (listed, agreed) = (await NewArticle("6001", 1000m), await NewArticle("6002", 1000m));
        var basket = new Basket();
        basket.Lines.Add(new SaleLine(listed, false));
        basket.Lines.Add(new SaleLine(agreed, false) { UnitPrice = 900m });
        File.Save(ShopBook.User, new SavedBaskets { Baskets = { basket.ToSaved() } });
        await SetPrice(listed, 1200m);
        await SetPrice(agreed, 1200m);

        var back = new Basket();
        var notes = back.Restore(File.Load(ShopBook.User).Baskets.Single());

        Assert.Equal(new[] { 1200m, 900m }, back.Lines.Select(l => l.UnitPrice));
        Assert.Contains(listed.Name, Assert.Single(notes));
    }

    [Fact]
    public async Task A_sale_saved_just_before_the_program_stopped_is_not_offered_again()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle("6001", 1000m);
        var basket = new Basket { SaleMoment = DateTime.Now };
        basket.Lines.Add(new SaleLine(article, false));

        // The program stops before the service has saved the sale: the basket comes back.
        Assert.Single(Reopen(basket).Basket.Lines);

        var sale = new TradeDocument(TradeKind.Sale, null, ShopParty.Anonymous, new[] { new TradeLine(article, 1m, 1000m, 0m) }) { Date = basket.SaleMoment.Value, Paid = 1000m, Mode = MoneyLists.Modes[0] };
        var saved = await SavedDocument(ShopDesk.RecordAsync(sale));

        // The program stops after it: the basket is empty and the number of the sale is said.
        var (back, notes) = Reopen(basket);
        Assert.Empty(back.Lines);
        Assert.Contains(saved.Number, Assert.Single(notes));
    }

    [Fact]
    public async Task An_article_that_is_gone_is_left_out()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle("6001", 1000m);
        var basket = new Basket();
        basket.Lines.Add(new SaleLine(article, false));
        var kept = basket.ToSaved();
        Assert.Null(await Problem(ShopDesk.RemoveAsync(article)));

        var back = new Basket();
        Assert.Single(back.Restore(kept));
        Assert.Empty(back.Lines);
    }

    [Fact]
    public void Each_person_has_their_own_baskets_and_a_broken_file_is_no_basket()
    {
        File.Save("amina", new SavedBaskets { Current = 2 });

        Assert.Equal(2, File.Load("Amina").Current);
        Assert.Null(File.Load("karim"));
        System.IO.File.WriteAllText(Directory.GetFiles(_folder).Single(), "{\"Current\":1,\"Bask");
        Assert.Null(File.Load("amina"));
    }

    [Fact]
    public async Task The_screens_show_the_old_and_the_new_price()
    {
        using var shop = await OpenAsync();
        var article = await NewArticle("6001", 1000m);
        await SetPrice(article, 1200m);

        var change = Assert.Single(ShopBook.PriceChanges);
        Assert.Equal((article, (1000m, 1200m), true), (change.Article, change.Price, change.IsVisible));
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private static async Task<ShopArticle> NewArticle(string code, decimal price)
    {
        Assert.Null(await Problem(ShopDesk.SaveAsync(new ShopArticle(code, "REF-" + code, "Article " + code, "F", 10m, price, 500m))));
        return ShopArticle.Find(code);
    }

    private static async Task SetPrice(ShopArticle article, decimal price)
    {
        var changed = article.Copy();
        changed.Price = price;
        Assert.Null(await Problem(ShopDesk.SaveAsync(changed)));
    }

    private static async Task<string> Problem(Task<Facturation.App.Services.ShopResult> change) => (await change).Problem;

    private (Basket Basket, System.Collections.Generic.IReadOnlyList<string> Notes) Reopen(Basket basket)
    {
        File.Save(ShopBook.User, new SavedBaskets { Baskets = { basket.ToSaved() } });
        var back = new Basket();
        return (back, back.Restore(File.Load(ShopBook.User).Baskets.Single()));
    }
}
