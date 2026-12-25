using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The sales history: delivery notes, invoices, returns and the articles sold.</summary>
internal static class SalesLists
{
    /// <summary>The tabs of the sales history window.</summary>
    internal static RecordListDefinition[] History() => new RecordListDefinition[] { DeliveryNotes(), Invoices(), Returns() };

    /// <summary>The articles sold, with the profit of each line.</summary>
    internal static RecordListDefinition SoldItems() => new RecordListDefinition<TradeLine>("SoldItems", Texts.Get("Label.ArticlesVendus"), () => ShopBook.SoldLines)
        .WithBand(ListTools.GreyBand)
        .Dated(l => l.Document.Date, PeriodKind.Month)
        .RowButton("Deliver", Texts.Get("Label.Livrer"), "\uE7BF", ListTools.Green, Deliver)
        .RowButton("Note", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, ListTools.Blue, (w, l) => DocumentPreview.Show(w, ShopDocuments.DeliveryNote(l.Document)), true)
        .Filter(Texts.Get("Label.Livre2"), Texts.Get("Label.OuiNonTous"), 2, (o, l) => o == 2 || l.Delivered == (o == 0))
        .Filter(Texts.Get("Label.Facture2"), Texts.Get("Label.OuiNonTous"), 2, (o, l) => o == 2 || (l.Document.InvoiceNumber != null) == (o == 0))
        .Sort(Texts.Get("Label.TrierPar"), Texts.Get("Label.DateOrdreAlphabetiqueQuantite"), 0, (o, all) => o == 0 ? all.OrderByDescending(l => l.Document.Date) : o == 1 ? all.OrderBy(l => l.Article.Name) : all.OrderByDescending(l => l.Quantity))
        .When(l => l.Document.Date)
        .Column(Texts.Get("Label.Ref"), 80, l => l.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 180, l => l.Article.Name)
        .Column(ShopSettings.Text("ClassName1"), 90, l => l.Article.Family)
        .Column(Texts.Get("Label.Livre"), 50, l => YesNo(l.Delivered), HorizontalAlignment.Center, l => l.Delivered ? ListTools.Green : ListTools.Red)
        .Column(Texts.Get("Label.NBL"), 66, l => l.Document.Number)
        .Column(Texts.Get("Label.NFact"), 66, l => l.Document.InvoiceNumber)
        .Column(Texts.Get("Label.Client"), 140, l => l.Document.Party.Name)
        .Quantity(Texts.Get("Label.Qte"), 50, l => l.Quantity)
        .Amount(Texts.Get("Label.PrixHT"), 84, l => l.Price)
        .Amount(Texts.Get("Label.PrixDAchat"), 84, l => l.Cost)
        .Amount(Texts.Get("Label.Marge"), 84, l => (l.Price - l.Cost) * l.Quantity, l => ListTools.SignInk(l.Price - l.Cost) ?? ListTools.Green)
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(l => l.Quantity)))
        .Sum(Texts.Get("Label.Cout"), l => l.Cost * l.Quantity)
        .Sum(Texts.Get("Label.Benefice"), l => (l.Price - l.Cost) * l.Quantity, ListTools.Green)
        .Sum(Texts.Get("Label.ChiffreDAffaires"), l => l.Price * l.Quantity, ListTools.Navy, true);

    /// <summary>The lines of one document.</summary>
    internal static RecordListDefinition LinesOf(TradeDocument document) => new RecordListDefinition<TradeLine>("Lines", Texts.Format("Label.ArticlesDuBonP0", document.Number), () => document.Lines)
        .Button("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, ListTools.Blue, w => DocumentPreview.Show(w, ShopDocuments.For(document)))
        .Column(Texts.Get("Label.Ref"), 90, l => l.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 240, l => l.Article.Name)
        .Column(ShopSettings.Text("ClassName1"), 110, l => l.Article.Family)
        .Quantity(Texts.Get("Label.Qte"), 60, l => l.Quantity)
        .Amount(Texts.Get("Label.PrixDAchat"), 100, l => l.Cost)
        .Amount(Texts.Get("Label.PrixDeVente"), 100, l => l.Price)
        .Amount(Texts.Get("Label.Total"), 110, l => l.Quantity * (document.IsWithSupplier ? l.Cost : l.Price))
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(l => l.Quantity)))
        .Sum(Texts.Get("Label.Total"), l => l.Quantity * (document.IsWithSupplier ? l.Cost : l.Price), ListTools.Navy, true);

    /// <summary>"Oui" or "Non".</summary>
    internal static string YesNo(bool value) => value ? Texts.Get("Label.Oui") : Texts.Get("Label.Non");

    private static RecordListDefinition DeliveryNotes() => new RecordListDefinition<TradeDocument>("Notes", Texts.Get("Label.BonsDeLivraison"), () => ShopBook.Of(TradeKind.Sale))
        .OnTab(Texts.Get("Label.BonsDeLivraison"))
        .WithBand(ListTools.GreyBand)
        .Dated(d => d.Date, PeriodKind.Day)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditNote)
        .RowButton("Cancel", Texts.Get("Label.Annuler"), ListTools.RemoveGlyph, ListTools.Blue, CancelNote)
        .RowButton("Invoice", Texts.Get("Label.BLToFacture"), ListTools.DocumentGlyph, ListTools.Green, (w, d) => MakeInvoice(w, d, false))
        .RowButton("Group", Texts.Get("Label.GrouperBL"), "\uE8F1", "#C000B0", (w, d) => MakeInvoice(w, d, true))
        .RowButton("Items", Texts.Get("Label.Articles"), ListTools.DetailsGlyph, "#333B47", (w, d) => ListTools.Open(w, LinesOf(d)), true)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.DeliveryNote(d)))
        .Button("Sold", Texts.Get("Label.ArticlesVendus"), "\uE8FD", "#44546A", w => ListTools.Open(w, SoldItems()))
        .Filter(Texts.Get("Label.BLFactures"), Texts.Get("Label.NonOuiTous"), 2, (o, d) => o == 2 || (d.InvoiceNumber != null) == (o == 1))
        .Filter(Texts.Get("Label.Annules"), Texts.Get("Label.NonOuiTous"), 0, (o, d) => o == 2 || d.Cancelled == (o == 1))
        .Filter(Texts.Get("Label.Regles"), Texts.Get("Label.OuiNonPartiellementTous"), 3, IsSettled)
        .Filter(Texts.Get("Label.Regime"), Texts.Get("Label.ForfaitaireReelTous"), 2, (o, d) => o == 2 || d.Party.IsFlatRate == (o == 0))
        .Column(Texts.Get("Label.N"), 70, d => d.Number, HorizontalAlignment.Center, NoteInk)
        .When(d => d.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Clients"), 190, d => d.Party.Name, HorizontalAlignment.Left, NoteInk)
        .Column(Texts.Get("Label.Reglement"), 80, d => d.Mode)
        .Column(Texts.Get("Label.NFact"), 70, d => d.InvoiceNumber, HorizontalAlignment.Center)
        .Amount(Texts.Get("Label.Remise"), 80, d => d.Discount, d => d.Discount > 0 ? ListTools.Green : null)
        .Amount(Texts.Get("Label.Montant"), 100, d => d.Gross, NoteInk)
        .Amount(Texts.Get("Label.Verse"), 100, d => d.Paid, null, d => d.Unpaid == 0 ? "#70D0FF" : null)
        .Explain("#D00000", Texts.Get("Label.Annule")).Explain("#0E8A3A", Texts.Get("Label.Remise")).Explain("#70D0FF", Texts.Get("Label.Regle"))
        .Sum(Texts.Get("Label.TotalDesRemises"), d => d.Discount)
        .Sum(Texts.Get("Label.Benefice"), d => d.Profit, ListTools.Green)
        .Sum(Texts.Get("Label.MontantTotal"), d => d.Gross, ListTools.Navy, true)
        .Sum(Texts.Get("Label.TotalVerse"), d => d.Paid);

    private static RecordListDefinition Invoices() => new RecordListDefinition<SalesInvoice>("Invoices", Texts.Get("Label.Factures"), SalesInvoice.All)
        .OnTab(Texts.Get("Label.Factures"))
        .WithBand(ListTools.GreyBand)
        .Dated(i => i.Date, PeriodKind.Day)
        .RowButton("Cancel", Texts.Get("Label.Annuler"), ListTools.RemoveGlyph, ListTools.Blue, CancelInvoice)
        .RowButton("Document", Texts.Get("Label.VoirLaFacture"), "\uE7C3", "#44546A", (w, i) => DocumentPreview.Show(w, ShopDocuments.Invoice(i)), true)
        .Filter(Texts.Get("Label.Annulees"), Texts.Get("Label.NonOuiToutes"), 0, (o, i) => o == 2 || i.Cancelled == (o == 1))
        .Column(Texts.Get("Label.N"), 70, i => i.Number, HorizontalAlignment.Center, i => i.Cancelled ? ListTools.Red : null)
        .Column(Texts.Get("Label.NBL"), 110, i => i.NoteNumbers)
        .When(i => i.Date)
        .Column(Texts.Get("Label.Clients"), 190, i => i.Party.Name)
        .Column(Texts.Get("Label.Reglement"), 80, i => i.Notes[0].Mode)
        .Amount(Texts.Get("Label.MontantHT"), 100, i => i.Net)
        .Amount(Texts.Get("Label.TVA"), 90, i => i.Vat)
        .Amount(Texts.Get("Label.Timbre"), 80, i => i.Stamp)
        .Amount(Texts.Get("Label.MontantTTC"), 110, i => i.Gross)
        .Amount(Texts.Get("Label.Verse"), 100, i => i.Paid, null, i => i.Paid >= i.Gross ? "#70D0FF" : null)
        .Explain("#D00000", Texts.Get("Label.Annule")).Explain("#70D0FF", Texts.Get("Label.Regle"))
        .Sum(Texts.Get("Label.TotalHT"), i => i.Net)
        .Sum(Texts.Get("Label.TVA"), i => i.Vat)
        .Sum(Texts.Get("Label.Timbre"), i => i.Stamp)
        .Sum(Texts.Get("Label.TotalTTC"), i => i.Gross, ListTools.Navy, true);

    private static RecordListDefinition Returns() => new RecordListDefinition<TradeDocument>("Returns", Texts.Get("Label.RetoursClients"), () => ShopBook.Of(TradeKind.CustomerReturn))
        .OnTab(Texts.Get("Label.Retours"))
        .WithBand(ListTools.GreyBand)
        .Dated(d => d.Date, PeriodKind.Month)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.For(d)), true)
        .RowButton("Items", Texts.Get("Label.Articles"), ListTools.DetailsGlyph, "#333B47", (w, d) => ListTools.Open(w, LinesOf(d)))
        .Column(Texts.Get("Label.N"), 100, d => d.Number)
        .When(d => d.Date)
        .Column(Texts.Get("Label.Clients"), 200, d => d.Party.Name)
        .Column(Texts.Get("Label.ConcerneLeBon"), 110, d => d.SourceNumber)
        .Column(Texts.Get("Label.Reglement"), 140, d => d.Refunded ? Texts.Get("Label.Rembourse") : Texts.Get("Label.PorteAuCompte"))
        .Column(Texts.Get("Label.Observation"), 180, d => d.Remark)
        .Amount(Texts.Get("Label.Montant"), 110, d => d.Gross)
        .Sum(Texts.Get("Label.MontantTotal"), d => d.Gross, ListTools.Navy, true);

    private static string NoteInk(TradeDocument note) => note.Cancelled ? ListTools.Red : null;

    private static bool IsSettled(int option, TradeDocument note) => option switch
    {
        0 => note.Unpaid == 0,
        1 => note.Unpaid > 0 && note.Paid == 0,
        2 => note.Unpaid > 0 && note.Paid > 0,
        _ => true,
    };

    private static async void Deliver(Window owner, TradeLine line)
    {
        if (line.Delivered)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CetArticleEstDejaLivre"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.LivrerP0XP1LaQuantiteSortiraDuStock", ScreenAmounts.Quantity(line.Quantity), line.Article.Name)))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.DeliverAsync(line));
        }
    }

    /// <summary>Only what does not change the amounts can be edited; a wrong amount is corrected by cancelling and selling again.</summary>
    private static async void EditNote(Window owner, TradeDocument note)
    {
        if (IsLocked(owner, note))
        {
            return;
        }

        var values = FormDialog.Ask(
            owner,
            Texts.Format("Label.BonP0", note.Number),
            new[]
            {
                FormField.Choice("Mode", Texts.Get("Label.Reglement"), MoneyLists.Modes, note.Mode),
                FormField.Date("Due", Texts.Get("Label.Echeance"), note.DueDate ?? DateTime.Today),
                FormField.Text("Carrier", Texts.Get("Label.Livreur"), note.Carrier),
                FormField.Notes("Remark", Texts.Get("Label.Observation"), note.Remark),
            },
            2,
            560,
            360);
        if (values != null)
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.EditAsync(note, values.Text("Mode"), values.Date("Due").Date, values.Text("Carrier"), values.Text("Remark")));
        }
    }

    /// <summary>Tells that an invoiced note is locked, when the settings lock them.</summary>
    private static bool IsLocked(Window owner, TradeDocument note)
    {
        var isLocked = note.InvoiceNumber != null && !note.Cancelled && ShopSettings.IsOn("LockInvoiced");
        if (isLocked)
        {
            ScreenCatalog.Notify(owner, Texts.Format("Sales.NoteLocked", note.InvoiceNumber));
        }

        return isLocked;
    }

    private static async void CancelNote(Window owner, TradeDocument note)
    {
        if (IsLocked(owner, note))
        {
            return;
        }

        if (note.Cancelled)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeBonEstDejaAnnule"));
        }
        else if (ShopBook.ReturnsOf(note).Any())
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.DesArticlesDeCeBonOntEteRetournesIlNePeutPlusEtr"));
        }
        else if (note.InvoiceNumber != null && ShopBook.Of(TradeKind.Sale).Count(d => d.InvoiceNumber == note.InvoiceNumber) > 1)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeBonFaitPartieDUneFactureGroupeeAnnulezLaFactur"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.AnnulerLeBonP0LaFactureEtLeVersementQuiVontAvecS", note.Number), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelAsync(note));
        }
    }

    private static async void CancelInvoice(Window owner, SalesInvoice invoice)
    {
        if (invoice.Cancelled)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CetteFactureEstDejaAnnulee"));
        }
        else if (invoice.Notes.Any(n => ShopBook.ReturnsOf(n).Any()))
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.DesArticlesDeCetteFactureOntEteRetournesElleNePe"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.AnnulerLaFactureP0EtSesBonsDeLivraisonP1", invoice.Number, invoice.NoteNumbers), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelAsync(invoice));
        }
    }

    private static async void MakeInvoice(Window owner, TradeDocument note, bool withOthers)
    {
        if (note.Cancelled || note.InvoiceNumber != null)
        {
            ScreenCatalog.Notify(owner, note.Cancelled ? Texts.Get("Label.CeBonEstAnnule") : Texts.Format("Label.CeBonADejaLaFactureP0", note.InvoiceNumber));
            return;
        }

        if (!note.Party.HasTaxNumbers)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.LesCoordonneesFiscalesDuClientSontIncompletesVou"));
            return;
        }

        var notes = withOthers
            ? ShopBook.Of(TradeKind.Sale).Where(d => d.Party == note.Party && !d.Cancelled && d.InvoiceNumber == null && d.IsTaxIncluded == note.IsTaxIncluded).ToList()
            : new List<TradeDocument> { note };
        if (notes[0].Mode == MoneyLists.Modes[0] && ShopTaxes.IsTooMuchCash(notes.Sum(n => n.Vat > 0 ? n.Gross : n.Net + ShopTaxes.Vat(n.TaxedLines, n.Discount))))
        {
            ScreenCatalog.Notify(owner, Texts.Format("Pay2.TooMuchCash", ShopDocuments.Dinars(ShopSettings.Number("CashInvoiceMax"))));
            return;
        }

        if (ScreenCatalog.Ask(owner, Texts.Format("Label.EtablirUneFacturePourP0BonSP1LaTVAEtLeTimbreSAjo", note.Party.Name, string.Join(", ", notes.Select(n => n.Number)))))
        {
            if (await ShopDesk.RunAsync(owner, () => ShopDesk.MakeInvoiceAsync(notes)) != null)
            {
                DocumentPreview.Show(owner, ShopDocuments.Invoice(new SalesInvoice(notes)));
            }
        }
    }
}
