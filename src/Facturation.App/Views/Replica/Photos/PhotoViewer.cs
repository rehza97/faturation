using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Forms;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>Shows the photos kept with a return or a stock correction. Each picture is read when the window opens, not before.</summary>
internal sealed class PhotoViewer : UserControl
{
    private readonly IReadOnlyList<PhotoRow> _photos;
    private readonly WrapPanel _pictures = new() { Margin = new Thickness(16, 10, 0, 0) };

    private PhotoViewer(string title, IReadOnlyList<PhotoRow> photos)
    {
        _photos = photos;
        Content = WindowParts.Page(title, "#1F4E79", new ScrollViewer { Content = _pictures, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            FormButtons.Create(Texts.Get("Label.Fermer"), "Photos.Close", (_, _) => Window.GetWindow(this)?.Close()));
        Loaded += OnLoaded;
    }

    /// <summary>Shows the photos, or says that there is none.</summary>
    internal static void Show(Window owner, string title, IReadOnlyList<PhotoRow> photos)
    {
        if (photos.Count == 0)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Photo.NoneKept"));
            return;
        }

        ScreenCatalog.Show(new PhotoViewer(title, photos), owner, 940, 680);
    }

    /// <summary>Shows one picture large.</summary>
    internal static void Enlarge(Window owner, byte[] jpeg) =>
        ScreenCatalog.Show(new UserControl { Background = Brushes.White, Content = new Image { Source = PhotoShrinker.ToImage(jpeg, 0), Margin = new Thickness(14) } }, owner, 1000, 760);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        for (var i = 0; i < _photos.Count && Window.GetWindow(this) != null; i++)
        {
            var jpeg = await ShopStore.Current.PhotoAsync(_photos[i].Id);
            _pictures.Children.Add(BoxOf(_photos[i], jpeg, i));
        }
    }

    private UIElement BoxOf(PhotoRow photo, byte[] jpeg, int place)
    {
        UIElement picture = new TextBlock { Text = Texts.Get("Photo.NotRead"), Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
        if (jpeg != null)
        {
            var button = new Button { Content = new Image { Source = PhotoShrinker.ToImage(jpeg, 560), Width = 270, Height = 220 }, Background = Brushes.White, ToolTip = Texts.Get("Picture.Enlarge") };
            AutomationProperties.SetAutomationId(button, "Photos.Picture" + place);
            button.Click += (_, _) => Enlarge(Window.GetWindow(this), jpeg);
            picture = button;
        }

        var caption = new TextBlock { Text = ShopBook.CaptionOf(photo), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        return new StackPanel { Width = 280, Margin = new Thickness(0, 0, 14, 14), Children = { picture, caption } };
    }
}
