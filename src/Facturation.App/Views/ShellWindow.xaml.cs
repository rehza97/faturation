using System.Diagnostics;
using System.Windows;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;

namespace Facturation.App.Views;

/// <summary>The main window. It shows whatever screen the <see cref="ShellViewModel"/> chose and contains no logic.</summary>
public partial class ShellWindow : Window
{
    /// <summary>Creates the window for <paramref name="shell"/>.</summary>
    public ShellWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
        Closed += (_, _) => shell.Stop();
    }

    /// <summary>A list window's own Fermer button was pressed: go back to the home page.</summary>
    private void OnListClosed(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ShellViewModel shell && shell.ShowHomeCommand.CanExecute(null))
        {
            shell.ShowHomeCommand.Execute(null);
        }
    }

    /// <summary>A menu line that opens a screen; its Tag names the screen.</summary>
    private void OnScreen(object sender, RoutedEventArgs e) => ScreenCatalog.Open((string)((FrameworkElement)sender).Tag, this);

    private void OnQuit(object sender, RoutedEventArgs e) => Close();

    private void OnCalculator(object sender, RoutedEventArgs e) => Process.Start("calc.exe");
}
