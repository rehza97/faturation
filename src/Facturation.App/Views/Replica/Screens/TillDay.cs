using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The money of one day, added up by what it was for.</summary>
internal sealed class TillDay
{
    private readonly ILookup<MoneyKind, decimal> _amounts;

    /// <summary>Adds up some movements of money.</summary>
    /// <param name="day">The day.</param>
    /// <param name="money">The movements.</param>
    public TillDay(DateTime day, IEnumerable<MoneyEntry> money)
    {
        var all = money.ToList();
        Day = day;
        _amounts = all.ToLookup(m => m.Kind, m => m.Amount);
        Cash = all.Where(m => m.Mode == MoneyLists.Modes[0]).Sum(m => m.Amount);
        Balance = all.Sum(m => m.Amount);
    }

    /// <summary>The day.</summary>
    public DateTime Day { get; }

    /// <summary>What clients paid, at once and later.</summary>
    public decimal FromClients => Of(MoneyKind.Sale) + Of(MoneyKind.ClientPayment);

    /// <summary>All that moved, in cash and otherwise.</summary>
    public decimal Balance { get; }

    /// <summary>The part in cash.</summary>
    public decimal Cash { get; }

    /// <summary>What moved for one reason; below zero for money that went out.</summary>
    public decimal Of(MoneyKind kind) => _amounts[kind].Sum();

    /// <summary>One line per day, newest first.</summary>
    internal static IEnumerable<TillDay> All() => ShopBook.Money.GroupBy(m => m.Date.Date).OrderByDescending(g => g.Key).Select(g => new TillDay(g.Key, g));
}
