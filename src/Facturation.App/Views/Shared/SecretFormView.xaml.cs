using System.Windows;
using System.Windows.Controls;
using Facturation.App.ViewModels;

namespace Facturation.App.Views.Shared;

/// <summary>The form to change a password or PIN. The code-behind only connects the password boxes, which WPF does not let XAML bind.</summary>
public partial class SecretFormView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SecretFormView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => CurrentBox.Visibility = DataContext is SecretFormViewModel { HasUsername: true } ? Visibility.Collapsed : Visibility.Visible;
        Loaded += (_, _) => CurrentBox.Focus();
    }

    private void OnTyped(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SecretFormViewModel model)
        {
            return;
        }

        var typed = ((PasswordBox)sender).Password;
        if (sender == CurrentBox)
        {
            model.Proof = typed;
        }
        else if (sender == NewBox)
        {
            model.NewSecret = typed;
        }
        else
        {
            model.Repeated = typed;
        }
    }
}
