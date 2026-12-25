using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>Asks for a payment on the account of a client or a supplier, as a whole or for chosen notes, or corrects one.</summary>
public partial class LaterPaymentDialog : UserControl
{
    /// <summary>The way of paying used last, offered again the next time.</summary>
    private static string _lastMode;
    private readonly bool _isClient;
    private readonly MoneyEntry _corrected;
    private FormPanel _form;
    private ShopParty _party;
    private List<PayableNote> _notes;

    /// <summary>Creates the window.</summary>
    /// <param name="party">The client or supplier.</param>
    /// <param name="isClient">True for a client.</param>
    /// <param name="corrected">The payment to correct, or null for a new one.</param>
    internal LaterPaymentDialog(ShopParty party, bool isClient, MoneyEntry corrected = null)
    {
        _isClient = isClient;
        _corrected = corrected;
        InitializeComponent();
        Band.Background = (Brush)new BrushConverter().ConvertFromString(isClient ? "#0E8A3A" : "#C0392B");
        Heading.Text = corrected != null ? Texts.Format("Debt2.Correct", corrected.Number) : Texts.Get(isClient ? "Label.VersementDUnClient" : "Label.VersementAUnFournisseur");
        PartyCaption.Text = Texts.Get(isClient ? "Label.Client" : "Label.Fournisseur");
        PartyPick.IsEnabled = corrected == null;
        BuildForm();
        ShowParty(party);
        OnNotes.IsChecked = _notes.Any(n => n.IsChosen);
        Loaded += (_, _) => _form.FocusFirst();
    }

    /// <summary>The payment typed, or null when the window was closed without OK.</summary>
    internal MoneyEntry Payment { get; private set; }

    /// <summary>The shop's bank account chosen, or null for cash.</summary>
    internal BankAccount Account { get; private set; }

    /// <summary>The notes it pays with the part of each; empty for the account as a whole.</summary>
    internal IReadOnlyDictionary<TradeDocument, decimal> Shares { get; private set; } = new Dictionary<TradeDocument, decimal>();

    private Window Host => Window.GetWindow(this);

    /// <summary>The balance as if the corrected payment had not been made.</summary>
    private decimal BalanceBefore => _party.Balance - (_corrected?.Amount ?? 0m);

    private decimal Chosen => _notes.Where(n => n.IsChosen).Sum(n => n.Left);

    private void BuildForm()
    {
        var accounts = ShopBook.Accounts.Select(a => a.ToString()).ToList();
        var account = ShopBook.Bank.FirstOrDefault(b => _corrected != null && b.Source == _corrected)?.Account.ToString() ?? accounts.FirstOrDefault() ?? string.Empty;
        _form = new FormPanel(
            new[]
            {
                FormField.Number("Amount", Texts.Get("Label.MontantVerse"), Math.Abs(_corrected?.Amount ?? 0m)).Required(),
                FormField.Date("Date", Texts.Get("Label.Date"), _corrected?.Date ?? DateTime.Today),
                FormField.Choice("Mode", Texts.Get("Label.Reglement"), MoneyLists.PaidModes, _corrected?.Mode ?? _lastMode ?? MoneyLists.Modes[0]),
                FormField.Choice("Account", Texts.Get("Pay2.MyAccount"), accounts, account),
                FormField.Text("Bank", Texts.Get(_isClient ? "Debt2.ClientBank" : "Debt2.SupplierBank"), _corrected?.PartyBank ?? string.Empty),
                FormField.Text("Piece", Texts.Get("Pay2.Piece"), _corrected?.PieceNumber ?? string.Empty),
                FormField.Info("AccountBalance", Texts.Get("Label.SoldeDuCompte"), string.Empty),
                FormField.Text("Remark", Texts.Get("Label.Observation"), _corrected?.Remark ?? string.Empty),
            },
            4);
        _form.ValueChanged += ShowFigures;
        FormHost.Content = _form;
    }

