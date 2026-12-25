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

    /// <summary>The backup window; the reminder in the bottom bar follows what was done there.</summary>
    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        var shell = (ShellViewModel)DataContext;
        ScreenCatalog.Show(new BackupScreen(shell.Backups), this, 640, 430);
        await shell.RefreshBackupReminderAsync();
    }

    private async void OnRestore(object sender, RoutedEventArgs e) => await RestoreAsync();

    /// <summary>The restore window, also offered on the first-run screen. After a restore everybody signs in again.</summary>
    internal async System.Threading.Tasks.Task RestoreAsync()
    {
        var shell = (ShellViewModel)DataContext;
        if (ScreenCatalog.Show(new RestoreScreen(shell.Backups), this, 760, 560).IsRestored)
        {
            await shell.StartAgainAsync();
        }
    }

    private void OnQuit(object sender, RoutedEventArgs e) => Close();

    private void OnCalculator(object sender, RoutedEventArgs e) => Process.Start("calc.exe");
}
