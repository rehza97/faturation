using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The window that ends a purchase. The amounts follow what is typed. The VAT and the stamp duty are ticked by the person, because the supplier's
/// invoice says whether they are counted; the stamp duty only exists on an invoice paid in cash.
/// </summary>
public partial class SupplierPaymentDialog : UserControl
{
    private readonly IReadOnlyList<TaxedAmount> _lines;
    private readonly decimal _oldDebt;
    private PurchaseSettlement _amounts;
    private bool _isPercent = true;

    /// <summary>Creates the window.</summary>
    /// <param name="supplier">The supplier; the balance is what the shop already owes.</param>
    /// <param name="noteNumber">The receipt number.</param>
    /// <param name="invoiceNumber">The supplier's invoice number, possibly empty.</param>
    /// <param name="lines">The totals of the purchase lines, with their VAT rates.</param>
    /// <param name="old">The purchase being changed, or null for a new one.</param>
    internal SupplierPaymentDialog(ShopParty supplier, string noteNumber, string invoiceNumber, IReadOnlyList<TaxedAmount> lines, TradeDocument old)
    {
        _lines = lines;
        _oldDebt = supplier.Balance - (old?.Party == supplier ? old.Gross - old.Paid : 0m);
        InitializeComponent();
        SupplierName.Text = supplier.Name;
        NoteNumber.Text = noteNumber;
        InvoiceNo.Text = invoiceNumber;
        MyBank.ItemsSource = ShopBook.Accounts;
        MyAccount.ItemsSource = ShopBook.Accounts;
        MyAccount.SelectedItem = old?.Account ?? ShopBook.Accounts.FirstOrDefault();
        IsInvoice.IsChecked = invoiceNumber.Length > 0;
        if (old != null)
        {
            ShowOld(old);
        }

        ShowAmounts();
        Loaded += (_, _) => PaidBox.Focus();
    }

    /// <summary>True once the purchase was confirmed with OK.</summary>
    public bool Accepted { get; private set; }

    /// <summary>What is left to pay on this purchase, never below zero.</summary>
    public decimal Unpaid => Math.Max(0m, _amounts.Final - ScreenAmounts.Typed(PaidBox.Text, _amounts.Final));

    private bool IsCash => IsInvoice.IsChecked != true || ByCash.IsChecked == true;

    /// <summary>Writes what was decided here on the purchase. A receipt without invoice is paid in cash.</summary>
    internal void CopyTo(TradeDocument purchase)
    {
        purchase.InvoiceNumber = IsInvoice.IsChecked == true ? InvoiceNo.Text.Trim() : null;
        purchase.Discount = _amounts.Discount;
        purchase.Vat = _amounts.Vat;
        purchase.Stamp = _amounts.Stamp;
        purchase.Paid = Math.Min(_amounts.Final, ScreenAmounts.Typed(PaidBox.Text, _amounts.Final));
        purchase.Remark = Remark.Text.Trim();
        purchase.Mode = MoneyLists.Modes[IsCash ? 0 : ByTransfer.IsChecked == true ? 3 : ByDeposit.IsChecked == true ? 4 : 2];
        if (!IsCash)
        {
            purchase.Account = MyAccount.SelectedItem as BankAccount;
            purchase.PieceNumber = ChequeNo.Text.Trim();
        }
    }

    /// <summary>Fills the window with what was decided the first time.</summary>
    private void ShowOld(TradeDocument old)
    {
        var mode = Array.IndexOf(MoneyLists.Modes, old.Mode);
        (mode switch { 0 => ByCash, 3 => ByTransfer, 4 => ByDeposit, _ => ByCheque }).IsChecked = true;
        ChequeNo.Text = old.PieceNumber;
        WithVat.IsChecked = old.Vat > 0;
        WithStamp.IsChecked = old.Stamp > 0 || mode != 0;
        if (old.Discount > 0)
        {
            _isPercent = false;
            DiscountIsPercent.IsChecked = false;
            DiscountBox.Text = Plain(old.Discount);
        }

        PaidBox.Text = Plain(old.Paid);
        Remark.Text = old.Remark;
    }

    private static string Plain(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private void ShowAmounts()
    {
        var isInvoice = IsInvoice.IsChecked == true;
        InvoiceOnly.Visibility = isInvoice ? Visibility.Visible : Visibility.Hidden;
        FinalLabel.Text = Texts.Get(isInvoice ? "SupPay2.FinalTtc" : "SupPay2.FinalHt");
        WithStamp.IsEnabled = IsCash;
        _amounts = new PurchaseSettlement(
            _lines, ScreenAmounts.ParseOrZero(DiscountBox.Text), _isPercent, isInvoice && WithVat.IsChecked == true, isInvoice && IsCash && WithStamp.IsChecked == true);
        TotalAmount.Text = ScreenAmounts.Format(_amounts.Total);
        VatAmount.Text = ScreenAmounts.WithSymbol(_amounts.Vat);
        StampAmount.Text = ScreenAmounts.WithSymbol(_amounts.Stamp);
        FinalAmount.Text = ScreenAmounts.WithSymbol(_amounts.Final);
        RestAmount.Text = ScreenAmounts.WithSymbol(_oldDebt + _amounts.Final - ScreenAmounts.Typed(PaidBox.Text, _amounts.Final));
    }

    /// <summary>Writes the same discount the other way: the amount as a percentage, or the percentage as an amount.</summary>
    private void OnDiscountKind(object sender, RoutedEventArgs e)
    {
        var amount = _amounts.Discount;
        _isPercent = DiscountIsPercent.IsChecked == true;
        DiscountBox.Text = Plain(!_isPercent ? amount : _amounts.Total == 0 ? 0m : amount * 100m / _amounts.Total);
        ShowAmounts();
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
        if (IsInitialized)
        {
            ShowAmounts();
        }
    }

    private void OnPaidFocused(object sender, KeyboardFocusChangedEventArgs e) => PaidBox.SelectAll();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (IsInvoice.IsChecked == true && InvoiceNo.Text.Trim().Length == 0)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), Texts.Get("SupPay2.NoInvoiceNo"));
            InvoiceNo.Focus();
            return;
        }

        Accepted = true;
        Window.GetWindow(this)?.Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
