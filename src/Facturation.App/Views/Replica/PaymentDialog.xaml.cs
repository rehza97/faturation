using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica;

/// <summary>
/// The payment window opened by "Caisse". A client's positive balance is taken off the total. An unpaid part is refused for the walk-in client;
/// for a named client it must be confirmed as credit and gets a due date. An invoice adds the VAT and, for cash, the stamp duty.
/// </summary>
public partial class PaymentDialog : UserControl
{
    private readonly IReadOnlyList<TaxedAmount> _lines;
    private readonly decimal _discount;
    private readonly decimal _basketTotal;
    private int _mode;
    private string _remark = string.Empty;
    private string _carrier = string.Empty;
    private DateTime? _dueDate;

    /// <summary>Creates the window for a sale.</summary>
    /// <param name="lines">The line totals of the basket, with their VAT rates.</param>
    /// <param name="discount">What is taken off the whole basket.</param>
    /// <param name="client">The client chosen on the sale screen.</param>
    internal PaymentDialog(IReadOnlyList<TaxedAmount> lines, decimal discount, ShopParty client)
    {
        _lines = lines;
        _discount = discount;
        _basketTotal = lines.Sum(l => l.Amount) - discount;
        InitializeComponent();
        KindInvoice.IsEnabled = Access.May(RightsCatalog.MakeInvoice);
        PriceWithVat.IsChecked = ShopSettings.Is("NotePrice", 1);
        PriceTaxIncluded.IsChecked = ShopSettings.Is("NotePrice", 2);
        KeepChange.IsChecked = !ShopSettings.IsOn("GiveChange");
        KindNote.IsChecked = ShopSettings.IsOn("NoteAfterSale");

        // Proposed only when it can go to a printer or the shop wants to see it: otherwise every sale would open a window for nothing.
        KindTicket.IsChecked = ShopSettings.IsOn("PrintTicket") && (ShopSettings.IsOn("TicketPreview") || ShopSettings.Text("TicketPrinter").Length > 0);
        PaidBox.Text = ScreenAmounts.Format(0m);
        MyBank.ItemsSource = ShopBook.Accounts;
        MyAccount.ItemsSource = ShopBook.Accounts;
        MyAccount.SelectedItem = ShopBook.Accounts.FirstOrDefault();
        ClientBox.ItemsSource = ShopParty.Clients;
        ClientBox.SelectedItem = client;
        PreviewKeyDown += OnTicketKey;
        Loaded += (_, _) => PaidBox.Focus();
    }

    /// <summary>True once the sale was confirmed.</summary>
    public bool Accepted { get; private set; }

    /// <summary>
    /// The client, who can be changed here. The walk-in client when nobody is chosen: the list empties when another person signs in,
    /// and a closed window that is still in memory hears it too.
    /// </summary>
    public ShopParty Client => ClientBox.SelectedItem as ShopParty ?? ShopParty.Anonymous;

    /// <summary>True when the delivery note must be shown.</summary>
    internal bool WantsNote => KindNote.IsChecked == true;

    /// <summary>True when the till ticket must be shown.</summary>
    internal bool WantsTicket => KindTicket.IsChecked == true;

    /// <summary>What the client handed over, before the change was given back.</summary>
    internal decimal Received => Paid;

    /// <summary>The credit code typed for this sale, or null. The service checks it.</summary>
    internal string CreditCode { get; private set; }

    /// <summary>The paper chosen under "Format".</summary>
    internal PaperKind Paper { get; private set; } = ShopSettings.Is("PaperSize", 1) ? PaperKind.A5 : PaperKind.A4;

    private bool IsCash => _mode == 0;

    /// <summary>"A terme": nothing is paid now.</summary>
    private bool IsLater => _mode == MoneyLists.Modes.Length - 1;

    /// <summary>True when an invoice must be made out at once.</summary>
    internal bool WantsInvoice => KindInvoice.IsChecked == true;

    private bool IsTaxIncluded => PriceTaxIncluded.IsChecked == true;

    private decimal Vat => IsTaxIncluded || WantsInvoice || PriceWithVat.IsChecked == true ? ShopTaxes.Vat(_lines, _discount, IsTaxIncluded) : 0m;

    private decimal GrossBeforeStamp => _basketTotal + (IsTaxIncluded ? 0m : Vat);

    private decimal Stamp => WantsInvoice && IsCash ? ShopTaxes.Stamp(GrossBeforeStamp) : 0m;

    /// <summary>What is left to pay after the client's own money with the shop was used.</summary>
    private decimal Due => Math.Max(0m, GrossBeforeStamp + Stamp - Math.Max(0m, Client.Balance));

