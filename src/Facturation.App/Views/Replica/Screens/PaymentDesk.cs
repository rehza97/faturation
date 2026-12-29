using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>Takes, corrects and removes the later payments of clients and to suppliers.</summary>
internal static class PaymentDesk
{
    /// <summary>What is still to pay: the client's debt, or the shop's debt to a supplier.</summary>
    internal static decimal Owed(ShopParty party, bool isClient) => Math.Max(0m, isClient ? -party.Balance : party.Balance);

    /// <summary>Asks for a payment, or corrects one, and saves it.</summary>
    internal static async void Pay(Window owner, ShopParty party, bool isClient, MoneyEntry corrected = null)
    {
        var asked = ScreenCatalog.Show(new LaterPaymentDialog(party, isClient, corrected), owner, 800, 620);
        if (asked.Payment != null)
        {
            await RecordAsync(owner, asked.Payment, asked.Account, asked.Shares);
        }
    }

    /// <summary>Pays all that is owed in cash. An account in credit is left alone: there is nothing to pay.</summary>
    internal static async void Settle(Window owner, ShopParty party, bool isClient)
    {
        var owed = Owed(party, isClient);
        if (owed == 0)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.IlNeResteRienAPayer"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.EnregistrerUnVersementDeP0PourSolderCeCompte", ShopDocuments.Dinars(owed))))
        {
            await RecordAsync(owner, new MoneyEntry { Party = party, Amount = owed, Mode = MoneyLists.Modes[0], Remark = Texts.Get("Label.CompteSolde") });
        }
    }

    /// <summary>Corrects the payment behind a line of an account.</summary>
    internal static void Correct(Window owner, AccountLine line)
    {
        if (line.Source is MoneyEntry payment)
        {
            Pay(owner, payment.Party, payment.Kind == MoneyKind.ClientPayment, payment);
        }
        else
        {
            ScreenCatalog.Notify(owner, Texts.Get("Debt2.OnlyPayments"));
        }
    }

    /// <summary>Removes the payment behind a line of an account.</summary>
    internal static async void Remove(Window owner, AccountLine line)
    {
        if (line.Source is not MoneyEntry payment)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.SeulUnVersementPeutEtreSupprimeIciUneVenteOuUnAc"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLeVersementP0", payment.Number), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelPaymentAsync(payment));
        }
    }

    /// <summary>Shows the document or the voucher behind a line of an account.</summary>
    internal static void ShowSource(Window owner, AccountLine line)
    {
        if (line.Source is TradeDocument document)
        {
            DocumentPreview.Show(owner, ShopDocuments.For(document));
        }
        else if (line.Source is MoneyEntry payment)
        {
            DocumentPreview.Show(owner, ShopDocuments.Voucher(payment));
        }
    }

    private static async Task RecordAsync(Window owner, MoneyEntry payment, BankAccount account = null, IReadOnlyDictionary<TradeDocument, decimal> notes = null)
    {
        var replaced = ShopBook.MoneyWith(payment.Id);
        if (ShopParty.Suppliers.Contains(payment.Party) && !MoneyLists.MayTakeCash(owner, payment.Amount, payment.Mode, replaced?.Mode == MoneyLists.Modes[0] ? -replaced.Amount : 0m))
        {
            return;
        }

        var saved = await ShopDesk.RunAsync(owner, () => ShopDesk.PayAsync(payment, account, notes));
        if (saved != null && ScreenCatalog.Ask(owner, Texts.Get("Label.ImprimerLeBonDeVersement")))
        {
            DocumentPreview.Show(owner, ShopDocuments.Voucher(ShopBook.MoneyWith(saved)));
        }
    }
}
