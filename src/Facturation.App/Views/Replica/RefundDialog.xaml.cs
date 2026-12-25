using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Photos;

namespace Facturation.App.Views.Replica;

/// <summary>Settles a customer return: the money goes back in cash, or lowers what the client owes; with or without VAT, with or without a credit note.</summary>
public partial class RefundDialog : UserControl
{
    private readonly TradeDocument _back;

    /// <summary>Creates the window.</summary>
    /// <param name="back">The return, with its lines. Its VAT, remark and way of settling follow what is chosen here.</param>
    /// <param name="source">The note the goods were sold on, or null.</param>
    internal RefundDialog(TradeDocument back, TradeDocument source)
    {
        _back = back;
        Photos = new PhotoBasket(back.Lines.Select(l => l.Article));
        InitializeComponent();
        ClientName.Text = back.Party.Name;
        var isNamed = back.Party != ShopParty.Anonymous;
        LowerCredit.IsEnabled = isNamed;
        LowerCredit.IsChecked = isNamed;

        // What was charged is what goes back: no VAT when the note had none, always VAT when its prices held it.
        WithVat.IsEnabled = source == null || source.Vat > 0;
        WithVat.IsChecked = source?.Vat > 0 || back.IsTaxIncluded;
        WithoutVat.IsEnabled = !back.IsTaxIncluded;
        CreditNote.IsEnabled = source?.InvoiceNumber != null;
        CreditNote.IsChecked = CreditNote.IsEnabled;
        ShowChoices();
        ShowPhotos();
    }

    /// <summary>True once the return was confirmed.</summary>
    public bool Accepted { get; private set; }

    /// <summary>True to make out a credit note.</summary>
    public bool WantsCreditNote => CreditNote.IsChecked == true;

    /// <summary>The photos of the goods that came back.</summary>
    internal PhotoBasket Photos { get; }

    private void ShowPhotos()
    {
        PhotoState.Text = Texts.Format("Photo.Covered", Photos.Covered, Photos.Articles.Count);
        PhotoState.Foreground = Photos.Missing != null ? Brushes.Firebrick : Brushes.DarkGreen;
    }

    private void OnPhotos(object sender, RoutedEventArgs e)
    {
        PhotoDialog.Show(Window.GetWindow(this), Photos);
        ShowPhotos();
    }

    private void ShowChoices()
    {
        // A credit note takes back an invoice, and an invoice always has its VAT.
        if (WantsCreditNote)
        {
            WithVat.IsChecked = true;
        }

        VatChoices.IsEnabled = !WantsCreditNote;
        _back.Refunded = LowerCredit.IsChecked != true;
        _back.Vat = WithVat.IsChecked == true ? ShopTaxes.Vat(_back.TaxedLines, _back.Discount, _back.IsTaxIncluded) : 0m;
        Heading.Text = Texts.Get(_back.Refunded ? "Refund2.Refund" : "Refund2.Credit");
        Amount.Text = ScreenAmounts.Format(-_back.Gross);
    }

    private void OnChoice(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ShowChoices();
        }
    }

    private void OnValidate(object sender, RoutedEventArgs e)
    {
        if (Photos.Missing is { } article)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), Texts.Format("Photo.Needed", article.Name));
            return;
        }

        _back.Remark = Remark.Text.Trim();
        Accepted = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