    /// <summary>What stays in the till: the change goes back, unless a named client leaves it on the account.</summary>
    private decimal Kept => KeepChange.IsChecked == true && Client != ShopParty.Anonymous ? Paid : Math.Min(Paid, Due);

    private decimal Paid => ScreenAmounts.Typed(PaidBox.Text, Due);

    /// <summary>Writes what was decided here on the sale.</summary>
    internal void CopyTo(TradeDocument sale)
    {
        sale.Vat = Vat;
        sale.IsTaxIncluded = IsTaxIncluded;
        sale.Stamp = Stamp;
        sale.Paid = Kept;
        sale.Mode = MoneyLists.Modes[_mode];
        if (!IsCash && !IsLater)
        {
            sale.PartyBank = ClientBank.Text.Trim();
            sale.PieceNumber = PieceNumber.Text.Trim();
            sale.Account = MyAccount.SelectedItem as BankAccount;
        }

        sale.DueDate = _dueDate;
        sale.Remark = _remark;
        sale.Carrier = _carrier;
    }

    private void ShowAmounts()
    {
        TotalText.Text = ScreenAmounts.Format(Due);
        VatText.Text = ScreenAmounts.Format(Vat);
        StampText.Text = ScreenAmounts.Format(Stamp);
        GrossText.Text = ScreenAmounts.Format(GrossBeforeStamp + Stamp);
        ChangeText.Text = Paid > Kept ? ScreenAmounts.Format(Paid - Kept) : Texts.Get("Pay2.NoChange");
    }

