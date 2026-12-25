using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The reports on the articles that entered the shop. Goods sent back to a supplier are counted below zero.</summary>
internal static class ReceivedLists
{
    /// <summary>The eight reports, one tab each.</summary>
    internal static RecordListDefinition[] All() => new RecordListDefinition[] { Lines(), Statistics(), Suppliers(), Prices(), Days(), Unsold(), Invoiced(), StockLists.Journal() };

    /// <summary>Every line of a purchase, and of a return to a supplier, that still counts.</summary>
    internal static IEnumerable<TradeLine> Entries() =>
        ShopBook.Documents.Where(d => !d.Cancelled && (d.Kind is TradeKind.Purchase or TradeKind.SupplierReturn)).SelectMany(d => d.Lines);

    /// <summary>The articles bought in a period and never sold since they arrived.</summary>
    internal static IEnumerable<ReceivedTotal> UnsoldIn(ScreenPeriod period)
    {
        var lastSold = ShopBook.SoldLines.GroupBy(l => l.Article).ToDictionary(g => g.Key, g => g.Max(l => l.Document.Date));
        return ByArticle(period).Where(t => t.Received > 0 && !(lastSold.TryGetValue(t.Article, out var sold) && sold >= t.Day));
    }

    private static IEnumerable<ReceivedTotal> ByArticle(ScreenPeriod period) => Totals(period, l => l.Article, a => a.Name);

    private static IEnumerable<ReceivedTotal> Totals<TKey>(ScreenPeriod period, Func<TradeLine, TKey> key, Func<TKey, string> name) =>
        Entries().Where(l => period.Contains(l.Document.Date)).GroupBy(key).Select(g => new ReceivedTotal(name(g.Key), g));

    private static RecordListDefinition Lines() => LineList("RcvLines", "Received.Lines", Entries);

    private static RecordListDefinition Invoiced() =>
        LineList("RcvInvoiced", "Received.Invoiced", () => Entries().Where(l => !ReceivedTotal.IsReturn(l) && !string.IsNullOrEmpty(l.Document.InvoiceNumber)));

