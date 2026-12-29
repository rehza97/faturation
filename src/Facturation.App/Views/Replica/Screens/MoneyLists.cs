using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The general expenses and the bank, and the words for money.</summary>
internal static class MoneyLists
{
    /// <summary>The ways to pay.</summary>
    internal static string[] Modes => Texts.Get("Label.EspeceCIBChequeVirementVersement").Split('|');

    /// <summary>The ways to pay now: everything but the last one, "À terme".</summary>
    internal static string[] PaidModes => Modes.Take(Modes.Length - 1).ToArray();

    /// <summary>All the cash of the shop, in the drawers and in the safe.</summary>
    internal static decimal CashNow() => ShopBook.Money.Where(m => m.Mode == Modes[0]).Sum(m => m.Amount);

    /// <summary>
    /// Warns when more cash would go out than the till holds. The person decides: the money may come from a pocket, or a sale may not be typed yet.
    /// Somebody who may not see the till is not asked, because the amounts are not known on this screen.
    /// </summary>
    /// <param name="owner">The window to ask over.</param>
    /// <param name="amount">What would go out.</param>
    /// <param name="mode">How it is paid; only cash comes from the till.</param>
    /// <param name="comesBack">What an earlier version of the same payment took, which goes back in first.</param>
    /// <returns>True to go on.</returns>
    internal static bool MayTakeCash(Window owner, decimal amount, string mode, decimal comesBack = 0m)
    {
        var left = CashNow() + comesBack;
        return mode != Modes[0] || amount <= left || !Access.May(RightsCatalog.Till)
            || ScreenCatalog.Ask(owner, Texts.Format("Till2.NotEnough", ShopDocuments.Dinars(left), ShopDocuments.Dinars(amount)), yesIsDefault: false, warning: true);
    }

