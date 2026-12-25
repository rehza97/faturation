using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Facturation.App.Views.Replica;

/// <summary>A yes/no question. Closing the window any other way counts as "no".</summary>
public partial class QuestionDialog : UserControl
{
    /// <summary>Creates the question.</summary>
    /// <param name="message">The question to show.</param>
    /// <param name="yesIsDefault">True when Enter means yes, false when Enter means no.</param>
    /// <param name="warning">True for the yellow warning sign instead of the blue question mark.</param>
    public QuestionDialog(string message, bool yesIsDefault, bool warning)
    {
        InitializeComponent();
        Message.Text = message;
        if (warning)
        {
            Disc.Background = Brushes.Gold;
            Mark.Foreground = Brushes.Black;
            Mark.Text = "!";
        }

        var defaultButton = yesIsDefault ? YesButton : NoButton;
        Loaded += (_, _) => defaultButton.Focus();
    }

    /// <summary>True once "Oui" was chosen.</summary>
    public bool Answer { get; private set; }

    private void OnYes(object sender, RoutedEventArgs e)
    {
        Answer = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnNo(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