    private void OnPaidChanged(object sender, TextChangedEventArgs e)
    {
        if (ChangeText != null && ClientBox.SelectedItem != null)
        {
            ShowAmounts();
        }
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && ClientBox.SelectedItem != null)
        {
            ShowAmounts();
        }
    }

    /// <summary>A bank mode shows the bank boxes and proposes the whole amount; "A terme" pays nothing now.</summary>
    private void OnModeChosen(object sender, RoutedEventArgs e)
    {
        _mode = int.Parse((string)((FrameworkElement)sender).Tag, System.Globalization.CultureInfo.InvariantCulture);
        if (!IsInitialized || ClientBox.SelectedItem == null)
        {
            return;
        }

        var usesBank = !IsCash && !IsLater;
        BankFields.Visibility = usesBank ? Visibility.Visible : Visibility.Hidden;
        ChangeArea.Visibility = IsCash ? Visibility.Visible : Visibility.Hidden;
        PaidBox.IsEnabled = !IsLater;
        PaidBox.Text = ScreenAmounts.Format(usesBank ? Due : 0m);
        ShowAmounts();
    }

    private void OnRemark(object sender, RoutedEventArgs e) =>
        _remark = FormDialog.Ask(Window.GetWindow(this), Texts.Get("Label.Observation"), new[] { FormField.Notes("Remark", Texts.Get("Label.Observation"), _remark) }, 1, 460, 260)?.Text("Remark") ?? _remark;

    private void OnPaper(object sender, RoutedEventArgs e) =>
        Paper = (PaperKind)(FormDialog.Ask(Window.GetWindow(this), Texts.Get("Label.Format"), new[] { FormField.Radio("Paper", Texts.Get("Label.Papier"), Texts.Get("Label.A4A5"), (int)Paper) }, 1, 360, 220)?.Option("Paper") ?? (int)Paper);

    private void OnCarrier(object sender, RoutedEventArgs e) =>
        _carrier = FormDialog.Ask(Window.GetWindow(this), Texts.Get("Label.Livraison"), new[] { FormField.Text("Carrier", Texts.Get("Label.Livreur"), _carrier) }, 1, 400, 220)?.Text("Carrier") ?? _carrier;

    private void OnPaidFocused(object sender, KeyboardFocusChangedEventArgs e) => PaidBox.SelectAll();

    /// <summary>Enter in the amount box confirms the amount first; Enter again, on "Valider", ends the sale.</summary>
    private void OnPaidKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ConfirmAmount();
        }
        else if (e.Key == Key.Space && ShopSettings.IsOn("QuickCash"))
        {
            // Space opened this window; Space again takes the exact amount and ends the sale. A key held down must not do it.
            e.Handled = true;
            if (!e.IsRepeat)
            {
                PaidBox.Text = Paid == 0 ? ScreenAmounts.Format(Due) : PaidBox.Text;
                OnValidate(sender, e);
            }
        }
    }

    /// <summary>"T" gives or takes back the ticket, because only some clients want one. In a box for words it stays a letter.</summary>
    private void OnTicketKey(object sender, KeyEventArgs e)
    {
        var isWriting = e.OriginalSource is TextBox box && box != PaidBox;
        if (e.Key == Key.T && !e.IsRepeat && Keyboard.Modifiers == ModifierKeys.None && !isWriting && e.OriginalSource is not ComboBox)
        {
            KindTicket.IsChecked = KindTicket.IsChecked != true;
            e.Handled = true;
        }
    }

    private void OnPaidOk(object sender, RoutedEventArgs e) => ConfirmAmount();

    private void ConfirmAmount()
    {
        ShowAmounts();
        Arrow.Visibility = Visibility.Visible;
        ValidateButton.Focus();
    }

    /// <summary>A named client shows the credit situation; the walk-in client shows nothing.</summary>
    private void OnClientChanged(object sender, SelectionChangedEventArgs e)
    {
        var visibility = Client == ShopParty.Anonymous ? Visibility.Hidden : Visibility.Visible;
        CreditDot.Visibility = visibility;
        CreditText.Visibility = visibility;
        BalanceText.Visibility = Client.Balance > 0 ? Visibility.Visible : Visibility.Hidden;
        BalanceText.Text = Texts.Format("Sale2.PositiveBalance", ScreenAmounts.WithSymbol(Client.Balance));
        ShowAmounts();
    }

    private void OnPickClient(object sender, RoutedEventArgs e)
    {
        var picked = ListTools.Pick<ShopParty>(Window.GetWindow(this), PartyLists.Clients());
        if (picked != null)
        {
            ClientBox.SelectedItem = picked;
        }
    }

    private void OnValidate(object sender, RoutedEventArgs e)
    {
        var window = Window.GetWindow(this);
        var credit = Due - Paid;
        if (WantsInvoice && !Client.HasTaxNumbers)
        {
            ScreenCatalog.Notify(window, Texts.Get("Label.LesCoordonneesFiscalesDuClientSontIncompletesVou"));
            return;
        }

        if (WantsInvoice && IsCash && ShopTaxes.IsTooMuchCash(GrossBeforeStamp + Stamp))
        {
            ScreenCatalog.Notify(window, Texts.Format("Pay2.TooMuchCash", ShopDocuments.Dinars(ShopSettings.Number("CashInvoiceMax"))));
            return;
        }

        if (credit > 0)
        {
            if (Client == ShopParty.Anonymous)
            {
                ScreenCatalog.Notify(window, Texts.Get("Pay2.NoAnonymousCredit"));
                PaidBox.Focus();
                return;
            }

            var debt = credit + Math.Max(0m, -Client.Balance);
            if (!MayGiveCredit(window, debt))
            {
                return;
            }

            if (!ScreenCatalog.Ask(window, Texts.Format("Pay2.AskCredit", ScreenAmounts.WithSymbol(credit), Client.Name)))
            {
                return;
            }

            var due = ScreenCatalog.Show(new DueDateDialog(DateTime.Today), window, 482, 290);
            if (!due.Accepted)
            {
                return;
            }

            _dueDate = due.DueDate;
        }

        Accepted = true;
        window?.Close();
    }

    /// <summary>The credit rules of the settings: never, always, or with the client's code; and a limit that refuses or only warns.</summary>
    private bool MayGiveCredit(Window window, decimal debt)
    {
        if (ShopSettings.Is("Credit", 0))
        {
            ScreenCatalog.Notify(window, Texts.Get("Label.PASDECREDITVoirOutilsParametres"));
            return false;
        }

        if (Client.CreditLimit > 0 && debt > Client.CreditLimit)
        {
            var warning = Texts.Format("Label.PlafondDeCreditDepasseP0DAAuPlus", ScreenAmounts.WithSymbol(Client.CreditLimit));
            if (ShopSettings.IsOn("CreditLimitBlock"))
            {
                ScreenCatalog.Notify(window, warning);
                return false;
            }

            if (!ScreenCatalog.Ask(window, warning + "\n" + Texts.Get("Pay2.ContinueAnyway"), yesIsDefault: false, warning: true))
            {
                return false;
            }
        }

        if (!ShopSettings.Is("Credit", 2))
        {
            return true;
        }

        if (!Client.HasCreditCode)
        {
            ScreenCatalog.Notify(window, Texts.Get("Pay2.NoCreditCode"));
            return false;
        }

        var typed = FormDialog.Ask(window, Texts.Get("Client.CreditCode"), new[] { FormField.Secret("Code", Client.Name) }, 1, 400, 220);
        CreditCode = typed?.Text("Code");
        return !string.IsNullOrEmpty(CreditCode);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
