using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Replica;

/// <summary>A small notice window with one line of text and an OK button.</summary>
public partial class NoticeDialog : UserControl
{
    /// <summary>Creates the notice.</summary>
    /// <param name="message">The line to show.</param>
    public NoticeDialog(string message)
    {
        InitializeComponent();
        Message.Text = message;
    }

    private void OnOk(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
