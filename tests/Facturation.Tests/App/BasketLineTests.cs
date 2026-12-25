using Facturation.App.Views.Replica;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The arithmetic and the texts of the lines shown on the sale, return and purchase screens.</summary>
[Collection("ShopBook")]
public sealed class BasketLineTests
{
    private static readonly ShopArticle Article = new("6001", "REF-001", "Article", "F", 10m, 8000m, 5000m);

    [Fact]
    public void A_sale_line_multiplies_the_price_asked_by_the_quantity()
    {
        var line = new SaleLine(Article, false) { Quantity = 2.5m, UnitPrice = 7200m };

        Assert.Equal(18000m, line.Total);
        Assert.Equal("18 000.00", line.TotalText);
        Assert.Equal("2.5", line.QuantityText);
    }

    [Fact]
    public void A_returned_article_counts_backwards()
    {
        var line = new SaleLine(Article, true);

        Assert.Equal(-8000m, line.Total);
        Assert.Equal("-8 000.00", line.TotalText);
        Assert.Equal("-1", line.QuantityText);
        Assert.Equal("Ret", line.DeliveredText);
    }

    [Theory]
    [InlineData(500, 650, "30")]
    [InlineData(300, 400, "33.33")]
    [InlineData(500, 400, "-20")]
    [InlineData(0, 400, "")]
    public void A_purchase_line_shows_the_margin_over_the_purchase_price(int cost, int price, string expected)
    {
        var line = new PurchaseLine(Article, 10m, cost, price);

        Assert.Equal(expected, line.MarginText);
        Assert.Equal(10m * cost, line.Total);
    }

    [Fact]
    public void An_unknown_or_empty_code_finds_no_article()
    {
        Assert.Null(ShopArticle.Find("0000"));
        Assert.Null(ShopArticle.Find(string.Empty));
        Assert.Null(ShopArticle.Find(null));
    }
}
