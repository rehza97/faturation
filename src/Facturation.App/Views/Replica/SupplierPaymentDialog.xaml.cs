using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The window that ends a purchase. The amounts follow what is typed.
/// The stamp duty always shows zero: its rule is still to be confirmed with the accountant.
/// </summary>
public partial class SupplierPaymentDialog : UserControl
{
    private readonly IReadOnlyList<TaxedAmount> _lines;
    private readonly decimal _total;
    private readonly decimal _oldDebt;
    private decimal _final;
    private decimal _discount;
    private decimal _vat;

    /// <summary>Creates the window.</summary>
    /// <param name="supplier">The supplier; the balance is what the shop already owes.</param>
    /// <param name="noteNumber">The receipt number.</param>
    /// <param name="lines">The totals of the purchase lines, with their VAT rates.</param>
    internal SupplierPaymentDialog(ShopParty supplier, string noteNumber, IReadOnlyList<TaxedAmount> lines)
    {
        _lines = lines;
        _total = lines.Sum(l => l.Amount);
        _oldDebt = supplier.Balance;
        InitializeComponent();
        SupplierName.Text = supplier.Name;
        NoteNumber.Text = noteNumber;
        TotalAmount.Text = ScreenAmounts.Format(_total);
        MyBank.ItemsSource = ShopBook.Accounts;
        MyAccount.ItemsSource = ShopBook.Accounts;
        MyAccount.SelectedItem = ShopBook.Accounts.FirstOrDefault();
        ShowAmounts();
        Loaded += (_, _) => PaidBox.Focus();
    }

    /// <summary>True once the purchase was confirmed with OK.</summary>
    public bool Accepted { get; private set; }

    /// <summary>What is left to pay on this purchase, never below zero.</summary>
    public decimal Unpaid => Math.Max(0m, _final - ScreenAmounts.ParseOrZero(PaidBox.Text));

    /// <summary>Writes what was decided here on the purchase. A receipt without invoice is paid in cash.</summary>
    internal void CopyTo(TradeDocument purchase)
    {
        purchase.Discount = _discount;
        purchase.Vat = _vat;
        purchase.Paid = Math.Min(_final, ScreenAmounts.Typed(PaidBox.Text, _final));
        purchase.Remark = Remark.Text.Trim();
        var isCash = IsInvoice.IsChecked != true || ByCash.IsChecked == true;
        purchase.Mode = MoneyLists.Modes[isCash ? 0 : ByTransfer.IsChecked == true ? 3 : ByDeposit.IsChecked == true ? 4 : 2];
        if (!isCash)
        {
            purchase.Account = MyAccount.SelectedItem as BankAccount;
            purchase.PieceNumber = ChequeNo.Text.Trim();
        }
    }

    private static string InDinars(decimal amount) => ScreenAmounts.WithSymbol(amount);

    private void ShowAmounts()
    {
        var isInvoice = IsInvoice.IsChecked == true;
        InvoiceOnly.Visibility = isInvoice ? Visibility.Visible : Visibility.Hidden;
        FinalLabel.Text = Texts.Get(isInvoice ? "SupPay2.FinalTtc" : "SupPay2.FinalHt");

        var discount = Math.Min(100m, ScreenAmounts.ParseOrZero(DiscountBox.Text));
        var net = Math.Round(_total * (1m - discount / 100m), 2, MidpointRounding.AwayFromZero);
        var vat = isInvoice && WithVat.IsChecked == true ? ShopTaxes.Vat(_lines, _total - net) : 0m;
        _final = net + vat;
        _discount = _total - net;
        _vat = vat;
        VatAmount.Text = InDinars(vat);
        FinalAmount.Text = InDinars(_final);
        RestAmount.Text = InDinars(_oldDebt + _final - ScreenAmounts.ParseOrZero(PaidBox.Text));
    }

    private void OnKindChosen(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ShowAmounts();
        }
    }

    private void OnAmountChanged(object sender, RoutedEventArgs e) => ShowAmounts();

    private void OnAmountTyped(object sender, TextChangedEventArgs e)
    {
        if (IsInitialized && RestAmount != null)
        {
            ShowAmounts();
        }
    }

    private void OnPaidFocused(object sender, KeyboardFocusChangedEventArgs e) => PaidBox.SelectAll();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Accepted = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
