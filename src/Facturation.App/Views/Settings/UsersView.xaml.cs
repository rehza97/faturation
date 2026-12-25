using System.Windows;
using System.Windows.Controls;
using Facturation.App.Resources;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Settings;

/// <summary>The users screen. The code-behind connects the password box and opens the windows over the screen.</summary>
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

    /// <summary>Opens the rights of the person on this line.</summary>
    private void OnRights(object sender, RoutedEventArgs e) =>
        ScreenCatalog.Show(new RightsScreen(((UserRow)((FrameworkElement)sender).DataContext).Id), Window.GetWindow(this), 620, 720);

    /// <summary>Asks for the owner's own password, then makes a new recovery code.</summary>
    private async void OnNewRecovery(object sender, RoutedEventArgs e)
    {
        var fields = new[] { FormField.Info("Why", string.Empty, Texts.Get("Users.RecoveryWhy")).Wide(), FormField.Secret("Secret", Texts.Get("Secret.Current")).Required() };
        if (FormDialog.Ask(Window.GetWindow(this), Texts.Get("Users.NewRecovery"), fields, 1, 520, 340) is { } typed && DataContext is UsersViewModel model)
        {
            await model.RenewRecoveryAsync(typed.Text("Secret"));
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