    private static RecordListDefinition<TradeLine> LineList(string key, string tab, Func<IEnumerable<TradeLine>> records) => new RecordListDefinition<TradeLine>(key, Texts.Get("Label.ArticlesEntres"), records)
        .OnTab(Texts.Get(tab))
        .Dated(l => l.Document.Date, PeriodKind.Month)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.DateArticle"), 0, (o, all) => o == 0 ? all.OrderByDescending(l => l.Document.Date) : all.OrderBy(l => l.Article.Name))
        .When(l => l.Document.Date)
        .Column(Texts.Get("Label.Ref"), 80, l => l.Article.Reference, HorizontalAlignment.Left, Ink)
        .Column(Texts.Get("Label.Designation"), 190, l => l.Name, HorizontalAlignment.Left, Ink)
        .Column(ShopSettings.Text("ClassName1"), 90, l => l.Article.Family)
        .Column(Texts.Get("Label.Fournisseurs"), 150, l => l.Document.Party.Name)
        .Column(Texts.Get("Label.NBon"), 66, l => l.Document.Number)
        .Column(Texts.Get("Label.NFact"), 66, l => l.Document.InvoiceNumber)
        .Quantity(Texts.Get("Label.Qte"), 60, ReceivedTotal.QuantityOf, Ink)
        .Amount(Texts.Get("Label.PrixDAchat"), 90, l => l.Cost)
        .Amount(Texts.Get("Label.PrixDeVente"), 90, l => l.Price)
        .Amount(Texts.Get("Label.Total"), 100, ReceivedTotal.AmountOf, Ink)
        .Explain(ListTools.Red, Texts.Get("Label.RetourFournisseur"))
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(ReceivedTotal.QuantityOf)))
        .Sum(Texts.Get("Label.TotalPrixDAchat"), ReceivedTotal.AmountOf, ListTools.Navy, true);

    private static RecordListDefinition Statistics() => WithAmounts(new RecordListDefinition<ReceivedTotal>("RcvStats", Texts.Get("Received.Statistics"))
        .OnTab(Texts.Get("Received.Statistics"))
        .ForPeriod(ByArticle, PeriodKind.Month)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Received.QuantityOrName"), 0, (o, all) => o == 0 ? all.OrderByDescending(t => t.Kept) : all.OrderBy(t => t.Name))
        .Column(Texts.Get("Label.Ref"), 90, t => t.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 240, t => t.Name));

    private static RecordListDefinition Suppliers() => WithAmounts(new RecordListDefinition<ReceivedTotal>("RcvSuppliers", Texts.Get("Received.BySupplier"))
        .OnTab(Texts.Get("Label.Fournisseur"))
        .ForPeriod(p => Totals(p, l => l.Document.Party, s => s.Name).OrderByDescending(t => t.Amount), PeriodKind.Month)
        .Column(Texts.Get("Label.Fournisseur"), 300, t => t.Name));

    private static RecordListDefinition Days() => WithAmounts(new RecordListDefinition<ReceivedTotal>("RcvDays", Texts.Get("Received.ByDay"))
        .OnTab(Texts.Get("Received.Day"))
        .ForPeriod(p => Totals(p, l => l.Document.Date.Date, d => ScreenDates.Day(d)).OrderByDescending(t => t.Day), PeriodKind.Month)
        .Column(Texts.Get("Received.Day"), 160, t => t.Name));

    private static RecordListDefinition Prices() => new RecordListDefinition<ReceivedTotal>("RcvPrices", Texts.Get("Received.PriceTitle"))
        .OnTab(Texts.Get("Label.PrixDAchat"))
        .ForPeriod(p => ByArticle(p).Where(t => t.Received > 0).OrderBy(t => t.Name), PeriodKind.Year)
        .Filter(Texts.Get("Label.Afficher"), Texts.Get("Received.AllOrChanged"), 0, (o, t) => o == 0 || t.Lowest != t.Highest)
        .Column(Texts.Get("Label.Ref"), 90, t => t.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 240, t => t.Name)
        .Quantity(Texts.Get("Label.Qte"), 70, t => t.Received)
        .Amount(Texts.Get("Received.Lowest"), 100, t => t.Lowest, _ => ListTools.Green)
        .Amount(Texts.Get("Received.Highest"), 100, t => t.Highest, _ => ListTools.Red)
        .Amount(Texts.Get("Received.Average"), 100, t => t.Average)
        .Amount(Texts.Get("Label.DernierPrix"), 100, t => t.Last)
        .Total(Texts.Get("Label.NombreDArticles"), Count);

    private static RecordListDefinition Unsold() => new RecordListDefinition<ReceivedTotal>("RcvUnsold", Texts.Get("Received.UnsoldTitle"))
        .OnTab(Texts.Get("Received.Unsold"))
        .ForPeriod(UnsoldIn, PeriodKind.Year)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Received.DateOrName"), 0, (o, all) => o == 0 ? all.OrderBy(t => t.Day) : all.OrderBy(t => t.Name))
        .Column(Texts.Get("Received.Day"), 100, t => ScreenDates.Day(t.Day), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.Ref"), 90, t => t.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 240, t => t.Name)
        .Quantity(Texts.Get("Received.Bought"), 90, t => t.Kept)
        .Quantity(Texts.Get("Label.StockActuel"), 90, t => t.Article.Stock)
        .Amount(Texts.Get("Label.PrixDAchat"), 100, t => t.Last)
        .Amount(Texts.Get("Label.Valeur"), 110, t => t.Amount)
        .Total(Texts.Get("Label.NombreDArticles"), Count)
        .Sum(Texts.Get("Label.Total"), t => t.Amount, ListTools.Red, true);

    /// <summary>The columns and totals that the reports by article, by supplier and by day share.</summary>
    private static RecordListDefinition<ReceivedTotal> WithAmounts(RecordListDefinition<ReceivedTotal> list) => list
        .Column(Texts.Get("Label.Arrivages"), 80, t => t.Receipts.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center)
        .Quantity(Texts.Get("Received.Bought"), 90, t => t.Received)
        .Quantity(Texts.Get("Label.Retours"), 90, t => t.Returned, t => t.Returned > 0 ? ListTools.Red : null)
        .Quantity(Texts.Get("Received.Kept"), 90, t => t.Kept)
        .Amount(Texts.Get("Label.TotalPrixDAchat"), 130, t => t.Amount, t => ListTools.SignInk(t.Amount))
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(t => t.Kept)))
        .Sum(Texts.Get("Label.TotalPrixDAchat"), t => t.Amount, ListTools.Navy, true);

    private static string Count(IReadOnlyList<ReceivedTotal> all) => all.Count.ToString(CultureInfo.InvariantCulture);

    private static string Ink(TradeLine line) => ReceivedTotal.IsReturn(line) ? ListTools.Red : null;
}
