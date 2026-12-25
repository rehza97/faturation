using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>
/// What each person may open: a tree of tick boxes by menu, one set per person. The ticks are kept in memory only and block nothing yet:
/// the real rights are the roles checked by the service.
/// </summary>
internal sealed class RightsScreen : UserControl
{
    private static readonly Dictionary<string, HashSet<string>> Refused = new();
    private readonly ComboBox _user = new() { Width = 260, Height = 28, MinHeight = 0, Padding = new Thickness(5, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14 };
    private readonly TreeView _tree = new() { BorderThickness = new Thickness(1), Margin = new Thickness(18, 8, 18, 8) };

    /// <summary>Creates the screen.</summary>
    public RightsScreen()
    {
        _user.ItemsSource = Texts.Get("Label.GerantCaissierMagasinier").Split('|');
        _user.SelectedIndex = 0;
        _user.SelectionChanged += (_, _) => ShowTree();
        AutomationProperties.SetAutomationId(_user, "Rights.User");
        AutomationProperties.SetAutomationId(_tree, "Rights.Tree");
        var top = new StackPanel
        {
            Margin = new Thickness(18, 6, 18, 0),
            Children =
            {
                new TextBlock { Text = Texts.Get("Label.DroitsDAcces"), FontSize = 34 },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = Texts.Get("Label.Utilisateur2"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, _user } },
            },
        };
        var bottom = new DockPanel { Margin = new Thickness(18, 0, 8, 12) };
        var close = FormButtons.Create(Texts.Get("Label.Fermer"), "Rights.Close", (_, _) => Window.GetWindow(this)?.Close());
        DockPanel.SetDock(close, Dock.Right);
        bottom.Children.Add(close);
        bottom.Children.Add(new TextBlock { Text = Texts.Get("Label.CesCasesNeBloquentEncoreRienLesVraisDroitsSontLe"), FontSize = 12, Foreground = Brushes.Firebrick, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Background = Brushes.White, Children = { top, bottom, _tree } };
        ShowTree();
    }

    private static (string Menu, string Items)[] Menus => new[]
    {
        (Texts.Get("Label.Ventes"), Texts.Get("Label.NouvelleVenteHistoriqueDesVentesRetoursClientsAn")),
        (Texts.Get("Label.Achats"), Texts.Get("Label.NouvelAchatHistoriqueDesAchatsRetoursFournisseur")),
        (Texts.Get("Label.Stocks"), Texts.Get("Label.StocksMouvementsInventaireModifierUneQuantiteMis")),
        (Texts.Get("Label.Fichiers"), Texts.Get("Label.ArticlesListeDesPrixFournisseursClientsVersement")),
        (Texts.Get("Label.Outils"), Texts.Get("Label.ParametresMouchardImporterExcelExporterExcelSauv")),
        (Texts.Get("Label.InformationsVisibles"), Texts.Get("Label.PrixDAchatQuantiteDisponibleBeneficeSoldeInitial")),
    };

    private HashSet<string> RefusedNow
    {
        get
        {
            var user = (string)_user.SelectedItem;
            if (!Refused.TryGetValue(user, out var refused))
            {
                refused = new HashSet<string>();
                Refused[user] = refused;
            }

            return refused;
        }
    }

    private void ShowTree()
    {
        var refused = RefusedNow;
        _tree.Items.Clear();
        foreach (var (menu, items) in Menus)
        {
            var boxes = items.Split('|').Select(item => Box(item, !refused.Contains(menu + "/" + item))).ToList();
            var all = Box(menu, boxes.Any(b => b.IsChecked == true));
            var node = new TreeViewItem { Header = all, IsExpanded = true };
            foreach (var box in boxes)
            {
                var name = menu + "/" + ((TextBlock)box.Content).Text;
                box.Checked += (_, _) => refused.Remove(name);
                box.Unchecked += (_, _) => refused.Add(name);
                box.Click += (_, _) => all.IsChecked = boxes.Any(b => b.IsChecked == true);
                node.Items.Add(new TreeViewItem { Header = box });
            }

            all.Click += (_, _) => boxes.ForEach(b => b.IsChecked = all.IsChecked);
            _tree.Items.Add(node);
        }
    }

    private static CheckBox Box(string text, bool isTicked)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, FontSize = 14 }, IsChecked = isTicked, Margin = new Thickness(0, 1, 0, 1) };
        AutomationProperties.SetName(box, text);
        return box;
    }
}
