using System;
using System.Windows;
using System.Windows.Controls;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The "Retour ?" question that opens a customer return. As in the reference: choosing "Libre" opens the return screen at once;
/// "Ancien bon de livraison" waits for a number and OK; an empty number does nothing; a number that is not found, or cancelled, shows a notice.
/// </summary>
public partial class ReturnChoiceDialog : UserControl
{
    /// <summary>Creates the dialog.</summary>
    public ReturnChoiceDialog() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e) => NoteNumber.Focus();

    private void OnFreeChosen(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            OpenReturnScreen();
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (FreeReturn.IsChecked == true)
        {
            OpenReturnScreen();
            return;
        }

        if (string.IsNullOrWhiteSpace(NoteNumber.Text))
        {
            return;
        }

        if (ShopBook.Find(TradeKind.Sale, NoteNumber.Text) is { Cancelled: false } note)
        {
            OpenReturnScreen(note.Number);
            return;
        }

        ScreenCatalog.Notify(Window.GetWindow(this), Texts.Get("Return2.NoteMissing"));
        NoteNumber.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();

    /// <summary>Closes this question and opens the return screen over the window that was behind it, once the click that asked for it is finished.</summary>
    private void OpenReturnScreen(string noteNumber = null)
    {
        var window = Window.GetWindow(this);
        var owner = window?.Owner;
        window?.Close();
        Dispatcher.BeginInvoke(new Action(() => ScreenCatalog.Show(new NewSaleScreen(true, noteNumber), owner, 1280, 800, maximized: true)));
    }
}
