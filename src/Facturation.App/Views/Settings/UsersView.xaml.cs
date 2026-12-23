using System.Windows;
using System.Windows.Controls;
using Facturation.App.ViewModels;

namespace Facturation.App.Views.Settings;

/// <summary>The users screen. The code-behind only connects the password box.</summary>
public partial class UsersView : UserControl
{
    /// <summary>Creates the view.</summary>
    public UsersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is UsersViewModel model)
        {
            model.ClearSecretRequested += () => NewSecretBox.Clear();
        }
    }

    private void OnSecretChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersViewModel model)
        {
            model.NewSecret = NewSecretBox.Password;
        }
    }
}
