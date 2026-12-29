using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.App.Resources;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Settings;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>What the choice "small shop" changes, and prices that already hold the VAT.</summary>
[Collection("ShopBook")]
public sealed class SmallShopTests : IDisposable
{
    public SmallShopTests() => Reset();

    public void Dispose() => Reset();

    private static void Reset() => ShopSettings.Load(Array.Empty<KeyValuePair<string, string>>());

    [Fact]
    public void Every_value_it_sets_is_a_setting_that_accepts_it() =>
        Assert.All(SmallShop.Values, v => Assert.True(SettingsCatalog.Find(v.Key)?.Accepts(v.Value) == true, v.Key));

    [Fact]
    public void The_other_settings_follow_only_when_the_kind_of_shop_changes()
    {
        var values = SmallShop.UsualValues.ToDictionary(v => v.Key, v => v.Value);
        values[SmallShop.Setting] = "1";
        SettingsScreen.FollowKindOfShop(values);
        Assert.Equal(SmallShop.Values.OrderBy(v => v.Key), values.OrderBy(v => v.Key));

        ShopSettings.Save(values);
        values["PrintTicket"] = "1"; // the owner's own choice afterwards stays
        SettingsScreen.FollowKindOfShop(values);
        Assert.Equal("1", values["PrintTicket"]);

        values[SmallShop.Setting] = "0";
        SettingsScreen.FollowKindOfShop(values);
        Assert.Equal("0", values["NotePrice"]);
        Assert.Equal("1", values["NoteAfterSale"]);
    }

    [Fact]
    public void A_small_shop_takes_goods_back_without_a_photo()
    {
        var basket = new Facturation.App.Views.Replica.Photos.PhotoBasket(new[] { new ShopArticle("9001", "R9001", "Article", "F", 10m, 119m, 80m) });
        Assert.NotNull(basket.Missing);

        ShopSettings.Save(SmallShop.Values);

        Assert.Null(basket.Missing);
    }

    [Fact]
    public void A_price_that_holds_the_vat_never_gets_it_twice()
    {
        var article = new ShopArticle("9001", "R9001", "Article", "F", 10m, 119m, 80m) { VatRate = 19m };
        Assert.Equal((141.61m, 119m), (article.PriceWithVat, article.PriceWithoutVat));
        Assert.Equal("Prix U. HT", PriceTextExtension.For("Sale2.ColPrice"));
        Assert.Equal("48.75", new PurchaseLine(article, 1m, 80m, 119m).MarginText);

        ShopSettings.Save(SmallShop.Values);
        ShopSettings.Save(new Dictionary<string, string> { ["ShowTtc"] = "1" });
        Assert.Equal((119m, 100m), (article.PriceWithVat, article.PriceWithoutVat));
        Assert.Equal("119.00 DA", article.SalePriceText);
        Assert.Equal("Prix U. TTC", PriceTextExtension.For("Sale2.ColPrice"));
        Assert.Equal("25", new PurchaseLine(article, 1m, 80m, 119m).MarginText);
        Assert.Equal(119m, ShopTaxes.ToCatalogue(100m, 19m));
    }
}
