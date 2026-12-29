using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What the shop did on one day. Cancelled documents do not count, as in every other total.</summary>
internal sealed class ShopDay
{
    private ShopDay(DateTime day, IReadOnlyCollection<TradeDocument> documents, IEnumerable<ProfitLine> profit)
    {
        var lines = profit.ToList();
        decimal Total(TradeKind kind) => documents.Where(d => d.Kind == kind).Sum(d => d.Gross);
        decimal Vat(TradeKind kind) => documents.Where(d => d.Kind == kind).Sum(d => d.Vat);
        Day = day;
        SaleCount = documents.Count(d => d.Kind == TradeKind.Sale);
        Sales = Total(TradeKind.Sale);
        ClientReturns = Total(TradeKind.CustomerReturn);
        SalesVat = Vat(TradeKind.Sale) - Vat(TradeKind.CustomerReturn);
        Purchases = Total(TradeKind.Purchase);
        SupplierReturns = Total(TradeKind.SupplierReturn);
        Expenses = lines.Sum(l => l.Expense);
        Profit = lines.Sum(l => l.Profit);
    }

    /// <summary>The day.</summary>
    public DateTime Day { get; }

    /// <summary>How many sales.</summary>
    public int SaleCount { get; }

    /// <summary>The sales, with VAT and stamp duty.</summary>
    public decimal Sales { get; }

    /// <summary>What clients brought back, with VAT.</summary>
    public decimal ClientReturns { get; }

    /// <summary>The VAT of the sales less the VAT of the returns.</summary>
    public decimal SalesVat { get; }

    /// <summary>The purchases, with VAT.</summary>
    public decimal Purchases { get; }

    /// <summary>What went back to suppliers, with VAT.</summary>
    public decimal SupplierReturns { get; }

    /// <summary>The general expenses.</summary>
    public decimal Expenses { get; }

    /// <summary>What the sales earned less the expenses.</summary>
    public decimal Profit { get; }

    /// <summary>One line per day on which something happened, newest first.</summary>
    internal static IEnumerable<ShopDay> All()
    {
        var documents = ShopBook.Documents.Where(d => !d.Cancelled && (d.Kind is TradeKind.Sale or TradeKind.CustomerReturn or TradeKind.Purchase or TradeKind.SupplierReturn)).ToLookup(d => d.Date.Date);
        var profit = ProfitLine.All().ToLookup(l => l.Date.Date);
        return documents.Select(g => g.Key).Union(profit.Select(g => g.Key)).OrderByDescending(day => day).Select(day => new ShopDay(day, documents[day].ToList(), profit[day]));
    }
}

/// <summary>The figures of each day on one page, for the owner and for a tax inspector.</summary>
internal static class OverviewLists
{
    /// <summary>One line per day.</summary>
    internal static RecordListDefinition Days() => new RecordListDefinition<ShopDay>("Overview", Texts.Get("Overview.Title"), ShopDay.All)
        .Dated(d => d.Day, PeriodKind.Month)
        .Column(Texts.Get("Label.Date"), 90, d => ScreenDates.Day(d.Day), HorizontalAlignment.Center)
        .Column(Texts.Get("Overview.SaleCount"), 90, d => d.SaleCount.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center)
        .Amount(Texts.Get("Overview.Sales"), 120, d => d.Sales)
        .Amount(Texts.Get("Overview.ClientReturns"), 120, d => d.ClientReturns)
        .Amount(Texts.Get("Overview.SalesVat"), 110, d => d.SalesVat)
        .Amount(Texts.Get("Overview.Purchases"), 120, d => d.Purchases)
        .Amount(Texts.Get("Overview.SupplierReturns"), 130, d => d.SupplierReturns)
        .Amount(Texts.Get("Label.FraisGeneraux"), 110, d => d.Expenses)
        .Amount(Texts.Get("Label.Benefice"), 110, d => d.Profit, d => ListTools.SignInk(d.Profit))
        .Sum(Texts.Get("Overview.Sales"), d => d.Sales, ListTools.Green)
        .Sum(Texts.Get("Overview.ClientReturns"), d => d.ClientReturns, ListTools.Red)
        .Sum(Texts.Get("Overview.SalesVat"), d => d.SalesVat)
        .Sum(Texts.Get("Overview.Purchases"), d => d.Purchases)
        .Sum(Texts.Get("Label.FraisGeneraux"), d => d.Expenses)
        .Sum(Texts.Get("Label.Benefice"), d => d.Profit, ListTools.Navy, true)
        .Total(Texts.Get("Overview.StockNow"), _ => ShopDocuments.Dinars(ShopArticle.All.Sum(a => a.Stock * a.Cost)))
        .Total(Texts.Get("Overview.CashNow"), _ => ShopDocuments.Dinars(MoneyLists.CashNow()));
}
