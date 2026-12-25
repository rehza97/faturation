using System.Windows;
using System.Windows.Controls;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica;

/// <summary>Settles a customer return: the money goes back in cash, or lowers what the client owes.</summary>
public partial class RefundDialog : UserControl
{
    /// <summary>Creates the window.</summary>
    /// <param name="total">The value of the goods brought back, below zero.</param>
    /// <param name="client">The client who brings them back.</param>
    public RefundDialog(decimal total, ShopParty client)
    {
        InitializeComponent();
        ClientName.Text = client.Name;
        Amount.Text = ScreenAmounts.Format(total);
        LowerCredit.IsEnabled = client != ShopParty.Anonymous;
        ShowHeading();
    }

    /// <summary>True once the return was confirmed.</summary>
    public bool Accepted { get; private set; }

    /// <summary>True when the client gets cash back, false when it goes on the account.</summary>
    public bool IsRefunded => LowerCredit.IsChecked != true;

    /// <summary>The free remark.</summary>
    public string RemarkText => Remark.Text.Trim();

    private void ShowHeading() => Heading.Text = Texts.Get(LowerCredit.IsChecked == true ? "Refund2.Credit" : "Refund2.Refund");

    private void OnKindChosen(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ShowHeading();
        }
    }

    private void OnValidate(object sender, RoutedEventArgs e)
    {
        Accepted = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
