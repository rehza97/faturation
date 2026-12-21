using System.Windows;

namespace Facturation.App;

/// <summary>The main window. Only shows things; it contains no business logic.</summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window and loads its layout from MainWindow.xaml.</summary>
    public MainWindow()
    {
        InitializeComponent();
    }
}
