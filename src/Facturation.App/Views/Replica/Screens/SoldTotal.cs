using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What was sold of one article in a period, less what was brought back.</summary>
internal sealed class SoldTotal
{
    private SoldTotal(ShopArticle article, IReadOnlyCollection<TradeLine> lines, decimal turnoverOfAll)
    {
        Article = article;
        Sold = lines.Where(l => !IsReturn(l)).Sum(l => l.Quantity);
        Returned = lines.Where(IsReturn).Sum(l => l.Quantity);
        Turnover = lines.Sum(NetOf);
        Cost = lines.Sum(CostOf);
        Share = turnoverOfAll == 0 ? 0m : decimal.Round(Turnover * 100m / turnoverOfAll, 2);
    }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>The quantity sold.</summary>
    public decimal Sold { get; }

    /// <summary>The quantity brought back.</summary>
    public decimal Returned { get; }

    /// <summary>What the client kept.</summary>
    public decimal Kept => Sold - Returned;

    /// <summary>The sales without tax, after discounts and returns.</summary>
    public decimal Turnover { get; }

    /// <summary>What the goods had cost.</summary>
    public decimal Cost { get; }

    /// <summary>What was earned.</summary>
    public decimal Profit => Turnover - Cost;

    /// <summary>The part of the whole turnover, in percent.</summary>
    public decimal Share { get; }

    /// <summary>One total per article.</summary>
    internal static IReadOnlyList<SoldTotal> Of(IEnumerable<TradeLine> lines)
    {
        var all = lines.ToList();
        var turnover = all.Sum(NetOf);
        return all.GroupBy(l => l.Article).Select(g => new SoldTotal(g.Key, g.ToList(), turnover)).ToList();
    }

    /// <summary>True for goods a client brought back.</summary>
    internal static bool IsReturn(TradeLine line) => line.Document.Kind == TradeKind.CustomerReturn;

    /// <summary>The amount without tax after the note's discount, below zero for goods brought back.</summary>
    internal static decimal NetOf(TradeLine line) => (IsReturn(line) ? -1 : 1) * line.Document.NetOf(line);

    /// <summary>What the goods had cost, below zero for goods brought back.</summary>
    internal static decimal CostOf(TradeLine line) => (IsReturn(line) ? -1 : 1) * line.Quantity * line.Cost;

    /// <summary>What the line earned.</summary>
    internal static decimal ProfitOf(TradeLine line) => NetOf(line) - CostOf(line);
}
