using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;

namespace Facturation.App.Views.Shared;

/// <summary>The home screen. Layout only, plus a timer that refreshes the clock once a minute while the page is showing.</summary>
public partial class HomeView : UserControl
{
    /// <summary>Creates the view.</summary>
    public HomeView()
    {
        InitializeComponent();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        timer.Tick += (_, _) => (DataContext as HomeViewModel)?.RefreshClock();
        Loaded += (_, _) => timer.Start();
        Unloaded += (_, _) => timer.Stop();
    }

    /// <summary>A menu line was pressed. Lines that name a layout-only screen open it in its own modal window.</summary>
    private void OnEntryClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is NavEntry { ScreenKey: not null } entry)
        {
            ScreenCatalog.Open(entry.ScreenKey, Window.GetWindow(this));
        }
    }
}
