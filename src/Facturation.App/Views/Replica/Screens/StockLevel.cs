using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What entered, left and remained of one article up to the end of a day.</summary>
internal sealed class StockLevel
{
    /// <summary>Computes the figures.</summary>
    private StockLevel(ShopArticle article, IEnumerable<StockMovement> movements)
    {
        Article = article;
        var moves = movements.ToList();
        In = article.OpeningStock + moves.Where(m => m.Quantity > 0).Sum(m => m.Quantity);
        Out = -moves.Where(m => m.Quantity < 0).Sum(m => m.Quantity);
    }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>Everything that entered, with the quantity at the start.</summary>
    public decimal In { get; }

    /// <summary>Everything that left.</summary>
    public decimal Out { get; }

    /// <summary>What remained.</summary>
    public decimal Quantity => In - Out;

    /// <summary>What the stock was worth at the end of a day, at the purchase prices of now.</summary>
    internal static decimal ValueAt(DateTime day) => All(day).Sum(l => l.Quantity * l.Article.Cost);

    /// <summary>Every article of the stock at the end of a day. The movements are read once for all of them.</summary>
    internal static IEnumerable<StockLevel> All(DateTime day)
    {
        var moves = ShopBook.Movements().Where(m => m.Date.Date <= day.Date).ToLookup(m => m.Article);
        return ShopArticle.All.Where(a => a.IsCounted).Select(a => new StockLevel(a, moves[a])).ToList();
    }
}

/// <summary>What entered and left of one article during a period.</summary>
internal sealed class StockCardLine
{
    /// <summary>Computes the figures.</summary>
    private StockCardLine(ShopArticle article, IEnumerable<StockMovement> movements)
    {
        Article = article;
        var moves = movements.ToList();
        In = moves.Where(m => m.Quantity > 0).Sum(m => m.Quantity);
        Out = -moves.Where(m => m.Quantity < 0).Sum(m => m.Quantity);
    }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>What entered.</summary>
    public decimal In { get; }

    /// <summary>What left.</summary>
    public decimal Out { get; }

    /// <summary>Every article of the stock over a period. The movements are read once for all of them.</summary>
    internal static IEnumerable<StockCardLine> All(ScreenPeriod period)
    {
        var moves = ShopBook.Movements().Where(m => period.Contains(m.Date)).ToLookup(m => m.Article);
        return ShopArticle.All.Where(a => a.IsCounted).Select(a => new StockCardLine(a, moves[a])).ToList();
    }
}
