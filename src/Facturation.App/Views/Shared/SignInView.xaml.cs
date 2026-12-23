using System.Windows;
using System.Windows.Controls;
using Facturation.App.ViewModels;

namespace Facturation.App.Views.Shared;

/// <summary>The sign-in form. The code-behind only connects the password box, which WPF does not let XAML bind.</summary>
public partial class SignInView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SignInView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => UsernameBox.Focus();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is SignInViewModel model)
        {
            model.ClearSecretRequested += () => SecretBox.Clear();
        }
    }

    private void OnSecretChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SignInViewModel model)
        {
            model.Secret = SecretBox.Password;
        }
    }
}