    private void ShowParty(ShopParty party)
    {
        _party = party;
        _notes = PaymentPlan.NotesOf(party, _isClient, _corrected);
        PartyName.Text = party.Name;
        Notes.ItemsSource = _notes;
        AllNotes.IsChecked = false;
        OnNotes.IsEnabled = _notes.Count > 0;
        if (_notes.Count == 0)
        {
            OnAccount.IsChecked = true;
        }

        if (_corrected == null)
        {
            _form.SetText("Amount", ScreenAmounts.Plain(PaymentDesk.Owed(party, _isClient)));
        }

        ShowTarget();
    }

    private void ShowTarget()
    {
        Notes.IsEnabled = AllNotes.IsEnabled = OnNotes.IsChecked == true;
        Notes.Opacity = Notes.IsEnabled ? 1 : 0.4;
        ShowFigures();
    }

    private void ShowFigures()
    {
        var values = _form.Values;
        ShowBalance(BalanceNow, _party.Balance);
        ShowBalance(BalanceAfter, BalanceBefore + ((_isClient ? 1 : -1) * values.Number("Amount")));
        ChosenTotal.Text = OnNotes.IsChecked == true ? Texts.Format("Debt2.Chosen", ShopDocuments.Dinars(Chosen)) : string.Empty;
        var isCash = values.Text("Mode") == MoneyLists.Modes[0];
        _form.SetInfo("AccountBalance", isCash || values.Text("Account").Length == 0 ? "-" : ShopDocuments.Dinars(MoneyLists.BalanceNow(values.Text("Account"))));
    }

    private void ShowBalance(TextBlock text, decimal balance)
    {
        text.Text = ShopDocuments.Dinars(balance);
        text.Foreground = balance == 0 ? Brushes.Black : balance > 0 == _isClient ? Brushes.Green : Brushes.Firebrick;
    }

    private void OnTargetChosen(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && _notes != null)
        {
            ShowTarget();
        }
    }

    private void OnPickParty(object sender, RoutedEventArgs e)
    {
        var picked = ListTools.Pick<ShopParty>(Host, _isClient ? PartyLists.Clients() : PartyLists.Suppliers());
        if (picked != null)
        {
            ShowParty(picked);
        }
    }

    private void OnAllNotes(object sender, RoutedEventArgs e)
    {
        _notes.ForEach(n => n.IsChosen = AllNotes.IsChecked == true);
        Notes.Items.Refresh();
        FollowNotes();
    }

    private void OnNoteTicked(object sender, RoutedEventArgs e) => FollowNotes();

    /// <summary>Puts what is left on the ticked notes in the amount; a smaller amount can still be typed.</summary>
    private void FollowNotes()
    {
        _form.SetText("Amount", ScreenAmounts.Plain(Chosen));
        ShowFigures();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var values = _form.Values;
        var isForNotes = OnNotes.IsChecked == true;
        var amount = values.Number("Amount");
        var problem = _form.FindProblem()
            ?? (amount <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero")
                : isForNotes && Chosen == 0 ? Texts.Get("Debt2.TickOne")
                : isForNotes && amount > Chosen ? Texts.Format("Debt2.TooMuch", ShopDocuments.Dinars(Chosen))
                : null);
        if (problem != null)
        {
            ScreenCatalog.Notify(Host, problem);
            return;
        }

        var mode = values.Text("Mode");
        var isCash = mode == MoneyLists.Modes[0];
        var day = values.Date("Date").Date;
        _lastMode = mode;
        Shares = isForNotes ? PaymentPlan.Share(_notes.Where(n => n.IsChosen), amount) : Shares;
        Account = isCash ? null : ShopBook.Accounts.FirstOrDefault(a => a.ToString() == values.Text("Account"));
        Payment = new MoneyEntry
        {
            Id = _corrected?.Id,
            Party = _party,
            Amount = amount,
            Mode = mode,
            Date = _corrected?.Date.Date == day ? _corrected.Date : day.Add(DateTime.Now.TimeOfDay),
            Remark = values.Text("Remark"),
            PartyBank = isCash ? string.Empty : values.Text("Bank"),
            PieceNumber = isCash ? string.Empty : values.Text("Piece"),
        };
        Host?.Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Host?.Close();
}
