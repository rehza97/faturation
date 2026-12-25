using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Facturation.App.Views.Shared;

/// <summary>The Excel, Imprimer and Fermer buttons at the right of every list window.</summary>
public partial class ListTrailing : UserControl
{
    /// <summary>Creates the buttons.</summary>
    public ListTrailing()
    {
        InitializeComponent();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        for (DependencyObject node = this; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ListWindow window)
            {
                window.RequestClose();
                return;
            }
        }
    }
}
