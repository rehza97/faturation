using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The activity log and the two help windows.</summary>
internal static class HelpScreens
{
    /// <summary>Who did what, and when.</summary>
    internal static RecordListDefinition ActivityLog() => new RecordListDefinition<ActivityRecord>("Activity", Texts.Get("Label.QuiFaitQuoiEtQuand"), () => Enumerable.Reverse(ShopBook.Activity))
        .Dated(a => a.Date, PeriodKind.Day)
        .Column(Texts.Get("Label.Utilisateur2"), 120, x => x.User)
        .Column(Texts.Get("Label.Poste"), 100, _ => System.Environment.MachineName)
        .When(a => a.Date)
        .Column(Texts.Get("Label.Theme"), 180, a => a.Theme)
        .Column(Texts.Get("Label.Quoi"), 300, a => a.What)
        .Total(Texts.Get("Label.Operations"), all => all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The user guide, installed beside the program (docs/guide).</summary>
    private static string GuideFile => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Guide-utilisateur.pdf");

    /// <summary>Opens the user guide. A PC that cannot show a PDF gets the short guide instead.</summary>
    internal static void ShowGuide(Window owner)
    {
        try
        {
            if (File.Exists(GuideFile))
            {
                Process.Start(new ProcessStartInfo(GuideFile) { UseShellExecute = true })?.Dispose();
                return;
            }
        }
        catch (Win32Exception)
        {
            // No program for PDF files on this PC.
        }

        ShowShortGuide(owner);
    }

    /// <summary>The guide in seven lines, which can be printed.</summary>
    private static void ShowShortGuide(Window owner) => DocumentPreview.Show(owner, new PrintModel
    {
        Title = Texts.Get("Label.Documentation"),
        Number = Texts.Get("Label.PriseEnMain"),
        Notes = new[]
        {
            Texts.Get("Label.1VendreVentesNouvelleVenteScannezOuDoubleCliquez"),
            Texts.Get("Label.2EncaisserTapezLaSommeRecueEntreePuisValiderCoch"),
            Texts.Get("Label.3CorrigerLHistoriqueDesVentesAnnuleUnBonRetoursC"),
            Texts.Get("Label.4AcheterAchatsNouvelAchatChoisissezLeFournisseur"),
            Texts.Get("Label.5CompterStocksInventaireChaqueCorrectionEstGarde"),
            Texts.Get("Label.6SuivreLArgentCaisseVersementsFraisGenerauxEtBan"),
            Texts.Get("Label.7ToutesLesListesF10PourChercherDoubleClicPourOuv"),
        },
    });

    /// <summary>The name and version of the program.</summary>
    internal static void ShowAbout(Window owner) =>
        ScreenCatalog.Notify(
            owner,
            Texts.Format("Label.FacturationCaisseVersionP0FonctionneSurCePCSansI", Assembly.GetExecutingAssembly().GetName().Version.ToString(3))
            + (Texts.SupportContact.Length > 0 ? Environment.NewLine + Texts.Format("About.Support", Texts.SupportContact) : string.Empty));
}