    /// <summary>The general expenses.</summary>
    internal static RecordListDefinition Expenses() => new RecordListDefinition<ExpenseRecord>("Expenses", Texts.Get("Label.FraisGeneraux"), () => ShopBook.Expenses)
        .Dated(e => e.Date, PeriodKind.Month)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditExpense(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveExpense)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditExpense, true)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", (w, e) => DocumentPreview.Show(w, ShopDocuments.Expense(e))).ForReading()
        .PrintsLine((w, e) => DocumentPreview.Show(w, ShopDocuments.Expense(e)))
        .Column(Texts.Get("Label.N"), 50, e => e.Number.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center)
        .When(e => e.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Type"), 140, e => e.Type)
        .Column(Texts.Get("Label.Destinataire"), 200, e => e.Recipient)
        .Column(Texts.Get("Label.Mode"), 90, e => e.Mode)
        .Column(Texts.Get("Label.Observation"), 180, e => e.Remark)
        .Amount(Texts.Get("Label.Montant"), 120, e => e.Amount)
        .Sum(Texts.Get("Label.Total"), e => e.Amount, ListTools.Navy, true);

    /// <summary>The bank book.</summary>
    internal static RecordListDefinition Bank() => new RecordListDefinition<BankRecord>("Bank", Texts.Get("Label.Banque"), () => ShopBook.Bank)
        .Dated(b => b.Date, PeriodKind.Month)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", AddOperation)
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveOperation)
        .Button("Accounts", Texts.Get("Label.Comptes"), "\uE825", "#C000B0", w => ListTools.Open(w, Accounts())).ForReading()
        .Filter(Texts.Get("Label.Operations"), Texts.Get("Label.TousVersementsRetraits"), 0, (o, b) => o == 0 || b.Amount > 0 == (o == 1))
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.NDateClient"), 0, (o, all) => o == 0 ? all.OrderBy(b => b.Number) : o == 1 ? all.OrderBy(b => b.Date) : all.OrderBy(b => b.Name))
        .Column(Texts.Get("Label.N"), 50, b => b.Number.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center)
        .When(b => b.Date)
        .Column(Texts.Get("Label.Banques"), 130, b => b.Account.Bank)
        .Column(Texts.Get("Label.Comptes"), 130, b => b.Account.Number)
        .Column(Texts.Get("Label.Mode"), 90, b => b.Mode)
        .Column(Texts.Get("Pay2.Piece"), 100, b => b.PieceNumber)
        .Column(Texts.Get("Label.ClientFournisseur"), 180, b => b.Name)
        .Column(Texts.Get("Label.Versement"), 110, b => b.Amount > 0 ? ScreenAmounts.Format(b.Amount) : string.Empty, HorizontalAlignment.Right, _ => ListTools.Green)
        .Column(Texts.Get("Label.Retrait"), 110, b => b.Amount < 0 ? ScreenAmounts.Format(-b.Amount) : string.Empty, HorizontalAlignment.Right, _ => ListTools.Red)
        .Amount(Texts.Get("Label.SoldeDuCompte"), 120, b => BalanceUpTo(b.Account, b.Number), b => ListTools.SignInk(BalanceUpTo(b.Account, b.Number)))
        .Sum(Texts.Get("Label.Versements"), b => Math.Max(0m, b.Amount), ListTools.Green)
        .Sum(Texts.Get("Label.Retraits"), b => Math.Max(0m, -b.Amount), ListTools.Red)
        .Sum(Texts.Get("Label.Difference"), b => b.Amount, ListTools.Navy, true);

    /// <summary>The words for a kind of money movement.</summary>
    internal static string NameOf(MoneyKind kind) => kind switch
    {
        MoneyKind.Sale => Texts.Get("Label.Vente"),
        MoneyKind.ClientPayment => Texts.Get("Label.VersementClient"),
        MoneyKind.SupplierRefund => Texts.Get("Label.RemboursementFournisseur"),
        MoneyKind.SupplierPayment => Texts.Get("Label.DepenseFournisseur"),
        MoneyKind.Expense => Texts.Get("Label.Frais"),
        MoneyKind.ClientRefund => Texts.Get("Label.RemboursementClient"),
        MoneyKind.SafeIn => Texts.Get("Label.EntreeAuCoffre"),
        MoneyKind.TillGap => Texts.Get("Till2.GapName"),
        _ => Texts.Get("Label.SortieDuCoffre"),
    };

    private static async void EditExpense(Window owner, ExpenseRecord expense)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.FraisGeneraux"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), expense?.Date ?? DateTime.Today),
                FormField.OpenChoice("Type", Texts.Get("Label.Type"), ShopBook.ExpenseTypes, expense?.Type ?? ShopBook.ExpenseTypes[0]).Required(),
                FormField.Text("Recipient", Texts.Get("Label.Destinataire"), expense?.Recipient),
                FormField.Number("Amount", Texts.Get("Label.Montant"), expense?.Amount ?? 0m).Required(),
                FormField.Choice("Mode", Texts.Get("Label.Mode"), PaidModes, expense?.Mode ?? Modes[0]),
                FormField.Text("Remark", Texts.Get("Label.Observation"), expense?.Remark),
            },
            2,
            580,
            360,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero") : null);
        if (values == null || !MayTakeCash(owner, values.Number("Amount"), values.Text("Mode"), expense?.Mode == Modes[0] ? expense.Amount : 0m))
        {
            return;
        }

        var changed = new ExpenseRecord
        {
            Id = expense?.Id,
            Date = values.Date("Date"),
            Type = values.Text("Type"),
            Recipient = values.Text("Recipient"),
            Amount = values.Number("Amount"),
            Mode = values.Text("Mode"),
            Remark = values.Text("Remark"),
        };
        await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(changed));
    }

    private static async void RemoveExpense(Window owner, ExpenseRecord expense)
    {
        if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLesFraisNP0P1", expense.Number, expense.Type), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(expense));
        }
    }

    private static decimal BalanceUpTo(BankAccount account, long number) => ShopBook.Bank.Where(b => b.Account == account && b.Number <= number).Sum(b => b.Amount);

    /// <summary>What is on a bank account now, by the text that names it.</summary>
    internal static decimal BalanceNow(string account) => ShopBook.Bank.Where(b => b.Account.ToString() == account).Sum(b => b.Amount);

    private static async void AddOperation(Window owner)
    {
        if (ShopBook.Accounts.Count == 0)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.AjoutezDAbordUnCompteBancaire"));
            return;
        }

        var accounts = ShopBook.Accounts.Select(a => a.ToString()).ToList();
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.OperationBancaire"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), DateTime.Today),
                FormField.Choice("Account", Texts.Get("Label.Compte"), accounts, accounts[0]).Required(),
                FormField.Radio("Type", Texts.Get("Label.Type"), Texts.Get("Label.VersementRetraitCompteACompte")).Wide(),
                FormField.Choice("Target", Texts.Get("Label.VersLeCompteCompteACompte"), accounts),
                FormField.Choice("Mode", Texts.Get("Label.Mode"), PaidModes, Modes[0]),
                FormField.Number("Amount", Texts.Get("Label.Montant")).Required(),
                FormField.Text("Name", Texts.Get("Label.ClientFournisseur")),
            },
            2,
            600,
            400,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero")
                : v.Option("Type") == 2 && (v.Text("Target").Length == 0 || v.Text("Target") == v.Text("Account")) ? Texts.Get("Label.ChoisissezUnAutreCompteDArrivee")
                : v.Option("Type") != 0 && ShopSettings.IsOn("BankBlock") && v.Number("Amount") > BalanceNow(v.Text("Account")) ? Texts.Get("Bank.NotEnough")
                : null);
        if (values == null)
        {
            return;
        }

        var from = ShopBook.Accounts[accounts.IndexOf(values.Text("Account"))];
        var target = values.Option("Type") == 2 ? ShopBook.Accounts[accounts.IndexOf(values.Text("Target"))] : null;
        var amount = (values.Option("Type") == 0 ? 1 : -1) * values.Number("Amount");
        await ShopDesk.RunAsync(owner, () => ShopDesk.MoveBankAsync(from, target, amount, values.Text("Mode"), values.Date("Date"), values.Text("Name")));
    }

    private static async void RemoveOperation(Window owner, BankRecord record)
    {
        if (record.Source != null)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Bank.FromDocument"));
            return;
        }

        if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLOperationNP0", record.Number), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(record));
        }
    }

    private static RecordListDefinition Accounts() => new RecordListDefinition<BankAccount>("Accounts", Texts.Get("Label.ComptesBancaires"), () => ShopBook.Accounts)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditAccount(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveAccount)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditAccount, true)
        .Column(Texts.Get("Label.Banque"), 200, a => a.Bank)
        .Column(Texts.Get("Label.NCompte"), 200, a => a.Number)
        .Column(Texts.Get("Label.Adresse"), 260, a => a.Address)
        .Amount(Texts.Get("Label.Solde"), 130, a => BalanceUpTo(a, long.MaxValue), a => ListTools.SignInk(BalanceUpTo(a, long.MaxValue)));

    private static async void EditAccount(Window owner, BankAccount account)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.CompteBancaire"),
            new[] { FormField.Text("Bank", Texts.Get("Label.Banque"), account?.Bank).Required(), FormField.Text("Number", Texts.Get("Label.NCompte"), account?.Number).Required(), FormField.Text("Address", Texts.Get("Label.Adresse"), account?.Address) },
            1,
            440,
            340,
            v => ShopBook.Accounts.Any(a => a != account && a.Bank == v.Text("Bank") && a.Number == v.Text("Number")) ? Texts.Get("Label.CeCompteExisteDeja") : null);
        if (values == null)
        {
            return;
        }

        var changed = new BankAccount { Id = account?.Id, Bank = values.Text("Bank"), Number = values.Text("Number"), Address = values.Text("Address") };
        await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(changed));
    }

    private static async void RemoveAccount(Window owner, BankAccount account)
    {
        if (ShopBook.Bank.Any(b => b.Account == account))
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CeCompteADesOperationsIlNePeutPasEtreSupprime"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLeCompteP0", account), yesIsDefault: false))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(account));
        }
    }
}
