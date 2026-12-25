using System;
using System.Windows;
using System.Windows.Controls;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The first step of a new purchase. "Suivant" needs a supplier, then closes this window and opens the purchase screen over the window behind it.
/// </summary>
public partial class NewPurchaseDialog : UserControl
{
    /// <summary>Creates the dialog with today's date and the supplier list open, as in the reference.</summary>
    public NewPurchaseDialog()
    {
        InitializeComponent();
        PurchaseDate.SelectedDate = DateTime.Today;
        Supplier.ItemsSource = ShopParty.Suppliers;
        ReceiptNo.Text = ShopBook.NextNumber(TradeKind.Purchase);
        Loaded += (_, _) => OpenSupplierList();
    }

    private void OpenSupplierList()
    {
        Supplier.Focus();
        Supplier.IsDropDownOpen = true;
    }

    private void OnSupplierChanged(object sender, SelectionChangedEventArgs e)
    {
        var debt = (Supplier.SelectedItem as ShopParty)?.Balance ?? 0m;
        Debt.Text = debt > 0 ? Texts.Format("Purchase2.Debt", ScreenAmounts.WithSymbol(debt)) : string.Empty;
    }

    private void OnPickSupplier(object sender, RoutedEventArgs e)
    {
        Supplier.IsDropDownOpen = false;
        Supplier.SelectedItem = ListTools.Pick<ShopParty>(Window.GetWindow(this), PartyLists.Suppliers()) ?? Supplier.SelectedItem;
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        var window = Window.GetWindow(this);
        if (Supplier.SelectedItem is not ShopParty supplier)
        {
            ScreenCatalog.Notify(window, Texts.Get("Purchase2.NoSupplier"));
            OpenSupplierList();
            return;
        }

        if (!PurchaseScreen.IsFreeNumber(ReceiptNo.Text))
        {
            ScreenCatalog.Notify(window, Texts.Get("Label.CeNumeroDeBonEstVideOuDejaUtilise"));
            ReceiptNo.Focus();
            return;
        }

        var owner = window?.Owner;
        var screen = new PurchaseScreen(supplier, PurchaseDate.SelectedDate ?? DateTime.Today, ReceiptNo.Text, InvoiceNo.Text);
        window?.Close();
        ScreenCatalog.Show(screen, owner, 1280, 800, maximized: true);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
