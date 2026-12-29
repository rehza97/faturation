using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The orders to suppliers and the quotes for clients.</summary>
internal static class IntentLists
{
    /// <summary>The orders or the quotes.</summary>
    internal static RecordListDefinition For(TradeKind kind)
    {
        var isOrder = kind == TradeKind.Order;
        var list = new RecordListDefinition<TradeDocument>(isOrder ? "Orders" : "Quotes", isOrder ? Texts.Get("Label.Commandes") : Texts.Get("Label.FacturesProforma"), () => ShopBook.Of(kind))
            .WithBand(ListTools.GreyBand)
            .Dated(d => d.Date, PeriodKind.Month)
            .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => Edit(w, kind, null))
            .RowButton("Cancel", Texts.Get("Label.Annuler"), ListTools.RemoveGlyph, "#12A4E0", Cancel).Needs(isOrder ? RightsCatalog.Orders : RightsCatalog.EditSales)
            .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", (w, d) => Edit(w, kind, d))
            .RowButton("Items", Texts.Get("Label.VoirArticles"), ListTools.DetailsGlyph, "#333B47", (w, d) => ListTools.Open(w, SalesLists.LinesOf(d)), true).ForReading()
            .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.For(d))).ForReading();
        if (!isOrder)
        {
            list.RowButton("Sell", Texts.Get("Label.DevisToVente"), "\uE7BF", ListTools.Green, Sell).Needs(RightsCatalog.Sell);
        }

        return list
            .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.NumeroDateDestinataire"), 0, (o, all) => o == 0 ? all : o == 1 ? all.OrderByDescending(d => d.Date) : all.OrderBy(d => d.Party.Name))
            .Filter(Texts.Get("Label.Annules"), Texts.Get("Label.NonOuiTous"), 0, (o, d) => o == 2 || d.Cancelled == (o == 1))
            .Column(Texts.Get("Label.N"), 80, d => d.Number, HorizontalAlignment.Center, d => d.Cancelled ? ListTools.Red : null)
            .When(d => d.Date)
            .Column(Texts.Get("Label.Annule"), 60, d => SalesLists.YesNo(d.Cancelled), HorizontalAlignment.Center)
            .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
            .Column(isOrder ? Texts.Get("Label.Fournisseur") : Texts.Get("Label.Client"), 220, d => d.Party.Name)
            .Column(Texts.Get("Label.Observation"), 180, d => d.Remark)
            .Amount(Texts.Get("Label.MontantHT"), 110, d => d.Net)
            .Amount(Texts.Get("Label.TVA"), 100, d => d.Vat)
            .Amount(Texts.Get("Label.Total"), 110, d => d.Gross)
            .Sum(Texts.Get("Label.TotalTVA"), d => d.Vat)
            .Sum(Texts.Get("Label.TotalHT"), d => d.Net, ListTools.Navy, true);
    }

    private static void Edit(Window owner, TradeKind kind, TradeDocument document)
    {
        if (document?.Cancelled == true)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeDocumentEstAnnule"));
            return;
        }

        var made = ScreenCatalog.Show(new IntentScreen(kind, document), owner, 1100, 720).Result;
        if (made != null && ScreenCatalog.Ask(owner, Texts.Get("Label.VoirEtImprimerLeDocument")))
        {
            DocumentPreview.Show(owner, ShopDocuments.For(made));
        }
    }

    private static async void Cancel(Window owner, TradeDocument document)
    {
        if (!document.Cancelled && ScreenCatalog.Ask(owner, Texts.Format("Label.AnnulerLeDocumentP0", document.Number), yesIsDefault: false))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelAsync(document));
        }
    }

    private static void Sell(Window owner, TradeDocument quote)
    {
        if (quote.Cancelled)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeDocumentEstAnnule"));
            return;
        }

        var screen = NewSaleScreen.FromQuote(quote);
        if (screen == null)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Basket.AllBusy"));
            return;
        }

        ScreenCatalog.Show(screen, owner, 1280, 800, maximized: true);
    }
}
