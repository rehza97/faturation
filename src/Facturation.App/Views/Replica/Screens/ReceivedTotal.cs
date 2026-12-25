using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What was bought and sent back of one article, from one supplier or on one day.</summary>
internal sealed class ReceivedTotal
{
    private readonly IReadOnlyList<TradeLine> _bought;

    /// <summary>Adds the lines up.</summary>
    /// <param name="name">The article, supplier or day.</param>
    /// <param name="lines">Lines of purchases and of returns to suppliers.</param>
    public ReceivedTotal(string name, IEnumerable<TradeLine> lines)
    {
        var all = lines.OrderBy(l => l.Document.Date).ToList();
        _bought = all.Where(l => !IsReturn(l)).ToList();
        Name = name;
        Article = all[0].Article;
        Day = all[0].Document.Date.Date;
        Received = _bought.Sum(l => l.Quantity);
        Returned = all.Where(IsReturn).Sum(l => l.Quantity);
        Amount = all.Sum(AmountOf);
    }

    /// <summary>The article, supplier or day.</summary>
    public string Name { get; }

    /// <summary>The article, when the lines are all of the same one.</summary>
    public ShopArticle Article { get; }

    /// <summary>The first day.</summary>
    public DateTime Day { get; }

    /// <summary>The number of purchases.</summary>
    public int Receipts => _bought.Select(l => l.Document).Distinct().Count();

    /// <summary>The quantity bought.</summary>
    public decimal Received { get; }

    /// <summary>The quantity sent back.</summary>
    public decimal Returned { get; }

    /// <summary>What was kept.</summary>
    public decimal Kept => Received - Returned;

    /// <summary>What it cost, less what was sent back.</summary>
    public decimal Amount { get; }

    /// <summary>The lowest purchase price.</summary>
    public decimal Lowest => _bought.Count == 0 ? 0m : _bought.Min(l => l.Cost);

    /// <summary>The highest purchase price.</summary>
    public decimal Highest => _bought.Count == 0 ? 0m : _bought.Max(l => l.Cost);

    /// <summary>The last purchase price.</summary>
    public decimal Last => _bought.Count == 0 ? 0m : _bought[_bought.Count - 1].Cost;

    /// <summary>The average purchase price of the quantity bought.</summary>
    public decimal Average => Received == 0 ? 0m : _bought.Sum(AmountOf) / Received;

    /// <summary>True for goods that went back to the supplier.</summary>
    internal static bool IsReturn(TradeLine line) => line.Document.Kind == TradeKind.SupplierReturn;

    /// <summary>The quantity, below zero for goods that went back.</summary>
    internal static decimal QuantityOf(TradeLine line) => IsReturn(line) ? -line.Quantity : line.Quantity;

    /// <summary>The purchase amount, below zero for goods that went back.</summary>
    internal static decimal AmountOf(TradeLine line) => (IsReturn(line) ? -1 : 1) * ShopTaxes.Line(line.Quantity, line.Cost);
}
