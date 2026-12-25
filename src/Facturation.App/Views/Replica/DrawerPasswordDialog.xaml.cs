using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Replica;

/// <summary>The small "Ouvrir caisse" strip. Layout only: the password is not checked and no drawer is opened.</summary>
public partial class DrawerPasswordDialog : UserControl
{
    /// <summary>Creates the strip.</summary>
    public DrawerPasswordDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => Secret.Focus();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
