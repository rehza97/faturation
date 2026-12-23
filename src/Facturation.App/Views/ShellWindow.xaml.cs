using System.Windows;
using Facturation.App.ViewModels;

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
}
