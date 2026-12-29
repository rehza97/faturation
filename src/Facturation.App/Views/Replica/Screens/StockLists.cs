using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Photos;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The stock windows: global stock, movements, count, journal and the trace of one article.</summary>
internal static class StockLists
{
    /// <summary>The quantity and value of every article at the end of a day.</summary>
    internal static RecordListDefinition Global()
    {
        var day = DateTime.Today;
        return new RecordListDefinition<StockLevel>("Stock", Texts.Get("Label.Stocks"), () => StockLevel.All(day))
            .Button("Date", Texts.Get("Label.AuDateDu"), "\uE787", ListTools.Blue, w => day = FormDialog.Ask(w, Texts.Get("Label.StockALaDateDu"), new[] { FormField.Date("Day", Texts.Get("Label.Date"), day) }, 1, 360, 220)?.Date("Day").Date ?? day).ForReading()
            .RowButton("Alert", Texts.Get("Label.ModifierSeuil"), "\uE7BA", "#FF9900", (w, s) => EditAlert(w, s.Article)).Needs(RightsCatalog.EditArticles)
            .RowButton("Trace", Texts.Get("Label.Trace"), ListTools.HistoryGlyph, "#44546A", (w, s) => ListTools.Open(w, Trace(s.Article)), true).ForReading().Needs(RightsCatalog.StockMovements)
            .Filter(Texts.Get("Label.Stock"), Texts.Get("Label.TousDisponibleSousLeSeuil"), 0, (o, s) => o == 0 || (o == 1 ? s.Quantity > 0 : s.Quantity <= s.Article.ActiveAlertLevel))
            .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiquePlusVendusQuantiteRef"), 0, (o, all) => o switch
            {
                0 => all.OrderBy(s => s.Article.Name),
                1 => all.OrderByDescending(s => s.Out),
                2 => all.OrderByDescending(s => s.Quantity),
                _ => all.OrderBy(s => s.Article.Reference),
            })
            .Column(Texts.Get("Label.Ref"), 90, s => s.Article.Reference)
            .Column(Texts.Get("Label.Designation"), 230, s => s.Article.Name)
            .Column(ShopSettings.Text("ClassName1"), 110, s => s.Article.Family)
            .Column(Texts.Get("Label.Localisation"), 90, s => s.Article.Location)
            .Quantity(Texts.Get("Label.QteE"), 70, s => s.In)
            .Quantity(Texts.Get("Label.QteS"), 70, s => s.Out)
            .Quantity(Texts.Get("Label.Qte"), 70, s => s.Quantity, s => ListTools.SignInk(s.Quantity), s => s.Quantity <= s.Article.ActiveAlertLevel ? "#FFC266" : "#70D0FF")
            .Quantity(Texts.Get("Label.Seuil"), 60, s => s.Article.ActiveAlertLevel ?? 0m)
            .Amount(Texts.Get("Label.Valeur"), 110, s => s.Quantity * s.Article.Cost).Needs(RightsCatalog.SeeCosts)
            .Explain("#FFC266", Texts.Get("Label.SeuilAtteint"))
            .Total(Texts.Get("Label.Entrees"), all => ScreenAmounts.Quantity(all.Sum(s => s.In)))
            .Total(Texts.Get("Label.Sorties"), all => ScreenAmounts.Quantity(all.Sum(s => s.Out)))
            .Total(Texts.Get("Label.EnStock"), all => ScreenAmounts.Quantity(all.Sum(s => s.Quantity)))
            .Sum(Texts.Get("Label.ValeurAuPrixDeVente"), s => s.Quantity * s.Article.NetPrice, ListTools.Green)
            .Sum(Texts.Get("Label.ValeurAuPrixDAchatMoyen"), s => s.Quantity * s.Article.Cost, ListTools.Navy, true).Needs(RightsCatalog.SeeCosts);
    }

    /// <summary>The entries and exits, line by line and per article.</summary>
    internal static RecordListDefinition[] Movements() => new[] { MovementList("Movements", Texts.Get("Label.MouvementsDesStocks"), ShopBook.Movements).OnTab(Texts.Get("Label.FicheDeStock")), StockCard() };

    /// <summary>Everything that happened to one article.</summary>
    internal static RecordListDefinition Trace(ShopArticle article) =>
        MovementList("Trace", Texts.Format("Label.TraceP0", article.Name), () => ShopBook.Movements().Where(m => m.Article == article));

    /// <summary>The stock count.</summary>
    internal static RecordListDefinition Count() => new RecordListDefinition<ShopArticle>("Count", Texts.Get("Label.Inventaire"), () => ShopArticle.All.Where(a => a.IsCounted))
        .RowButton("Edit", Texts.Get("Label.ModifierQte"), ListTools.EditGlyph, "#2C7BB6", CountArticle, true)
        .Button("Journal", Texts.Get("Label.Journal"), ListTools.HistoryGlyph, "#44546A", w => ListTools.Open(w, Journal())).ForReading()
        .Button("Reset", Texts.Get("Label.MiseAZero"), "\uE894", ListTools.Red, ResetAll)
        .Filter(Texts.Get("Label.Articles"), Texts.Get("Label.TousExistantsManquants"), 0, (o, a) => o == 0 || (o == 1 ? a.Stock > 0 : a.Stock <= 0))
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiqueFamilleQuantite"), 0, (o, all) => o == 0 ? all.OrderBy(a => a.Name) : o == 1 ? all.OrderBy(a => a.Family) : all.OrderByDescending(a => a.Stock))
        .Column(Texts.Get("Label.Ref"), 90, a => a.Reference)
        .Column(Texts.Get("Label.Designation"), 240, a => a.Name)
        .Column(ShopSettings.Text("ClassName1"), 120, a => a.Family)
        .Amount(Texts.Get("Label.PrixDAchatMoyen"), 110, a => a.Cost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.PrixDeVente"), 100, a => a.NetPrice)
        .Quantity(Texts.Get("Label.Qte"), 70, a => a.Stock, a => ListTools.SignInk(a.Stock), _ => "#70D0FF")
        .Amount(Texts.Get("Label.Valeur"), 110, a => a.Stock * a.Cost).Needs(RightsCatalog.SeeCosts)
        .Total(Texts.Get("Label.EnStock"), all => ScreenAmounts.Quantity(all.Sum(a => a.Stock)))
        .Sum(Texts.Get("Label.ValeurDuStock"), a => a.Stock * a.Cost, ListTools.Navy, true).Needs(RightsCatalog.SeeCosts);

    /// <summary>The corrections of the stock.</summary>
    internal static RecordListDefinition Journal() => new RecordListDefinition<StockAdjustment>("Journal", Texts.Get("Label.JournalDesModifications"), () => ShopBook.Adjustments)
        .OnTab(Texts.Get("Received.Counts"))
        .Dated(a => a.Date, PeriodKind.Year)
        .Filter(Texts.Get("Label.Filtre"), Texts.Get("Label.ManqueEnTropTous"), 2, (o, a) => o == 2 || (o == 0 ? a.Difference < 0 : a.Difference > 0))
        .When(a => a.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Article"), 200, a => a.Article.Name)
        .Quantity(Texts.Get("Label.QteAvant"), 70, a => a.Before)
        .Quantity(Texts.Get("Label.QteApres"), 70, a => a.After)
        .Quantity(Texts.Get("Label.Diff"), 60, a => a.Difference, a => ListTools.SignInk(a.Difference) ?? ListTools.Green)
        .Amount(Texts.Get("Label.PrixDAchat"), 90, a => a.Cost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.Montant"), 100, a => a.Difference * a.Cost, a => ListTools.SignInk(a.Difference)).Needs(RightsCatalog.SeeCosts)
        .RowButton("Photos", Texts.Get("Photo.See"), "\uE722", "#C06000", (w, a) => PhotoViewer.Show(w, Texts.Format("Photo.OfArticle", a.Article.Name), ShopBook.PhotosOf(a.Id)), true).ForReading()
        .Column(Texts.Get("Label.Motif"), 80, a => a.Reason)
        .Column(Texts.Get("Photo.See"), 60, a => ReturnLists.PhotoCount(ShopBook.PhotosOf(a.Id)), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.Observation"), 160, a => a.Remark)
        .Sum(Texts.Get("Label.Total"), a => a.Difference * a.Cost, ListTools.Red, true).Needs(RightsCatalog.SeeCosts);

    private static RecordListDefinition<StockMovement> MovementList(string key, string title, Func<IEnumerable<StockMovement>> records) => new RecordListDefinition<StockMovement>(key, title, records)
        .Dated(m => m.Date, key == "Trace" ? PeriodKind.All : PeriodKind.Day)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.DateArticle"), 0, (o, all) => o == 0 ? all.OrderByDescending(m => m.Date) : all.OrderBy(m => m.Article.Name))
        .Filter(Texts.Get("Label.Sens"), Texts.Get("Label.TousEntreesSorties"), 0, (o, m) => o == 0 || m.Quantity > 0 == (o == 1))
        .When(m => m.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Article"), 180, m => m.Article.Name)
        .Column(Texts.Get("Label.N"), 80, m => m.Number)
        .Column(Texts.Get("Label.ClientFournisseur"), 170, m => m.Name)
        .Column(Texts.Get("Label.Entrees"), 70, m => m.Quantity > 0 ? ScreenAmounts.Quantity(m.Quantity) : string.Empty, HorizontalAlignment.Center, _ => ListTools.Red)
        .Column(Texts.Get("Label.PrixDAchat"), 90, m => m.Quantity > 0 ? ScreenAmounts.Format(m.Cost) : string.Empty, HorizontalAlignment.Right, _ => ListTools.Red).Needs(RightsCatalog.SeeCosts)
        .Column(Texts.Get("Label.Sorties"), 70, m => m.Quantity < 0 ? ScreenAmounts.Quantity(-m.Quantity) : string.Empty, HorizontalAlignment.Center, _ => "#008080")
        .Column(Texts.Get("Label.PrixDeVente"), 90, m => m.Quantity < 0 ? ScreenAmounts.Format(m.Price) : string.Empty, HorizontalAlignment.Right, _ => "#008080")
        .Total(Texts.Get("Label.Entrees"), all => ScreenAmounts.Quantity(all.Where(m => m.Quantity > 0).Sum(m => m.Quantity)), ListTools.Red)
        .Total(Texts.Get("Label.Sorties"), all => ScreenAmounts.Quantity(-all.Where(m => m.Quantity < 0).Sum(m => m.Quantity)), "#008080")
        .Sum(Texts.Get("Label.ValeurDesEntrees"), m => m.Quantity > 0 ? m.Quantity * m.Cost : 0m).Needs(RightsCatalog.SeeCosts)
        .Sum(Texts.Get("Label.Consommation"), m => m.Quantity < 0 ? -m.Quantity * m.Cost : 0m).Needs(RightsCatalog.SeeCosts)
        .Sum(Texts.Get("Label.ValeurDesSorties"), m => m.Quantity < 0 ? -m.Quantity * m.Price : 0m, ListTools.Navy, true);

    private static RecordListDefinition StockCard() => new RecordListDefinition<StockCardLine>("StockCard", Texts.Get("Label.MouvementsDesStocks"))
        .OnTab(Texts.Get("Label.ParPeriode"))
        .ForPeriod(StockCardLine.All, PeriodKind.Month)
        .Column(Texts.Get("Label.Ref"), 90, s => s.Article.Reference)
        .Column(Texts.Get("Label.Article"), 240, s => s.Article.Name)
        .Column(ShopSettings.Text("ClassName1"), 120, s => s.Article.Family)
        .Quantity(Texts.Get("Label.Entrees"), 90, s => s.In, _ => ListTools.Red)
        .Quantity(Texts.Get("Label.Sorties"), 90, s => s.Out, _ => "#008080")
        .Quantity(Texts.Get("Label.Solde"), 90, s => s.In - s.Out, s => ListTools.SignInk(s.In - s.Out))
        .Quantity(Texts.Get("Label.StockActuel"), 90, s => s.Article.Stock)
        .Total(Texts.Get("Label.Entrees"), all => ScreenAmounts.Quantity(all.Sum(s => s.In)), ListTools.Red)
        .Total(Texts.Get("Label.Sorties"), all => ScreenAmounts.Quantity(all.Sum(s => s.Out)), "#008080", true);

    private static async void EditAlert(Window owner, ShopArticle article)
    {
        var values = FormDialog.Ask(owner, Texts.Get("Label.SeuilLimite"), new[] { FormField.Info("Name", Texts.Get("Label.Article"), article.Name), FormField.Number("Level", Texts.Get("Label.QuantiteMinimale"), article.AlertLevel).Required() }, 1, 400, 290, colour: "#FF9900");
        if (values != null)
        {
            var changed = article.Copy();
            changed.AlertLevel = values.Number("Level");
            await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(changed));
        }
    }

    private static async void CountArticle(Window owner, ShopArticle article)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.ModifierLaQuantite"),
            new[]
            {
                FormField.Info("Name", Texts.Get("Label.Article"), article.Name).Wide(),
                FormField.Info("Now", Texts.Get("Label.Actuellement"), ScreenAmounts.Quantity(article.Stock)),
                FormField.Number("Counted", Texts.Get("Label.QuantiteReellementDisponible"), Math.Max(0m, article.Stock)).Required(),
                FormField.OpenChoice("Reason", Texts.Get("Label.MotifDuManque"), Texts.Get("Label.VolCassePerimeCadeauAutre").Split('|')),
                FormField.Notes("Remark", Texts.Get("Label.ExpliquezPourquoi")),
            },
            2,
            580,
            400);
        if (values == null || values.Number("Counted") == article.Stock)
        {
            return;
        }

        var photos = new PhotoBasket(new[] { article });
        if (values.Number("Counted") < article.Stock && PhotoRules.IsDamage(values.Text("Reason")))
        {
            PhotoDialog.Show(owner, photos);
            if (photos.Missing != null)
            {
                ScreenCatalog.Notify(owner, Texts.Format("Photo.NeededNotSaved", article.Name));
                return;
            }
        }

        await ShopDesk.RunAsync(owner, () => ShopDesk.WithPhotosAsync(photos.Photos, ids => ShopDesk.CountAsync(new[] { article }, values.Number("Counted"), values.Text("Reason"), values.Text("Remark"), ids)));
    }

    private static async void ResetAll(Window owner)
    {
        if (ScreenCatalog.Ask(owner, Texts.Get("Label.MettreAZeroLaQuantiteDeTOUSLesArticlesChaqueCorr"), yesIsDefault: false, warning: true))
        {
            var left = ShopArticle.All.Where(a => a.Stock != 0).ToList();
            var isSaved = true;
            for (var i = 0; i < left.Count && isSaved; i += ShopDesk.RowsAtOnce)
            {
                var part = left.Skip(i).Take(ShopDesk.RowsAtOnce).ToList();
                isSaved = await ShopDesk.RunAsync(owner, () => ShopDesk.CountAsync(part, 0m, Texts.Get("Label.MiseAZero"), string.Empty)) != null;
            }
        }
    }
}
