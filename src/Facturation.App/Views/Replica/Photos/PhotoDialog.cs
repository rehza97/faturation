using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services.Phone;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>Takes photos of articles that come back or are damaged, with a phone.</summary>
internal sealed class PhotoDialog : UserControl
{
    private readonly PhotoBasket _basket;
    private readonly PhonePanel _phone;
    private readonly StackPanel _articles = new();

    private PhotoDialog(PhotoBasket basket)
    {
        _basket = basket;
        _phone = new PhonePanel(basket.Articles.Select(a => a.Name).ToList(), TakeFromPhone) { Margin = new Thickness(24, 14, 24, 0) };
        DockPanel.SetDock(_phone, Dock.Left);
        var body = new DockPanel
        {
            Children = { _phone, new ScrollViewer { Content = _articles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 14, 0) } },
        };
        var done = FormButtons.Create(Texts.Get("Photo.Done"), "Photo.Done", (_, _) => Window.GetWindow(this)?.Close(), 150);
        done.IsDefault = true;
        Content = WindowParts.Page(Texts.Get("Photo.Title"), "#1F4E79", body, done);
        Draw();
    }

    /// <summary>Shows the window and waits. The basket holds the photos afterwards.</summary>
    internal static void Show(Window owner, PhotoBasket basket)
    {
        var dialog = new PhotoDialog(basket);
        try
        {
            ScreenCatalog.Show(dialog, owner, 980, 760);
        }
        finally
        {
            dialog._phone.Close();
        }
    }

    /// <summary>The picture is made small on the thread of the phone; only the result goes to the window.</summary>
    private PhotoAnswer TakeFromPhone(int article, byte[] photo)
    {
        var jpeg = PhotoShrinker.ToJpeg(photo);
        return jpeg == null ? PhotoAnswer.Unreadable : Dispatcher.Invoke(() => Add(_basket.Articles[article], jpeg)) ? PhotoAnswer.Taken : PhotoAnswer.Full;
    }

    private bool Add(ShopArticle article, byte[] jpeg)
    {
        var isAdded = _basket.TryAdd(article, jpeg);
        Draw();
        return isAdded;
    }

    private void Draw()
    {
        _articles.Children.Clear();
        for (var i = 0; i < _basket.Articles.Count; i++)
        {
            _articles.Children.Add(ArticleBox(_basket.Articles[i], i));
        }
    }

    private UIElement ArticleBox(ShopArticle article, int place)
    {
        var photos = _basket.Of(article).ToList();
        var name = new TextBlock { Text = article.Name, FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
        var state = new TextBlock
        {
            Text = photos.Count == 0 ? Texts.Get("Photo.None") : Texts.Format("Photo.Count", photos.Count),
            FontSize = 13,
            Foreground = photos.Count == 0 ? Brushes.Firebrick : Brushes.DarkGreen,
            Margin = new Thickness(0, 2, 0, 4),
        };
        AutomationProperties.SetAutomationId(state, "Photo.State" + place);
        var pictures = new WrapPanel();
        foreach (var photo in photos)
        {
            pictures.Children.Add(PictureOf(photo));
        }

        return new Border
        {
            BorderBrush = Brushes.Silver,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 10),
            Margin = new Thickness(0, 6, 6, 6),
            Child = new StackPanel { Children = { name, state, pictures } },
        };
    }

    private UIElement PictureOf(ProofPhoto photo)
    {
        var picture = new Button
        {
            Content = new Image { Source = PhotoShrinker.ToImage(photo.Jpeg, 240), Width = 120, Height = 100, Stretch = Stretch.Uniform },
            Background = Brushes.White,
            Padding = new Thickness(2),
            ToolTip = Texts.Get("Picture.Enlarge"),
        };
        picture.Click += (_, _) => PhotoViewer.Enlarge(Window.GetWindow(this), photo.Jpeg);
        var remove = FormButtons.Create(Texts.Get("Label.Supprimer"), "Photo.Remove", (_, _) =>
        {
            _basket.Remove(photo);
            Draw();
        });
        remove.Margin = new Thickness(0, 3, 0, 0);
        return new StackPanel { Margin = new Thickness(0, 0, 8, 8), Children = { picture, remove } };
    }
}
