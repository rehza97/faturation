using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The till, the profit, the general expenses and the bank.</summary>
internal static class MoneyLists
{
    /// <summary>The ways to pay.</summary>
    internal static string[] Modes => Texts.Get("Label.EspeceCIBChequeVirementVersement").Split('|');

    /// <summary>The ways to pay now: everything but the last one, "À terme".</summary>
    internal static string[] PaidModes => Modes.Take(Modes.Length - 1).ToArray();

    /// <summary>The tabs of the till window.</summary>
    internal static RecordListDefinition[] Till() => new RecordListDefinition[] { Entries(), Profit(), PerClient() };

    /// <summary>The general expenses.</summary>
    internal static RecordListDefinition Expenses() => new RecordListDefinition<ExpenseRecord>("Expenses", Texts.Get("Label.FraisGeneraux"), () => ShopBook.Expenses)
        .Dated(e => e.Date, PeriodKind.Month)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditExpense(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveExpense)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditExpense, true)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", (w, e) => DocumentPreview.Show(w, ShopDocuments.Expense(e)))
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
        .Button("Accounts", Texts.Get("Label.Comptes"), "\uE825", "#C000B0", w => ListTools.Open(w, Accounts()))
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
        _ => Texts.Get("Label.SortieDuCoffre"),
    };

    private static RecordListDefinition Entries() => new RecordListDefinition<MoneyEntry>("Till", Texts.Get("Label.Caisse"), () => ShopBook.Money)
        .OnTab(Texts.Get("Label.Caisse"))
        .Dated(m => m.Date, PeriodKind.Day)
        .Button("In", Texts.Get("Label.CoffrePlus"), ListTools.AddGlyph, ListTools.Green, w => MoveSafe(w, true))
        .Button("Out", Texts.Get("Label.Coffre"), ListTools.RemoveGlyph, ListTools.Red, w => MoveSafe(w, false))
        .Button("Summary", Texts.Get("Label.Recapitulatif"), ListTools.DocumentGlyph, "#44546A", ShowSummary)
        .Filter(Texts.Get("Label.Reglement"), Texts.Get("Label.TousEspeceCIBChequeVirementVersement"), 0, (o, m) => o == 0 || m.Mode == Modes[o - 1])
        .Filter(Texts.Get("Label.Type"), Texts.Get("Label.TousRecettesDepenses"), 0, (o, m) => o == 0 || m.Amount > 0 == (o == 1))
        .When(m => m.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Operations"), 180, m => NameOf(m.Kind))
        .Column(Texts.Get("Label.Type"), 80, m => m.Amount > 0 ? Texts.Get("Label.Recette") : Texts.Get("Label.Depense"), HorizontalAlignment.Center, m => m.Amount > 0 ? ListTools.Green : ListTools.Red)
        .Column(Texts.Get("Label.Reglement"), 90, m => m.Mode)
        .Column(Texts.Get("Label.Destinataires"), 200, m => m.Name)
        .Column(Texts.Get("Label.Ville"), 110, m => m.Party?.City)
        .Amount(Texts.Get("Label.Montant"), 120, m => m.Amount, m => ListTools.SignInk(m.Amount))
        .Total(Texts.Get("Label.Recettes"), all => ShopDocuments.Dinars(all.Where(m => m.Amount > 0).Sum(m => m.Amount)), ListTools.Green)
        .Total(Texts.Get("Label.Depenses"), all => ShopDocuments.Dinars(all.Where(m => m.Amount < 0).Sum(m => m.Amount)), ListTools.Red)
        .Total(Texts.Get("Label.TotalCheques"), all => ShopDocuments.Dinars(all.Where(m => m.Mode == Modes[2]).Sum(m => m.Amount)))
        .Sum(Texts.Get("Label.BalanceDeLaPeriode"), m => m.Amount)
        .Total(Texts.Get("Label.FondDeCaisseEspecesAujourdHui"), _ => ShopDocuments.Dinars(CashNow()), ListTools.Navy, true);

    private static RecordListDefinition Profit() => new RecordListDefinition<ProfitLine>("Profit", Texts.Get("Label.Benefice"), ProfitLine.All)
        .OnTab(Texts.Get("Label.Benefice"))
        .Dated(p => p.Date, PeriodKind.Month)
        .When(p => p.Date)
        .Column(Texts.Get("Label.Operation"), 130, p => p.What)
        .Column(Texts.Get("Label.N"), 90, p => p.Number)
        .Column(Texts.Get("Label.Client"), 200, p => p.Name)
        .Amount(Texts.Get("Label.ChiffreDAffaires"), 120, p => p.Turnover)
        .Amount(Texts.Get("Label.CoutDAchat"), 120, p => p.Cost)
        .Amount(Texts.Get("Label.Frais"), 100, p => p.Expense)
        .Amount(Texts.Get("Label.Benefice"), 120, p => p.Profit, p => ListTools.SignInk(p.Profit) ?? ListTools.Green)
        .Sum(Texts.Get("Label.CAHT"), p => p.Turnover)
        .Sum(Texts.Get("Label.CoutDAchat"), p => p.Cost)
        .Sum(Texts.Get("Label.Frais"), p => p.Expense)
        .Sum(Texts.Get("Label.Benefice"), p => p.Profit, ListTools.Navy, true)
        .Total(Texts.Get("Label.PctDuCA"), all => all.Sum(p => p.Turnover) == 0 ? "0 %" : ScreenAmounts.Quantity(decimal.Round(all.Sum(p => p.Profit) * 100m / all.Sum(p => p.Turnover), 2)) + " %");

    private static RecordListDefinition PerClient() => new RecordListDefinition<IGrouping<string, ProfitLine>>("PerClient", Texts.Get("Label.BeneficeParClient"))
        .OnTab(Texts.Get("Label.ParClients"))
        .ForPeriod(period => ProfitLine.All().Where(p => p.Expense == 0 && period.Contains(p.Date)).GroupBy(p => p.Name).OrderByDescending(g => g.Sum(p => p.Turnover)), PeriodKind.Month)
        .Column(Texts.Get("Label.Client"), 340, g => g.Key)
        .Amount(Texts.Get("Label.ChiffreDAffaires"), 160, g => g.Sum(p => p.Turnover))
        .Amount(Texts.Get("Label.Benefice"), 160, g => g.Sum(p => p.Profit), g => ListTools.SignInk(g.Sum(p => p.Profit)) ?? ListTools.Green)
        .Sum(Texts.Get("Label.ChiffreDAffaires"), g => g.Sum(p => p.Turnover))
        .Sum(Texts.Get("Label.Benefice"), g => g.Sum(p => p.Profit), ListTools.Navy, true);

    private static decimal CashNow() => ShopBook.Money.Where(m => m.Mode == Modes[0]).Sum(m => m.Amount);

    private static async void MoveSafe(Window owner, bool isIn)
    {
        var values = FormDialog.Ask(
            owner,
            isIn ? Texts.Get("Label.EntreeAuCoffre") : Texts.Get("Label.SortieDuCoffre"),
            new[] { FormField.Number("Amount", Texts.Get("Label.Montant")).Required(), FormField.Text("Remark", Texts.Get("Label.Observation")) },
            1,
            400,
            290,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero")
                : !isIn && v.Number("Amount") > CashNow() ? Texts.Get("Label.IlNYAPasAssezDEspecesDansLaCaisse")
                : null,
            colour: isIn ? ListTools.Green : ListTools.Red);
        if (values != null)
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.MoveSafeAsync((isIn ? 1 : -1) * values.Number("Amount"), values.Text("Remark")));
        }
    }

    private static void ShowSummary(Window owner)
    {
        var today = ShopBook.Money.Where(m => m.Date.Date == DateTime.Today).ToList();
        var figures = Enum.GetValues(typeof(MoneyKind)).Cast<MoneyKind>().Select(k => new PrintFigure(NameOf(k), ShopDocuments.Dinars(today.Where(m => m.Kind == k).Sum(m => m.Amount)))).ToList();
        figures.Add(new PrintFigure(Texts.Get("Label.BalanceDuJour"), ShopDocuments.Dinars(today.Sum(m => m.Amount)), true));
        figures.Add(new PrintFigure(Texts.Get("Label.FondDeCaisseEspeces"), ShopDocuments.Dinars(CashNow()), true));
        DocumentPreview.Show(owner, new PrintModel { Title = Texts.Get("Label.RecapitulatifDeCaisse"), Number = Texts.Get("Label.DuJour"), Figures = figures, Signatures = new[] { Texts.Get("Label.LeCaissier"), Texts.Get("Label.LeResponsable") }, Paper = PaperKind.A5 });
    }

    private static async void EditExpense(Window owner, ExpenseRecord expense)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.FraisGeneraux"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), expense?.Date ?? DateTime.Today),
                FormField.OpenChoice("Type", Texts.Get("Label.Type"), ShopBook.ExpenseTypes, expense?.Type ?? ShopBook.ExpenseTypes[0]).Required(),
                FormField.Text("Recipient", Texts.Get("Label.Destinataire"), expense?.Recipient).Required(),
                FormField.Number("Amount", Texts.Get("Label.Montant"), expense?.Amount ?? 0m).Required(),
                FormField.Choice("Mode", Texts.Get("Label.Mode"), PaidModes, expense?.Mode ?? Modes[0]),
                FormField.Text("Remark", Texts.Get("Label.Observation"), expense?.Remark),
            },
            2,
            580,
            360,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero") : null);
        if (values == null)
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

    private static decimal BalanceNow(string account) => ShopBook.Bank.Where(b => b.Account.ToString() == account).Sum(b => b.Amount);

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
