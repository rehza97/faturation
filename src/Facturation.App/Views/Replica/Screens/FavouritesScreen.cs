using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The touch screen: families on the left, one tile for each article, and the ticket on the right. OK sends the ticket to the sale.</summary>
internal sealed class FavouritesScreen : UserControl
{
    private readonly WrapPanel _tiles = new() { Margin = new Thickness(8) };
    private readonly ListBox _ticket = new() { FontSize = 15, BorderThickness = new Thickness(0) };
    private readonly TextBlock _total = new() { FontSize = 32, FontWeight = FontWeights.Bold, Foreground = Brushes.Red, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly List<KeyValuePair<ShopArticle, decimal>> _lines = new();
    private IReadOnlyList<ShopArticle> _shown;
    private double _size = 120;

    /// <summary>Creates the screen on the favourites, or on every article when there are none yet.</summary>
    public FavouritesScreen()
    {
        AutomationProperties.SetAutomationId(_ticket, "Favourites.Ticket");
        AutomationProperties.SetAutomationId(_total, "Favourites.Total");
        var families = new StackPanel { Width = 170, Margin = new Thickness(8) };
        families.Children.Add(Large(Texts.Get("Label.Favoris"), "Favourites.Starred", () => Show(Sellable.Where(a => a.IsFavourite))));
        families.Children.Add(Large(Texts.Get("Label.Tous"), "Favourites.All", () => Show(Sellable)));
        foreach (var family in ShopBook.Families.Where(Access.MaySell).ToList())
        {
            families.Children.Add(Large(family, "Favourites." + family, () => Show(Sellable.Where(a => a.Family == family))));
        }

        var right = BuildTicket();
        var left = new ScrollViewer { Content = families, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        Content = new DockPanel { Background = Lists.RecordCell.Brush("#CDCDD9"), Children = { left, right, new ScrollViewer { Content = _tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } } };
        Show(Sellable.Any(a => a.IsFavourite) ? Sellable.Where(a => a.IsFavourite) : Sellable);
        ShowTicket(-1);
    }

    /// <summary>The articles and quantities chosen, or null when the window was closed without OK.</summary>
    public IReadOnlyList<KeyValuePair<ShopArticle, decimal>> Result { get; private set; }

    private static IEnumerable<ShopArticle> Sellable => ShopArticle.All.Where(a => Access.MaySell(a.Family));

    private static Button Large(string caption, string automationId, System.Action click)
    {
        var button = FormButtons.Create(caption, automationId, (_, _) => click());
        button.Height = 52;
        button.Margin = new Thickness(0, 0, 0, 6);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    private DockPanel BuildTicket()
    {
        var keys = new UniformButtons(
            Large("+", "Favourites.Plus", () => Change(1)),
            Large("-", "Favourites.Minus", () => Change(-1)),
            Large("x", "Favourites.Times", TypeQuantity),
            Large(Texts.Get("Label.Supr"), "Favourites.Remove", Remove),
            Large("C", "Favourites.Clear", Clear),
            Large(Texts.Get("Label.Zoom"), "Favourites.ZoomOut", () => Zoom(-20)),
            Large(Texts.Get("Label.ZoomPlus"), "Favourites.ZoomIn", () => Zoom(20)),
            Large(Texts.Get("Label.Annuler"), "Favourites.Cancel", () => Window.GetWindow(this)?.Close()),
            Large(Texts.Get("Label.OK"), "Favourites.Ok", Accept));
        var bottom = new StackPanel { Margin = new Thickness(8), Children = { _total, keys } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        return new DockPanel { Width = 330, Background = Brushes.White, Children = { bottom, _ticket } };
    }

    private void Show(IEnumerable<ShopArticle> articles)
    {
        _shown = articles.ToList();
        _tiles.Children.Clear();
        foreach (var article in _shown)
        {
            var tile = Large(article.Name, "Favourites.Tile." + article.Reference, () => Add(article));
            tile.Width = _size;
            tile.Height = _size * 0.8;
            tile.Margin = new Thickness(0, 0, 8, 8);
            tile.Content = new StackPanel
            {
                Margin = new Thickness(6),
                Children =
                {
                    new TextBlock { Text = article.Name, FontSize = _size / 9, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = article.SalePriceText, FontSize = _size / 10, TextAlignment = TextAlignment.Center, Foreground = Lists.RecordCell.Brush(ListTools.Navy) },
                },
            };
            _tiles.Children.Add(tile);
        }

        if (_shown.Count == 0)
        {
            _tiles.Children.Add(new TextBlock { Text = Texts.Get("Label.AucunArticleIciCochezFavoriDansLaFicheDUnArticle"), FontSize = 15 });
        }
    }

    private void ShowTicket(int selected)
    {
        _ticket.ItemsSource = _lines.Select(l => $"{ScreenAmounts.Quantity(l.Value)} x {l.Key.Name}   {ScreenAmounts.Format(l.Value * l.Key.NetPrice)}").ToList();
        _ticket.SelectedIndex = selected;
        _total.Text = ScreenAmounts.Format(_lines.Sum(l => l.Value * l.Key.NetPrice));
    }

    private void Add(ShopArticle article)
    {
        var index = _lines.FindIndex(l => l.Key == article);
        if (index < 0)
        {
            _lines.Add(new KeyValuePair<ShopArticle, decimal>(article, 1m));
            index = _lines.Count - 1;
        }
        else
        {
            _lines[index] = new KeyValuePair<ShopArticle, decimal>(article, _lines[index].Value + 1m);
        }

        ShowTicket(index);
    }

    private void Set(int index, decimal quantity)
    {
        if (index >= 0 && quantity > 0)
        {
            _lines[index] = new KeyValuePair<ShopArticle, decimal>(_lines[index].Key, quantity);
            ShowTicket(index);
        }
    }

    private void Change(decimal step)
    {
        if (_ticket.SelectedIndex >= 0)
        {
            Set(_ticket.SelectedIndex, _lines[_ticket.SelectedIndex].Value + step);
        }
    }

    private void TypeQuantity()
    {
        var index = _ticket.SelectedIndex;
        if (index >= 0)
        {
            var values = FormDialog.Ask(Window.GetWindow(this), _lines[index].Key.Name, new[] { FormField.Number("Quantity", Texts.Get("Label.Quantite"), _lines[index].Value).Required() }, 1, 380, 220);
            Set(index, values?.Number("Quantity") ?? 0m);
        }
    }

    private void Remove()
    {
        if (_ticket.SelectedIndex >= 0)
        {
            _lines.RemoveAt(_ticket.SelectedIndex);
            ShowTicket(_lines.Count - 1);
        }
    }

    private void Clear()
    {
        _lines.Clear();
        ShowTicket(-1);
    }

    private void Zoom(double step)
    {
        _size = System.Math.Min(240, System.Math.Max(80, _size + step));
        Show(_shown);
    }

    private void Accept()
    {
        Result = _lines.ToList();
        Window.GetWindow(this)?.Close();
    }

    /// <summary>Three buttons in each row.</summary>
    private sealed class UniformButtons : System.Windows.Controls.Primitives.UniformGrid
    {
        /// <summary>Creates the grid.</summary>
        public UniformButtons(params Button[] buttons)
        {
            Columns = 3;
            foreach (var button in buttons)
            {
                button.MinWidth = 0;
                button.Margin = new Thickness(2);
                Children.Add(button);
            }
        }
    }
}
