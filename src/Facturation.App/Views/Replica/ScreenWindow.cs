using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Views.Shared;

namespace Facturation.App.Views.Replica;

/// <summary>
/// A screen opened from the home menu in its own window. It is modal: the home window behind it cannot be used until this one is closed.
/// Only the layout is real for now; the screens hold no logic.
/// </summary>
public sealed class ScreenWindow : Window
{
    /// <summary>Creates a window around a screen.</summary>
    /// <param name="content">The screen.</param>
    /// <param name="width">The window width.</param>
    /// <param name="height">The window height.</param>
    /// <param name="owner">The window it opens over.</param>
    /// <param name="maximized">True to fill the screen, as the sale screen does.</param>
    /// <param name="borderless">True when the screen draws its own thin title bar instead of the usual one.</param>
    public ScreenWindow(UserControl content, double width, double height, Window owner, bool maximized = false, bool borderless = false)
    {
        Content = content;
        Width = width;
        Height = height;
        Owner = owner;
        WindowState = maximized ? WindowState.Maximized : WindowState.Normal;
        ShowInTaskbar = false;
        if (borderless)
        {
            WindowStyle = WindowStyle.None;
        }

        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = owner?.Title ?? string.Empty;
        AddHandler(ListWindow.CloseRequestedEvent, new RoutedEventHandler((_, _) => Close()));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }
}
