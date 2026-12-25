using System;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Every change of a price leaves the old and the new one, who did it and why.</summary>
public sealed class PriceHistoryTests : IDisposable
{
    private readonly ShopHarness _shop = new();

    [Fact]
    public void A_price_typed_on_the_article_leaves_the_old_and_the_new_one()
    {
        var id = _shop.AddArticle();
        Assert.Empty(_shop.Read().Prices);

        Change(id, a => (a.PriceMinor, a.DiscountScaled, a.TaxRateScaled) = (900_000, 1000, 900));

        var line = Assert.Single(_shop.Read().Prices);
        Assert.Equal((id, 800_000L, 900_000L, 0L, 1000L, 1900L, 900L), (line.ArticleId, line.PriceBeforeMinor, line.PriceAfterMinor, line.DiscountBeforeScaled, line.DiscountAfterScaled, line.TaxRateBeforeScaled, line.TaxRateAfterScaled));
        Assert.Equal((SecurityHarness.OwnerName, string.Empty), (line.UserName, line.Source));
    }

    [Fact]
    public void A_change_that_touches_no_price_leaves_nothing()
    {
        var id = _shop.AddArticle();

        Change(id, a => a.Label = "Other name");
        _shop.Do("RecordDocument", ShopHarness.Doc("Sale", null, id, 1000, paid: 800_000));

        Assert.Empty(_shop.Read().Prices);
    }

    [Fact]
    public void A_purchase_leaves_one_line_with_its_number_and_its_cancellation_another()
    {
        var (id, supplier) = (_shop.AddArticle(), _shop.AddParty("Supplier", isSupplier: true));

        var purchase = _shop.Do("RecordDocument", ShopHarness.Doc("Purchase", supplier, id, 5000, price: 950_000, cost: 600_000, number: "A1"));
        var line = Assert.Single(_shop.Read().Prices);
        Assert.Equal(("A1", 800_000L, 950_000L, 500_000L), (line.Source, line.PriceBeforeMinor, line.PriceAfterMinor, line.CostBeforeMinor));
        Assert.Equal(_shop.Article(id).CostMinor, line.CostAfterMinor);

        _shop.Do("CancelDocument", new RowPayload { Id = purchase });
        var last = _shop.Read().Prices.OrderBy(p => p.ChangeNo).Last();
        Assert.Equal(("A1", 500_000L), (last.Source, last.CostAfterMinor));
        Assert.Equal(2, _shop.Read().Prices.Count);
    }

    [Fact]
    public void A_refused_change_leaves_nothing()
    {
        var id = _shop.AddArticle();
        var row = _shop.Article(id);
        row.PriceMinor = -1;

        _shop.Refuse("SaveArticles", new SaveArticlesPayload { Items = { row } });

        Assert.Empty(_shop.Read().Prices);
    }

    [Fact]
    public void The_database_refuses_to_change_or_remove_a_line()
    {
        Change(_shop.AddArticle(), a => a.PriceMinor = 1);

        Assert.Throws<SqliteException>(() => _shop.Security.Scalar("UPDATE price_change SET user_name='x'"));
        Assert.Throws<SqliteException>(() => _shop.Security.Scalar("DELETE FROM price_change"));
    }

    [Fact]
    public void Only_somebody_who_may_read_the_activity_log_receives_it_and_costs_need_their_own_right()
    {
        Change(_shop.AddArticle(), a => (a.PriceMinor, a.CostMinor) = (900_000, 1));

        Assert.Empty(_shop.Read(actor: new ActorContext(Guid.NewGuid(), Role.Cashier, Array.Empty<string>())).Prices);
        var line = Assert.Single(_shop.Read(actor: new ActorContext(Guid.NewGuid(), Role.Cashier, new[] { RightsCatalog.ActivityLog })).Prices);
        Assert.Equal((900_000L, 0L, 0L), (line.PriceAfterMinor, line.CostBeforeMinor, line.CostAfterMinor));
    }

    public void Dispose() => _shop.Dispose();

    private void Change(string id, Action<ArticleRow> change)
    {
        var row = _shop.Article(id);
        change(row);
        _shop.Do("SaveArticles", new SaveArticlesPayload { Items = { row } });
    }
}
