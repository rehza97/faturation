using System.Windows;
using System.Windows.Controls;
using Facturation.App.ViewModels;

namespace Facturation.App.Views.Setup;

/// <summary>The first-run form. The code-behind only connects the two password boxes.</summary>
public partial class FirstRunView : UserControl
{
    /// <summary>Creates the view.</summary>
    public FirstRunView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => ShopBox.Focus();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is FirstRunViewModel model)
        {
            model.ClearSecretsRequested += () =>
            {
                PasswordBox.Clear();
                ConfirmBox.Clear();
            };
        }
    }

    /// <summary>A replacement PC: the shop comes from a backup instead of being created.</summary>
    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is ShellWindow shell)
        {
            await shell.RestoreAsync();
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is FirstRunViewModel model)
        {
            model.Password = PasswordBox.Password;
        }
    }

    private void OnConfirmChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is FirstRunViewModel model)
        {
            model.PasswordConfirm = ConfirmBox.Password;
        }
    }
}
