using System;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Photos;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The goods clients brought back, and the credit notes made out for them.</summary>
internal static class ReturnLists
{
    /// <summary>The returns.</summary>
    internal static RecordListDefinition Returns() => new RecordListDefinition<TradeDocument>("Returns", Texts.Get("Label.RetoursClients"), () => ShopBook.Of(TradeKind.CustomerReturn))
        .OnTab(Texts.Get("Label.Retours"))
        .WithBand(ListTools.GreyBand)
        .Dated(d => d.Date, PeriodKind.Month)
        .RowButton("Cancel", Texts.Get("Label.Annuler"), ListTools.RemoveGlyph, ListTools.Blue, Cancel).Needs(RightsCatalog.CustomerReturns)
        .RowButton("Items", Texts.Get("Label.Articles"), ListTools.DetailsGlyph, "#333B47", (w, d) => ListTools.Open(w, SalesLists.LinesOf(d))).ForReading()
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.For(d)), true).ForReading()
        .RowButton("CreditNote", Texts.Get("Credit2.See"), ListTools.DocumentGlyph, ListTools.Green, ShowCreditNote).ForReading()
        .RowButton("Photos", Texts.Get("Photo.See"), "\uE722", "#C06000", (w, d) => PhotoViewer.Show(w, Texts.Format("Photo.OfReturn", d.Number), ShopBook.PhotosOf(d.Id))).ForReading()
        .PrintsLine((w, d) => DocumentPreview.Show(w, ShopDocuments.For(d)))
        .Filter(Texts.Get("Label.Annules"), Texts.Get("Label.NonOuiTous"), 0, (o, d) => o == 2 || d.Cancelled == (o == 1))
        .Filter(Texts.Get("Label.Reglement"), Texts.Get("Credit2.Settled"), 0, (o, d) => o == 0 || d.Refunded == (o == 1))
        .Column(Texts.Get("Label.N"), 90, d => d.Number, HorizontalAlignment.Left, Ink)
        .When(d => d.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, d => d.User)
        .Column(Texts.Get("Label.Clients"), 190, d => d.Party.Name, HorizontalAlignment.Left, Ink)
        .Column(Texts.Get("Label.ConcerneLeBon"), 100, d => d.SourceNumber)
        .Column(Texts.Get("Credit2.Number"), 90, d => d.InvoiceNumber)
        .Column(Texts.Get("Label.Reglement"), 120, d => Texts.Get(d.Refunded ? "Label.Rembourse" : "Label.PorteAuCompte"))
        .Column(Texts.Get("Photo.See"), 60, d => PhotoCount(ShopBook.PhotosOf(d.Id)), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.Observation"), 150, d => d.Remark)
        .Amount(Texts.Get("Label.MontantHT"), 100, d => d.Net)
        .Amount(Texts.Get("Label.TVA"), 80, d => d.Vat)
        .Amount(Texts.Get("Label.Montant"), 110, d => d.Gross, Ink)
        .Explain(ListTools.Red, Texts.Get("Label.Annule"))
        .Sum(Texts.Get("Credit2.Refunded"), d => d.Refunded ? d.Gross : 0m)
        .Sum(Texts.Get("Credit2.OnAccount"), d => d.Refunded ? 0m : d.Gross)
        .Sum(Texts.Get("Label.MontantTotal"), d => d.Gross, ListTools.Navy, true);

    /// <summary>The credit notes. A cancelled one stays in the list with its number.</summary>
    internal static RecordListDefinition CreditNotes() => new RecordListDefinition<TradeDocument>(
            "CreditNotes", Texts.Get("Credit2.List"), () => ShopBook.Of(TradeKind.CustomerReturn).Where(d => d.InvoiceNumber != null))
        .OnTab(Texts.Get("Credit2.List"))
        .WithBand(ListTools.GreyBand)
        .Dated(Day, PeriodKind.Month)
        .RowButton("Cancel", Texts.Get("Label.Annuler"), ListTools.RemoveGlyph, ListTools.Blue, Cancel).Needs(RightsCatalog.CustomerReturns)
        .RowButton("Document", Texts.Get("Credit2.See"), "\uE7C3", "#44546A", ShowCreditNote, true).ForReading()
        .PrintsLine(ShowCreditNote)
        .Filter(Texts.Get("Label.Annules"), Texts.Get("Label.NonOuiTous"), 2, (o, d) => o == 2 || d.Cancelled == (o == 1))
        .Column(Texts.Get("Label.N"), 100, d => d.InvoiceNumber, HorizontalAlignment.Left, Ink)
        .When(Day)
        .Column(Texts.Get("Credit2.OfInvoice"), 100, d => ShopBook.InvoiceCorrectedBy(d.InvoiceNumber))
        .Column(Texts.Get("Credit2.ReturnNote"), 100, d => d.Number)
        .Column(Texts.Get("Label.Clients"), 220, d => ShopBook.BuyerOf(d.InvoiceNumber)?.Name ?? d.Party.Name, HorizontalAlignment.Left, Ink)
        .Amount(Texts.Get("Label.MontantHT"), 110, d => d.Net)
        .Amount(Texts.Get("Label.TVA"), 100, d => d.Vat)
        .Amount(Texts.Get("Label.MontantTTC"), 120, d => d.Gross, Ink)
        .Explain(ListTools.Red, Texts.Get("Label.Annule"))
        .Sum(Texts.Get("Label.TotalHT"), d => d.Cancelled ? 0m : d.Net)
        .Sum(Texts.Get("Label.TVA"), d => d.Cancelled ? 0m : d.Vat)
        .Sum(Texts.Get("Label.TotalTTC"), d => d.Cancelled ? 0m : d.Gross, ListTools.Navy, true);

    /// <summary>The number of photos, empty for none.</summary>
    internal static string PhotoCount(System.Collections.Generic.IReadOnlyCollection<Contracts.Shop.PhotoRow> photos) => photos.Count == 0 ? string.Empty : ScreenAmounts.Quantity(photos.Count);

    private static DateTime Day(TradeDocument back) => back.InvoiceDate ?? back.Date;

    private static string Ink(TradeDocument back) => back.Cancelled ? ListTools.Red : null;

    private static void ShowCreditNote(Window owner, TradeDocument back)
    {
        if (back.InvoiceNumber == null)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Credit2.None"));
        }
        else
        {
            DocumentPreview.Show(owner, ShopDocuments.CreditNote(back));
        }
    }

    private static async void Cancel(Window owner, TradeDocument back)
    {
        if (back.Cancelled)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Credit2.AlreadyCancelled"));
        }
        else if (ScreenCatalog.Ask(owner, back.InvoiceNumber == null ? Texts.Format("Credit2.AskCancel", back.Number) : Texts.Format("Credit2.AskCancelBoth", back.Number, back.InvoiceNumber), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelAsync(back));
        }
    }
}
