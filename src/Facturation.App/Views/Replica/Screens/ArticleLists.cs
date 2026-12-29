using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The article dictionary, its form, the families and the price list.</summary>
internal static class ArticleLists
{
    /// <summary>The article dictionary.</summary>
    internal static RecordListDefinition Dictionary() => new RecordListDefinition<ShopArticle>("Articles", Texts.Get("Label.DictionnaireDArticles"), () => ShopArticle.All)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => Edit(w, null)).Needs(RightsCatalog.EditArticles)
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", Remove).Needs(RightsCatalog.EditArticles)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", Edit, true).Needs(RightsCatalog.EditArticles)
        .RowButton("Trace", Texts.Get("Label.Trace"), ListTools.HistoryGlyph, "#44546A", (w, a) => ListTools.Open(w, StockLists.Trace(a))).ForReading().Needs(RightsCatalog.StockMovements)
        .RowButton("Sheet", Texts.Get("Label.FicheTechnique"), ListTools.DocumentGlyph, ListTools.Green, ShowSheet).ForReading()
        .Button("Families", Texts.Get("Label.Familles"), "\uE8B7", "#C000B0", w => ListTools.Open(w, Families())).Needs(RightsCatalog.EditArticles)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiqueCompteurFamille"), 1, (o, all) => o == 0 ? all.OrderBy(a => a.Name) : o == 2 ? all.OrderBy(a => a.Family) : all)
        .Filter(Texts.Get("Label.Type"), Texts.Get("Label.ArticlesServicesKitsTous"), 3, (o, a) => o == 3 || a.Kind == Kinds[o == 0 ? 0 : o == 1 ? 1 : 3])
        .Column(Texts.Get("Label.Ref"), 110, a => a.Reference)
        .Column(Texts.Get("Label.Designation"), 280, a => a.Name)
        .Column(ShopSettings.Text("ClassName1"), 130, a => a.Family)
        .Column(Texts.Get("Label.CodeBarre"), 110, a => a.Code)
        .Amount(Texts.Get("Label.PrixDAchat"), 100, a => a.Cost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.PrixDeVente"), 100, a => a.Price)
        .Quantity(Texts.Get("Label.Qte"), 70, a => a.Stock)
        .Total(Texts.Get("Label.NombreDArticles"), all => all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The price list.</summary>
    internal static RecordListDefinition Prices() => new RecordListDefinition<ShopArticle>("Prices", Texts.Get("Label.ListeDesPrix"), () => ShopArticle.All)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditPrice, true).Needs(RightsCatalog.EditArticles)
        .RowButton("Details", Texts.Get("Label.Details"), ListTools.DetailsGlyph, "#333B47", (w, a) => ListTools.Open(w, ReceiptsOf(a))).ForReading().Needs(RightsCatalog.SeeCosts)
        .RowButton("History", Texts.Get("Prices.History"), ListTools.HistoryGlyph, "#44546A", (w, a) => ListTools.Open(w, PriceHistory(a))).ForReading().Needs(RightsCatalog.ActivityLog)
        .Button("Changes", Texts.Get("Prices.AllChanges"), ListTools.HistoryGlyph, "#44546A", w => ListTools.Open(w, PriceHistory(null))).ForReading().Needs(RightsCatalog.ActivityLog)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiquePrixDAchatPrixDeVenteMarge"), 0, (o, all) => o switch
        {
            0 => all.OrderBy(a => a.Name),
            1 => all.OrderByDescending(a => a.Cost),
            2 => all.OrderByDescending(a => a.NetPrice),
            _ => all.OrderByDescending(Margin),
        })
        .Filter(Texts.Get("Label.Afficher"), Texts.Get("Label.TousSoldesAnomalies"), 0, (o, a) => o == 0 || (o == 1 ? a.SaleDiscount > 0 : a.PriceWithoutVat <= a.Cost))
        .Column(Texts.Get("Label.Ref"), 90, a => a.Reference, HorizontalAlignment.Left, PriceInk)
        .Column(Texts.Get("Label.Designation"), 220, a => a.Name, HorizontalAlignment.Left, PriceInk)
        .Column(ShopSettings.Text("ClassName1"), 100, a => a.Family)
        .Amount(Texts.Get("Label.PrixDAchatM"), 95, a => a.Cost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.DernierPrix"), 95, a => a.LastCost).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Label.PrixDeVenteHT"), 100, a => a.PriceWithoutVat, PriceInk)
        .Column(Texts.Get("Label.Marge"), 70, a => ScreenAmounts.Quantity(Margin(a)) + " %", HorizontalAlignment.Right, a => ListTools.SignInk(Margin(a)) ?? ListTools.Green).Needs(RightsCatalog.SeeCosts)
        .Column(Texts.Get("Label.Solde"), 60, a => a.SaleDiscount == 0 ? string.Empty : ScreenAmounts.Quantity(a.SaleDiscount) + " %", HorizontalAlignment.Center)
        .Column(Texts.Get("Label.TVA"), 50, a => ScreenAmounts.Quantity(a.VatRate) + " %", HorizontalAlignment.Center)
        .Amount(Texts.Get("Label.PrixDeVenteTTC"), 105, a => a.PriceWithVat)
        .Quantity(Texts.Get("Label.Qte"), 60, a => a.Stock)
        .Explain(ListTools.Red, Texts.Get("Label.AnomaliePrixDeVentePrixDAchat")).Needs(RightsCatalog.SeeCosts)
        .Total(Texts.Get("Label.NombreDArticles"), all => all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    internal static string[] Kinds => Texts.Get("Label.ArticleServiceProductionKit").Split('|');

    /// <summary>Adds an article, or changes the one given.</summary>
    internal static async void Edit(Window owner, ShopArticle article)
    {
        var a = article ?? new ShopArticle(string.Empty, string.Empty, string.Empty, ShopBook.Families.FirstOrDefault() ?? string.Empty, 0m, 0m, 0m) { AlertLevel = ShopSettings.Number("DefaultAlert"), VatRate = ShopSettings.Number("Vat") };
        var classes = Enumerable.Range(2, (int)ShopSettings.Number("ClassCount")).Select(i => FormField.Text("Class" + i, ShopSettings.Text("ClassName" + i), i == 2 ? a.Class2 : a.Class3));
        var values = FormDialog.Ask(
            owner,
            article == null ? Texts.Get("Label.NouvelArticle") : Texts.Get("Label.ModifierLArticle"),
            new[]
            {
                FormField.Text("Name", Texts.Get("Label.Designation"), a.Name).Required().Wide(),
                FormField.OpenChoice("Family", ShopSettings.Text("ClassName1"), ShopBook.Families, a.Family),
                FormField.Choice("Kind", Texts.Get("Label.Type"), Kinds, a.Kind),
                FormField.Text("Unit", Texts.Get("Label.Unite"), a.Unit),
                FormField.Text("Reference", Texts.Get("Label.Reference"), a.Reference),
                FormField.Text("Code", Texts.Get("Label.CodeBarreVideAutomatique"), a.Code),
                FormField.Text("Location", Texts.Get("Label.Localisation"), a.Location),
                FormField.Number("Cost", Texts.Get("Label.PrixDAchat"), a.Cost).Needs(RightsCatalog.SeeCosts),
                FormField.Number("Price", PriceTextExtension.For("Label.PrixDeVente"), a.Price).Required(),
                FormField.Number("Vat", Texts.Get("Label.TVAPct"), a.VatRate),
                FormField.Number("Alert", Texts.Get("Label.SeuilLimite"), a.AlertLevel),
                article == null ? FormField.Number("Stock", Texts.Get("Label.StockInitial")) : FormField.Info("Stock", Texts.Get("Label.QuantiteEnStock"), ScreenAmounts.Quantity(a.Stock)),
                FormField.Check("Favourite", Texts.Get("Label.FavoriEcranTactile"), a.IsFavourite),
            }.Concat(classes).Append(FormField.Notes("Notes", Texts.Get("Label.FicheTechnique"), a.Notes)).ToList(),
            3,
            780,
            560,
            v => Clash(article, v));
        if (values == null)
        {
            return;
        }

        var saved = article?.Copy() ?? new ShopArticle(string.Empty, string.Empty, string.Empty, string.Empty, values.Number("Stock"), 0m, 0m);
        saved.Name = values.Text("Name");
        saved.Family = values.Text("Family");
        saved.Class2 = values.All.ContainsKey("Class2") ? values.Text("Class2") : saved.Class2;
        saved.Class3 = values.All.ContainsKey("Class3") ? values.Text("Class3") : saved.Class3;
        saved.Kind = values.Text("Kind");
        saved.Unit = values.Text("Unit");
        saved.Code = values.Text("Code").Length > 0 ? values.Text("Code") : NextCode();
        saved.Reference = values.Text("Reference").Length > 0 ? values.Text("Reference") : "REF-" + saved.Code;
        saved.Location = values.Text("Location");
        saved.Cost = values.Number("Cost");
        saved.Price = values.Number("Price");
        saved.VatRate = values.Number("Vat");
        saved.AlertLevel = values.Number("Alert");
        saved.IsFavourite = values.Checked("Favourite");
        saved.Notes = values.Text("Notes");
        await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(saved));
    }

    /// <summary>The next free automatic barcode.</summary>
    internal static string NextCode() => NextCode(new HashSet<string>(ShopArticle.All.Select(a => a.Code)));

    /// <summary>The next free article number.</summary>
    /// <param name="used">Every code in use.</param>
    internal static string NextCode(ICollection<string> used)
    {
        var next = 6001;
        while (used.Contains(next.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        {
            next++;
        }

        return next.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Clash(ShopArticle article, FormValues values)
    {
        bool Taken(string text, Func<ShopArticle, string> of) => text.Length > 0 && ShopArticle.All.Any(a => a != article && of(a) == text);
        return Taken(values.Text("Code"), a => a.Code) ? Texts.Get("Label.CeCodeBarreEstDejaUtilise")
            : Taken(values.Text("Reference"), a => a.Reference) ? Texts.Get("Label.CetteReferenceEstDejaUtilisee")
            : null;
    }

    private static async void Remove(Window owner, ShopArticle article)
    {
        if (ShopBook.Documents.Any(d => d.Lines.Any(l => l.Article == article)))
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CetArticleADejaEteAcheteOuVenduIlNePeutPasEtreSu"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLArticleP0", article.Name), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(article));
        }
    }

    private static void ShowSheet(Window owner, ShopArticle article) => DocumentPreview.Show(owner, new PrintModel
    {
        Title = Texts.Get("Label.FicheTechnique"),
        Number = article.Reference,
        Party = new[]
        {
            new PrintFigure(Texts.Get("Label.Designation"), article.Name, true),
            new PrintFigure(Texts.Get("Label.Famille"), article.Family),
            new PrintFigure(Texts.Get("Label.Type"), article.Kind),
            new PrintFigure(Texts.Get("Label.Unite"), article.Unit),
            new PrintFigure(Texts.Get("Label.CodeBarre"), article.Code),
            new PrintFigure(Texts.Get("Label.Localisation"), article.Location),
            new PrintFigure(Texts.Get("Label.PrixDeVente"), ShopDocuments.Dinars(article.NetPrice)),
        },
        Notes = new[] { article.Notes },
    });

    private static RecordListDefinition Families() => new RecordListDefinition<string>("Families", Texts.Get("Label.Familles"), () => ShopBook.Families)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditFamily(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveFamily)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditFamily, true)
        .Column(Texts.Get("Label.Famille"), 400, f => f)
        .Column(Texts.Get("Label.NombreDArticles"), 150, f => ShopArticle.All.Count(a => a.Family == f).ToString(System.Globalization.CultureInfo.InvariantCulture), HorizontalAlignment.Center);

    private static async void EditFamily(Window owner, string family)
    {
        var values = FormDialog.Ask(
            owner, Texts.Get("Label.Famille"), new[] { FormField.Text("Name", Texts.Get("Label.Famille"), family).Required() }, 1, 420, 220,
            v => v.Text("Name") != family && ShopBook.Families.Contains(v.Text("Name")) ? Texts.Get("Label.CetteFamilleExisteDeja") : null);
        if (values == null)
        {
            return;
        }

        await ShopDesk.RunAsync(owner, () => ShopDesk.SaveFamilyAsync(family, values.Text("Name")));
    }

    private static async void RemoveFamily(Window owner, string family)
    {
        if (ShopArticle.All.Any(a => a.Family == family))
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CetteFamilleContientDesArticlesElleNePeutPasEtre"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLaFamilleP0", family), yesIsDefault: false))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveFamilyAsync(family));
        }
    }

    private static decimal Margin(ShopArticle article) => article.Cost == 0 ? 0m : decimal.Round((article.PriceWithoutVat - article.Cost) * 100m / article.Cost, 2);

    private static string PriceInk(ShopArticle article) => article.PriceWithoutVat <= article.Cost ? ListTools.Red : null;

    private static async void EditPrice(Window owner, ShopArticle article)
    {
        var chosen = ChoiceDialog.Ask(owner, article.Name, Texts.Get("Label.PrixDeVente"), Texts.Get("Label.SoldePct"), Texts.Get("Label.SupprimerLeSolde"));
        var changed = article.Copy();
        if (chosen == 2)
        {
            changed.Discount = 0m;
        }
        else if (chosen >= 0)
        {
            var isPrice = chosen == 0;
            var values = FormDialog.Ask(
                owner,
                isPrice ? Texts.Get("Label.PrixDeVente") : Texts.Get("Label.SoldePct"),
                new[] { FormField.Info("Name", Texts.Get("Label.Article"), article.Name), FormField.Number("Value", isPrice ? PriceTextExtension.For("Label.PrixDeVenteHT") : Texts.Get("Label.RemiseEnPct"), isPrice ? article.Price : article.Discount).Required() },
                1,
                400,
                290,
                v => !isPrice && v.Number("Value") > 100 ? Texts.Get("Label.LaRemiseNePeutPasDepasser100Pct") : null);
            if (values == null)
            {
                return;
            }

            changed.Price = isPrice ? values.Number("Value") : article.Price;
            changed.Discount = isPrice ? article.Discount : values.Number("Value");
        }

        if (chosen >= 0)
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(changed));
        }
    }

    /// <summary>The old and new prices, the newest first.</summary>
    /// <param name="article">The article, or null for every one.</param>
    internal static RecordListDefinition PriceHistory(ShopArticle article) => new RecordListDefinition<PriceChange>(
            "PriceHistory",
            article == null ? Texts.Get("Prices.AllChanges") : Texts.Format("Prices.HistoryOf", article.Name),
            () => Enumerable.Reverse(ShopBook.PriceChanges).Where(p => p.IsVisible && (article == null || p.Article == article)))
        .Dated(p => p.Date, PeriodKind.All)
        .When(p => p.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, p => p.User)
        .Column(Texts.Get("Label.Designation"), 200, p => p.Article.Name)
        .Amount(Texts.Get("Prices.Before"), 95, p => p.Price.Before)
        .Amount(Texts.Get("Prices.After"), 95, p => p.Price.After, p => ListTools.SignInk(p.Price.After - p.Price.Before))
        .Amount(Texts.Get("Prices.CostBefore"), 95, p => p.Cost.Before).Needs(RightsCatalog.SeeCosts)
        .Amount(Texts.Get("Prices.CostAfter"), 95, p => p.Cost.After).Needs(RightsCatalog.SeeCosts)
        .Column(Texts.Get("Label.Solde"), 100, p => Percent(p.Discount), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.TVA"), 100, p => Percent(p.VatRate), HorizontalAlignment.Center)
        .Column(Texts.Get("Prices.Source"), 130, p => p.Source.Length == 0 ? Texts.Get("Prices.Typed") : Texts.Format("Prices.Purchase", p.Source))
        .Total(Texts.Get("Label.Operations"), all => all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>"10 % → 20 %" when it changed, otherwise nothing.</summary>
    private static string Percent((decimal Before, decimal After) rate) =>
        PriceChange.Differs(rate) ? ScreenAmounts.Quantity(rate.Before) + " % \u2192 " + ScreenAmounts.Quantity(rate.After) + " %" : string.Empty;

    /// <summary>The purchases of one article, the newest first.</summary>
    internal static RecordListDefinition ReceiptsOf(ShopArticle article) => new RecordListDefinition<TradeLine>(
            "Receipts", Texts.Format("Label.ArrivagesP0", article.Name), () => ShopBook.Of(TradeKind.Purchase).Where(d => !d.Cancelled).SelectMany(d => d.Lines).Where(l => l.Article == article).OrderByDescending(l => l.Document.Date))
        .When(l => l.Document.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, l => l.Document.User)
        .Column(Texts.Get("Label.NBon"), 90, l => l.Document.Number)
        .Column(Texts.Get("Label.Fournisseurs"), 220, l => l.Document.Party.Name)
        .Quantity(Texts.Get("Label.Qte"), 70, l => l.Quantity)
        .Amount(Texts.Get("Label.PrixDAchat"), 100, l => l.Cost)
        .Amount(Texts.Get("Label.PrixDeVente"), 100, l => l.Price);
}
