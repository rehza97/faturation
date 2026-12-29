using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The six reports on articles sold: by date, by article, statistics, brought back, invoiced, and stock corrections.</summary>
internal static class SoldLists
{
    private const string Cheaper = "#B07A2A";
    private const string Violet = "#8000C0";

    /// <summary>The tabs of the window.</summary>
    internal static RecordListDefinition[] All() => new[]
    {
        ByDate(),
        Lines("SoldByArticle", "Sold2.ByArticle", () => ShopBook.SoldLines.OrderBy(l => l.Article.Name).ThenBy(l => l.Document.Date)),
        Statistics(),
        Lines("SoldReturned", "Sold2.Returned", () => ReturnedLines().OrderByDescending(l => l.Document.Date)),
        Lines("SoldInvoiced", "Sold2.Invoiced", () => ShopBook.SoldLines.Where(l => l.Document.InvoiceNumber != null).OrderByDescending(l => l.Document.Date)),
        Corrections(),
    };

    private static IEnumerable<TradeLine> ReturnedLines() => ShopBook.Of(TradeKind.CustomerReturn).Where(d => !d.Cancelled).SelectMany(d => d.Lines);

    private static RecordListDefinition<TradeLine> ByDate() => Lines("SoldItems", "Sold2.ByDate", () => ShopBook.SoldLines)
        .RowButton("Deliver", Texts.Get("Label.Livrer"), "\uE7BF", ListTools.Green, SalesLists.Deliver).Needs(RightsCatalog.Sell)
        .Filter(Texts.Get("Label.Livre2"), Texts.Get("Label.OuiNonTous"), 2, (o, l) => o == 2 || l.Delivered == (o == 0))
        .Filter(Texts.Get("Label.Facture2"), Texts.Get("Label.OuiNonTous"), 2, (o, l) => o == 2 || (l.Document.InvoiceNumber != null) == (o == 0))
        .Sort(Texts.Get("Label.TrierPar"), Texts.Get("Label.DateOrdreAlphabetiqueQuantite"), 0, (o, all) => o == 0 ? all.OrderByDescending(l => l.Document.Date) : o == 1 ? all.OrderBy(l => l.Article.Name) : all.OrderByDescending(l => l.Quantity));

