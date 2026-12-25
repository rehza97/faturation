using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Replica;

/// <summary>The twin-articles dialog of a sale line, layout only.</summary>
public partial class TwinsDialog : UserControl
{
    /// <summary>Creates the dialog.</summary>
    public TwinsDialog() => InitializeComponent();

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
