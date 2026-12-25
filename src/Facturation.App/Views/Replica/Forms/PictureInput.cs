using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>A small picture with "Insérer", "Supprimer" and "Agrandir". The value is the picture as PNG in base64 text, empty for none.</summary>
internal sealed class PictureInput : UserControl
{
    private const int LongestSide = 300;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };

    /// <summary>Creates the control.</summary>
    public PictureInput(string value)
    {
        var buttons = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(FormButtons.Create(Texts.Get("Picture.Insert"), "Picture.Insert", (_, _) => Insert()));
        buttons.Children.Add(FormButtons.Create(Texts.Get("Label.Supprimer"), "Picture.Remove", (_, _) => Show(string.Empty)));
        buttons.Children.Add(FormButtons.Create(Texts.Get("Picture.Enlarge"), "Picture.Enlarge", (_, _) => Enlarge()));
        var frame = new Border { Width = 150, Height = 110, BorderBrush = Brushes.Silver, BorderThickness = new Thickness(1), Child = _image };
        AutomationProperties.SetAutomationId(_image, "Picture.Image");
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { frame, buttons } };
        Show(value);
    }

    /// <summary>Raised when another picture is chosen, or none.</summary>
    public event Action Changed;

    /// <summary>The picture as text.</summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>Turns the text back into a picture; null when it is empty or damaged.</summary>
    internal static BitmapSource Read(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return Decode(new MemoryStream(Convert.FromBase64String(value)));
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException or IOException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Makes a picture small enough to store and gives it as text.</summary>
    internal static string Write(BitmapSource picture)
    {
        var scale = Math.Min(1.0, (double)LongestSide / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(picture, new ScaleTransform(scale, scale))));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return Convert.ToBase64String(stream.ToArray());
    }

    private static BitmapSource Decode(Stream stream)
    {
        using (stream)
        {
            return BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
    }

    private void Show(string value)
    {
        Value = value;
        _image.Source = Read(value);
        Changed?.Invoke();
    }

    private void Insert()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            Show(Write(Decode(File.OpenRead(dialog.FileName))));
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), Texts.Get("Picture.Unreadable"));
        }
    }

    private void Enlarge()
    {
        if (_image.Source != null)
        {
            ScreenCatalog.Show(new UserControl { Background = Brushes.White, Content = new Image { Source = _image.Source, Margin = new Thickness(20) } }, Window.GetWindow(this), 640, 520);
        }
    }
}
