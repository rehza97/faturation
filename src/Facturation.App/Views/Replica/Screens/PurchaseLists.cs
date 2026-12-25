using System;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The purchase history and the returns to suppliers.</summary>
internal static class PurchaseLists
{
    /// <summary>The purchases.</summary>
    internal static RecordListDefinition History() => new RecordListDefinition<TradeDocument>("Purchases", Texts.Get("Label.HistoriqueDesAchats"), () => ShopBook.Of(TradeKind.Purchase))
        .WithBand(ListTools.GreyBand)
        .Dated(d => d.Date, PeriodKind.Month)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", Edit)
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, ListTools.Blue, Cancel)
        .RowButton("Items", Texts.Get("Label.ArticlesAchetes"), ListTools.DetailsGlyph, "#333B47", (w, d) => ListTools.Open(w, SalesLists.LinesOf(d)), true)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.For(d)))
        .Filter(Texts.Get("Label.Filtre"), Texts.Get("Label.TousBRFactures"), 0, (o, d) => o == 0 || string.IsNullOrEmpty(d.InvoiceNumber) == (o == 1))
        .Filter(Texts.Get("Label.Supprimes"), Texts.Get("Label.NonOui"), 0, (o, d) => d.Cancelled == (o == 1))
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.ArrivageDateNBonNFacture"), 0, (o, all) => o == 1 ? all.OrderBy(d => d.Date) : o == 2 ? all.OrderBy(d => d.Number) : o == 3 ? all.OrderBy(d => d.InvoiceNumber) : all)
        .Column(Texts.Get("Label.N"), 70, d => d.Number, HorizontalAlignment.Center, d => string.IsNullOrEmpty(d.InvoiceNumber) ? ListTools.Green : "#C000B0")
        .When(d => d.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Fournisseurs"), 190, d => d.Party.Name)
        .Column(Texts.Get("Label.NFact"), 80, d => d.InvoiceNumber)
        .Column(Texts.Get("Label.Mode"), 80, d => d.Mode)
        .Amount(Texts.Get("Label.Verse"), 95, d => d.Paid)
        .Amount(Texts.Get("Label.MontantHT"), 100, d => d.Net)
        .Amount(Texts.Get("Label.TVA"), 80, d => d.Vat)
        .Amount(Texts.Get("Label.Timbre"), 70, d => d.Stamp)
        .Amount(Texts.Get("Label.MontantTTC"), 105, d => d.Gross)
        .Explain(ListTools.Green, Texts.Get("Label.BonDeReception")).Explain("#C000B0", Texts.Get("Label.Facture"))
        .Total(Texts.Get("Label.Arrivages"), all => all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Sum(Texts.Get("Label.Remises"), d => d.Discount)
        .Sum(Texts.Get("Label.Versements"), d => d.Paid)
        .Sum(Texts.Get("Label.TotalHT"), d => d.Net)
        .Sum(Texts.Get("Label.TVA"), d => d.Vat)
        .Sum(Texts.Get("Label.TotalTTC"), d => d.Gross, ListTools.Navy, true);

    /// <summary>Asks for a new return or the history, then opens it.</summary>
    internal static void OpenReturns(Window owner)
    {
        var chosen = ChoiceDialog.Ask(owner, Texts.Get("Label.RetourFournisseur"), Texts.Get("Label.NouveauRetour"), Texts.Get("Label.Historique"));
        if (chosen >= 0)
        {
            ListTools.Open(owner, chosen == 0 ? ReceivedItems() : ReturnHistory());
        }
    }

    /// <summary>What of a received line can still go back: not more than was received, nor than what is in stock.</summary>
    internal static decimal Returnable(TradeLine line)
    {
        var alreadyBack = ShopBook.ReturnsOf(line.Document).SelectMany(r => r.Lines).Where(l => l.Article == line.Article).Sum(l => l.Quantity);
        return Math.Max(0m, Math.Min(line.Quantity - alreadyBack, line.Article.Stock));
    }

    private static RecordListDefinition ReceivedItems() => new RecordListDefinition<TradeLine>(
            "Received", Texts.Get("Label.ArticlesEntres"), () => ShopBook.Of(TradeKind.Purchase).Where(d => !d.Cancelled).SelectMany(d => d.Lines))
        .Dated(l => l.Document.Date, PeriodKind.Year)
        .RowButton("Return", Texts.Get("Label.Retour"), ListTools.BackGlyph, ListTools.Red, Return, true)
        .Sort(Texts.Get("Label.FiltrerPar"), Texts.Get("Label.DateDArrivageArticleFournisseurPrixDAchat"), 0, (o, all) => o switch
        {
            0 => all.OrderByDescending(l => l.Document.Date),
            1 => all.OrderBy(l => l.Article.Name),
            2 => all.OrderBy(l => l.Document.Party.Name),
            _ => all.OrderByDescending(l => l.Cost),
        })
        .Filter(Texts.Get("Label.ArticlesFactures"), Texts.Get("Label.OuiNonTous"), 2, (o, l) => o == 2 || string.IsNullOrEmpty(l.Document.InvoiceNumber) == (o == 1))
        .When(l => l.Document.Date)
        .Column(Texts.Get("Label.Ref"), 80, l => l.Article.Reference)
        .Column(Texts.Get("Label.Designation"), 190, l => l.Article.Name)
        .Column(ShopSettings.Text("ClassName1"), 100, l => l.Article.Family)
        .Column(Texts.Get("Label.Fournisseurs"), 170, l => l.Document.Party.Name)
        .Column(Texts.Get("Label.NBon"), 70, l => l.Document.Number)
        .Quantity(Texts.Get("Label.Qte"), 60, l => l.Quantity)
        .Quantity(Texts.Get("Label.PeutRevenir"), 80, Returnable)
        .Amount(Texts.Get("Label.PrixDAchat"), 95, l => l.Cost)
        .Amount(Texts.Get("Label.PrixDeVente"), 95, l => l.Price)
        .Total(Texts.Get("Label.Quantites"), all => ScreenAmounts.Quantity(all.Sum(l => l.Quantity)))
        .Sum(Texts.Get("Label.TotalPrixDAchat"), l => l.Cost * l.Quantity, ListTools.Navy, true)
        .Sum(Texts.Get("Label.TotalPrixDeVente"), l => l.Price * l.Quantity, ListTools.Green);

    private static RecordListDefinition ReturnHistory() => new RecordListDefinition<TradeDocument>("SupplierReturns", Texts.Get("Label.RetoursFournisseurs"), () => ShopBook.Of(TradeKind.SupplierReturn))
        .Dated(d => d.Date, PeriodKind.Year)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), "\uE7C3", "#44546A", ShowSlip, true)
        .Column(Texts.Get("Label.N"), 80, d => d.Number)
        .When(d => d.Date)
        .Column(Texts.Get("Label.Fournisseurs"), 190, d => d.Party.Name)
        .Column(Texts.Get("Label.ConcerneLeBon"), 110, d => d.SourceNumber)
        .Column(Texts.Get("Label.Designation"), 200, d => string.Join(", ", d.Lines.Select(l => l.Article.Name)))
        .Quantity(Texts.Get("Label.Qte"), 60, d => d.Lines.Sum(l => l.Quantity))
        .Column(Texts.Get("Label.Reglement"), 140, d => d.Refunded ? Texts.Get("Label.Rembourse") : Texts.Get("Label.DetteAllegee"))
        .Amount(Texts.Get("Label.Montant"), 110, d => d.Gross)
        .Sum(Texts.Get("Label.MontantTotal"), d => d.Gross, ListTools.Navy, true);

    private static async void Return(Window owner, TradeLine line)
    {
        var most = Returnable(line);
        if (most == 0)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.IlNeResteRienARetournerSurCetteLigne"));
            return;
        }

        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.ArticleARetourner"),
            new[]
            {
                FormField.Info("Article", Texts.Get("Label.Article"), line.Article.Name).Wide(),
                FormField.Number("Quantity", Texts.Format("Label.QuantiteAuPlusP0", ScreenAmounts.Quantity(most)), 1m).Required(),
                FormField.Number("Cost", Texts.Get("Label.PrixDAchat"), line.Cost).Required(),
                FormField.Info("Sum", Texts.Get("Label.SommeARecuperer"), string.Empty),
                FormField.Radio("Mode", Texts.Get("Label.Mode"), Texts.Get("Label.AllegerMaDetteRembourser")),
                FormField.Notes("Remark", Texts.Get("Label.Observation")),
            },
            2,
            600,
            430,
            v => v.Number("Quantity") <= 0 || v.Number("Quantity") > most ? Texts.Format("Label.LaQuantiteDoitEtreEntre0EtP0", ScreenAmounts.Quantity(most)) : null,
            f => f.SetInfo("Sum", ShopDocuments.Dinars(f.Values.Number("Quantity") * f.Values.Number("Cost"))),
            "#008080");
        if (values == null || !ScreenCatalog.Ask(owner, Texts.Format("Label.RetournerP0XP1AP2", ScreenAmounts.Quantity(values.Number("Quantity")), line.Article.Name, line.Document.Party.Name)))
        {
            return;
        }

        var lines = new[] { new TradeLine(line.Article, values.Number("Quantity"), line.Price, values.Number("Cost")) };
        var back = new TradeDocument(TradeKind.SupplierReturn, null, line.Document.Party, lines)
        {
            Refunded = values.Option("Mode") == 1,
            SourceNumber = line.Document.Number,
            Remark = values.Text("Remark"),
        };
        var saved = await ShopDesk.RunAsync(owner, () => ShopDesk.RecordAsync(back));
        if (saved != null)
        {
            ShowSlip(owner, ShopBook.DocumentWith(saved));
        }
    }

    private static void ShowSlip(Window owner, TradeDocument back) =>
        DocumentPreview.Show(owner, ShopDocuments.SupplierReturn(back, ScreenCatalog.Ask(owner, Texts.Get("Label.ImprimerAvecLePrixDAchatOuiOuLePrixDeVenteNon"))));

    private static async void Edit(Window owner, TradeDocument purchase)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Format("Label.BonP0", purchase.Number),
            new[]
            {
                FormField.Text("Invoice", Texts.Get("Label.NDeLaFactureDuFournisseur"), purchase.InvoiceNumber),
                FormField.Date("Due", Texts.Get("Label.Echeance"), purchase.DueDate ?? DateTime.Today),
                FormField.Notes("Remark", Texts.Get("Label.Observation"), purchase.Remark),
            },
            2,
            560,
            320);
        if (values != null)
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.EditAsync(purchase, purchase.Mode, values.Date("Due").Date, purchase.Carrier, values.Text("Remark"), values.Text("Invoice")));
        }
    }

    private static async void Cancel(Window owner, TradeDocument purchase)
    {
        if (purchase.Cancelled || ShopBook.ReturnsOf(purchase).Any())
        {
            ScreenCatalog.Notify(owner, purchase.Cancelled ? Texts.Get("Label.CeBonEstDejaSupprime") : Texts.Get("Label.DesArticlesDeCeBonOntEteRetournesIlNePeutPlusEtr2"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLAchatP0SesQuantitesSortirontDuStock", purchase.Number), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelAsync(purchase));
        }
    }
}
