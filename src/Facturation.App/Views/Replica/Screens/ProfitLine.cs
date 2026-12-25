using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What one sale, return or expense adds to the profit.</summary>
internal sealed class ProfitLine
{
    /// <summary>When.</summary>
    public DateTime Date { get; private set; }

    /// <summary>What it is.</summary>
    public string What { get; private set; }

    /// <summary>The number.</summary>
    public string Number { get; private set; }

    /// <summary>The client, or who received the expense.</summary>
    public string Name { get; private set; }

    /// <summary>The sale without tax.</summary>
    public decimal Turnover { get; private set; }

    /// <summary>What the goods had cost.</summary>
    public decimal Cost { get; private set; }

    /// <summary>The expense.</summary>
    public decimal Expense { get; private set; }

    /// <summary>What remains.</summary>
    public decimal Profit => Turnover - Cost - Expense;

    /// <summary>Every line, newest first. A return counts below zero.</summary>
    internal static IEnumerable<ProfitLine> All()
    {
        var sales = ShopBook.Documents.Where(d => !d.Cancelled && (d.Kind is TradeKind.Sale or TradeKind.CustomerReturn)).Select(d =>
        {
            var sign = d.Kind == TradeKind.Sale ? 1 : -1;
            return new ProfitLine
            {
                Date = d.Date,
                What = sign > 0 ? Texts.Get("Label.Vente") : Texts.Get("Label.Retour"),
                Number = d.Number,
                Name = d.Party.Name,
                Turnover = sign * d.Net,
                Cost = sign * d.Lines.Sum(l => l.Quantity * l.Cost),
            };
        });
        var expenses = ShopBook.Expenses.Select(e => new ProfitLine { Date = e.Date, What = e.Type, Number = e.Number.ToString(CultureInfo.InvariantCulture), Name = e.Recipient, Expense = e.Amount });
        return sales.Concat(expenses).OrderByDescending(l => l.Date);
    }
}