    /// <summary>A report that shows one line per article of a note.</summary>
    private static RecordListDefinition<TradeLine> Lines(string key, string tab, System.Func<IEnumerable<TradeLine>> lines) =>
        new RecordListDefinition<TradeLine>(key, Texts.Get("Label.ArticlesVendus") + " - " + Texts.Get(tab), lines)
            .OnTab(Texts.Get(tab))
            .WithBand(ListTools.GreyBand)
            .Dated(l => l.Document.Date, PeriodKind.Month)
            .RowButton("Note", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, ListTools.Blue, (w, l) => DocumentPreview.Show(w, ShopDocuments.For(l.Document)), true).ForReading()
            .FilterBy(ShopSettings.Text("ClassName1"), ShopBook.Families, l => l.Article.Family)
            .FilterBy(Texts.Get("Sold2.EnteredBy"), ShopBook.UserNames, l => l.Document.User)
            .FilterBy(Texts.Get("Label.Livreur"), ShopBook.Of(TradeKind.Sale).Select(d => d.Carrier), l => l.Document.Carrier)
            .When(l => l.Document.Date)
            .Column(Texts.Get("Label.Ref"), 80, l => l.Article.Reference)
            .Column(Texts.Get("Label.Designation"), 180, l => l.Article.Name, HorizontalAlignment.Left, l => SoldTotal.IsReturn(l) ? Violet : null)
            .Column(ShopSettings.Text("ClassName1"), 90, l => l.Article.Family)
            .Column(Texts.Get("Label.Livre"), 50, l => SalesLists.YesNo(l.Delivered), HorizontalAlignment.Center, l => l.Delivered ? ListTools.Green : ListTools.Red)
            .Column(Texts.Get("Label.NBL"), 66, l => l.Document.Number)
            .Column(Texts.Get("Label.NFact"), 66, l => l.Document.InvoiceNumber)
            .Column(Texts.Get("Label.Client"), 140, l => l.Document.Party.Name)
            .Quantity(Texts.Get("Label.Qte"), 50, l => l.Quantity)
            .Amount(Texts.Get("Label.PrixU"), 84, l => l.Price, PriceInk)
            .Amount(Texts.Get("Label.PrixDAchat"), 84, l => l.Cost).Needs(RightsCatalog.SeeCosts)
            .Amount(Texts.Get("Label.MontantHT"), 90, SoldTotal.NetOf)
            .Amount(Texts.Get("Label.Marge"), 84, SoldTotal.ProfitOf, l => ListTools.SignInk(SoldTotal.ProfitOf(l)) ?? ListTools.Green).Needs(RightsCatalog.SeeCosts)
            .Explain(Cheaper, Texts.Get("Sold2.Cheaper")).Explain(ListTools.Red, Texts.Get("Sold2.NoProfit")).Explain(Violet, Texts.Get("Sold2.BroughtBack"))
            .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(l => l.Quantity)))
            .Sum(Texts.Get("Label.Cout"), SoldTotal.CostOf).Needs(RightsCatalog.SeeCosts)
            .Sum(Texts.Get("Label.Benefice"), SoldTotal.ProfitOf, ListTools.Green).Needs(RightsCatalog.SeeCosts)
            .Sum(Texts.Get("Label.ChiffreDAffaires"), SoldTotal.NetOf, ListTools.Navy, true);

    /// <summary>Red when the price earns nothing, light brown when it was below the usual price.</summary>
    private static string PriceInk(TradeLine line) =>
        line.Document.NetOf(line) <= line.Quantity * line.Cost ? ListTools.Red : line.Price < line.Article.NetPrice ? Cheaper : null;

    private static RecordListDefinition Statistics() => new RecordListDefinition<SoldTotal>("SoldStatistics", Texts.Get("Sold2.Statistics"))
        .OnTab(Texts.Get("Sold2.Statistics"))
        .WithBand(ListTools.GreyBand)
        .ForPeriod(period => SoldTotal.Of(ShopBook.SoldLines.Concat(ReturnedLines()).Where(l => period.Contains(l.Document.Date))), PeriodKind.Month)
        .Sort(Texts.Get("Label.TrierPar"), Texts.Get("Sold2.Orders"), 0, (o, all) => o switch
        {
            0 => all.OrderByDescending(t => t.Kept),
            1 => all.OrderByDescending(t => t.Profit),
            2 => all.OrderByDescending(t => t.Turnover),
            _ => all.OrderBy(t => t.Article.Name),
        })
        .FilterBy(ShopSettings.Text("ClassName1"), ShopBook.Families, t => t.Article.Family)
        .Column(Texts.Get("Label.Ref"), 90, t => t.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 240, t => t.Article.Name)
        .Column(ShopSettings.Text("ClassName1"), 110, t => t.Article.Family)
        .Quantity(Texts.Get("Sold2.QtySold"), 80, t => t.Sold)
        .Quantity(Texts.Get("Sold2.QtyReturned"), 80, t => t.Returned, t => t.Returned > 0 ? Violet : null)
        .Quantity(Texts.Get("Sold2.QtyKept"), 80, t => t.Kept)
        .Amount(Texts.Get("Label.ChiffreDAffaires"), 120, t => t.Turnover)
        .Amount(Texts.Get("Label.CoutDAchat"), 120, t => t.Cost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.Benefice"), 120, t => t.Profit, t => ListTools.SignInk(t.Profit) ?? ListTools.Green).Needs(RightsCatalog.SeeCosts)
        .Column(Texts.Get("Label.PctDuCA"), 80, t => ScreenAmounts.Quantity(t.Share) + " %", HorizontalAlignment.Right)
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(t => t.Kept)))
        .Sum(Texts.Get("Label.Benefice"), t => t.Profit, ListTools.Green).Needs(RightsCatalog.SeeCosts)
        .Sum(Texts.Get("Label.ChiffreDAffaires"), t => t.Turnover, ListTools.Navy, true);

    private static RecordListDefinition Corrections() => new RecordListDefinition<StockAdjustment>("SoldCorrections", Texts.Get("Sold2.Corrections"), () => ShopBook.Adjustments)
        .OnTab(Texts.Get("Sold2.Corrections"))
        .WithBand(ListTools.GreyBand)
        .Dated(a => a.Date, PeriodKind.Month)
        .Sort(Texts.Get("Label.TrierPar"), Texts.Get("Sold2.DateOrName"), 0, (o, all) => o == 0 ? all.OrderByDescending(a => a.Date) : all.OrderBy(a => a.Article.Name))
        .FilterBy(ShopSettings.Text("ClassName1"), ShopBook.Families, a => a.Article.Family)
        .FilterBy(Texts.Get("Sold2.EnteredBy"), ShopBook.UserNames, a => a.User)
        .When(a => a.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, a => a.User)
        .Column(Texts.Get("Label.Ref"), 90, a => a.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 220, a => a.Article.Name)
        .Column(Texts.Get("Sold2.Reason"), 130, a => a.Reason)
        .Column(Texts.Get("Label.Observation"), 160, a => a.Remark)
        .Quantity(Texts.Get("Sold2.Before"), 70, a => a.Before)
        .Quantity(Texts.Get("Sold2.After"), 70, a => a.After)
        .Quantity(Texts.Get("Label.Difference"), 80, a => a.Difference, a => ListTools.SignInk(a.Difference))
        .Amount(Texts.Get("Sold2.Value"), 110, a => a.Difference * a.Cost, a => ListTools.SignInk(a.Difference)).Needs(RightsCatalog.SeeCosts)
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(a => a.Difference)))
        .Sum(Texts.Get("Sold2.Value"), a => a.Difference * a.Cost, ListTools.Navy, true).Needs(RightsCatalog.SeeCosts);
}
