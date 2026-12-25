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

/// <summary>The till: each movement, one line per day, the profit, the opening floats and the closings.</summary>
internal static class TillLists
{
    /// <summary>The tabs of the till window.</summary>
    internal static RecordListDefinition[] All() => Access.May(RightsCatalog.SeeCosts)
        ? new[] { Entries(), Days(), Profit(), PerClient(), Floats(), Closings() }
        : new[] { Entries(), Days(), Floats(), Closings() };

    private static string Cash => MoneyLists.Modes[0];

    private static decimal CashNow() => ShopBook.Money.Where(m => m.Mode == Cash).Sum(m => m.Amount);

    // ---- Movements ----

    private static RecordListDefinition Entries() => new RecordListDefinition<MoneyEntry>("Till", Texts.Get("Label.Caisse"), () => ShopBook.Money)
        .OnTab(Texts.Get("Label.Caisse"))
        .Dated(m => m.Date, PeriodKind.Day)
        .Button("In", Texts.Get("Label.CoffrePlus"), ListTools.AddGlyph, ListTools.Green, w => MoveSafe(w, true)).Needs(RightsCatalog.ManageTill)
        .Button("Out", Texts.Get("Label.Coffre"), ListTools.RemoveGlyph, ListTools.Red, w => MoveSafe(w, false)).Needs(RightsCatalog.ManageTill)
        .RowButton("Remove", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveSafe).Needs(RightsCatalog.ManageTill)
        .Button("Summary", Texts.Get("Label.Recapitulatif"), ListTools.DocumentGlyph, "#44546A", ShowSummary)
        .Button("CloseTill", Texts.Get("Till2.CloseTill"), "\uE72E", "#C000B0", CloseTill)
        .Filter(Texts.Get("Label.Type"), Texts.Get("Label.TousRecettesDepenses"), 0, (o, m) => o == 0 || m.Amount > 0 == (o == 1))
        .FilterBy(Texts.Get("Label.Reglement"), MoneyLists.PaidModes, m => m.Mode)
        .FilterBy(Texts.Get("Label.Utilisateur2"), ShopBook.UserNames, m => m.User)
        .When(m => m.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, m => m.User)
        .Column(Texts.Get("Label.Operations"), 180, m => MoneyLists.NameOf(m.Kind))
        .Column(Texts.Get("Label.Type"), 80, m => Texts.Get(m.Amount > 0 ? "Label.Recette" : "Label.Depense"), HorizontalAlignment.Center, m => m.Amount > 0 ? ListTools.Green : ListTools.Red)
        .Column(Texts.Get("Label.Reglement"), 90, m => m.Mode)
        .Column(Texts.Get("Label.Destinataires"), 200, m => m.Name)
        .Column(Texts.Get("Label.Ville"), 110, m => m.Party?.City)
        .Amount(Texts.Get("Label.Montant"), 120, m => m.Amount, m => ListTools.SignInk(m.Amount))
        .Sum(Texts.Get("Label.Recettes"), m => Math.Max(0m, m.Amount), ListTools.Green)
        .Sum(Texts.Get("Label.Depenses"), m => Math.Min(0m, m.Amount), ListTools.Red)
        .Sum(Texts.Get("Label.TotalCheques"), m => m.Mode == MoneyLists.Modes[2] ? m.Amount : 0m)
        .Sum(Texts.Get("Label.BalanceDeLaPeriode"), m => m.Amount)
        .Total(Texts.Get("Label.FondDeCaisseEspecesAujourdHui"), _ => ShopDocuments.Dinars(CashNow()), ListTools.Navy, true);

    private static RecordListDefinition Days() => new RecordListDefinition<TillDay>("TillDays", Texts.Get("Till2.Days"), TillDay.All)
        .OnTab(Texts.Get("Till2.Days"))
        .Dated(d => d.Day, PeriodKind.Month)
        .RowButton("Summary", Texts.Get("Label.Recapitulatif"), ListTools.DocumentGlyph, "#44546A", (w, d) => DocumentPreview.Show(w, ShopDocuments.TillSummary(new ScreenPeriod(PeriodKind.Range, d.Day, d.Day, d.Day))), true)
        .Column(Texts.Get("Label.Date"), 90, d => ScreenDates.Day(d.Day), HorizontalAlignment.Center)
        .Amount(Texts.Get("Till2.FromClients"), 110, d => d.FromClients)
        .Amount(Texts.Get("Till2.SupplierBack"), 110, d => d.Of(MoneyKind.SupplierRefund))
        .Amount(Texts.Get("Till2.ToSuppliers"), 110, d => d.Of(MoneyKind.SupplierPayment))
        .Amount(Texts.Get("Label.FraisGeneraux"), 110, d => d.Of(MoneyKind.Expense))
        .Amount(Texts.Get("Till2.ClientBack"), 110, d => d.Of(MoneyKind.ClientRefund))
        .Amount(Texts.Get("Label.Coffre"), 90, d => d.Of(MoneyKind.SafeOut))
        .Amount(Texts.Get("Label.CoffrePlus"), 90, d => d.Of(MoneyKind.SafeIn))
        .Amount(Texts.Get("Till2.Gaps"), 80, d => d.Of(MoneyKind.TillGap), d => ListTools.SignInk(d.Of(MoneyKind.TillGap)))
        .Amount(Texts.Get("Till2.CashPart"), 110, d => d.Cash)
        .Amount(Texts.Get("Till2.Balance"), 110, d => d.Balance, d => ListTools.SignInk(d.Balance))
        .Sum(Texts.Get("Till2.FromClients"), d => d.FromClients, ListTools.Green)
        .Sum(Texts.Get("Till2.ToSuppliers"), d => d.Of(MoneyKind.SupplierPayment), ListTools.Red)
        .Sum(Texts.Get("Label.FraisGeneraux"), d => d.Of(MoneyKind.Expense), ListTools.Red)
        .Sum(Texts.Get("Till2.CashPart"), d => d.Cash)
        .Sum(Texts.Get("Till2.Balance"), d => d.Balance, ListTools.Navy, true);

    // ---- Profit ----

    private static RecordListDefinition Profit() => new RecordListDefinition<ProfitLine>("Profit", Texts.Get("Label.Benefice"), ProfitLine.All)
        .OnTab(Texts.Get("Label.Benefice"))
        .Dated(p => p.Date, PeriodKind.Month)
        .Button("Summary", Texts.Get("Till2.ProfitSummary"), ListTools.DocumentGlyph, "#44546A", ShowProfit)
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
        .Total(Texts.Get("Label.PctDuCA"), all => ShopDocuments.Percent(all.Sum(p => p.Profit), all.Sum(p => p.Turnover)));

    private static RecordListDefinition PerClient() => new RecordListDefinition<IGrouping<string, ProfitLine>>("PerClient", Texts.Get("Label.BeneficeParClient"))
        .OnTab(Texts.Get("Label.ParClients"))
        .ForPeriod(period => ProfitLine.All().Where(p => p.Expense == 0 && period.Contains(p.Date)).GroupBy(p => p.Name).OrderByDescending(g => g.Sum(p => p.Turnover)), PeriodKind.Month)
        .Column(Texts.Get("Label.Client"), 340, g => g.Key)
        .Amount(Texts.Get("Label.ChiffreDAffaires"), 160, g => g.Sum(p => p.Turnover))
        .Amount(Texts.Get("Label.Benefice"), 160, g => g.Sum(p => p.Profit), g => ListTools.SignInk(g.Sum(p => p.Profit)) ?? ListTools.Green)
        .Sum(Texts.Get("Label.ChiffreDAffaires"), g => g.Sum(p => p.Turnover))
        .Sum(Texts.Get("Label.Benefice"), g => g.Sum(p => p.Profit), ListTools.Navy, true);

    private static void ShowSummary(Window owner) => ShowFor(owner, PeriodKind.Day, ShopDocuments.TillSummary);

    private static void ShowProfit(Window owner) => ShowFor(owner, PeriodKind.Month, ShopDocuments.ProfitSummary);

    private static void ShowFor(Window owner, PeriodKind usual, Func<ScreenPeriod, PrintModel> model)
    {
        var period = ScreenPeriod.Ask(owner, new ScreenPeriod(usual, DateTime.Today));
        if (period != null)
        {
            DocumentPreview.Show(owner, model(period));
        }
    }

    // ---- The safe ----

    private static async void MoveSafe(Window owner, bool isIn)
    {
        var noAccount = Texts.Get("Till2.NoBank");
        var values = FormDialog.Ask(
            owner,
            Texts.Get(isIn ? "Label.EntreeAuCoffre" : "Label.SortieDuCoffre"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), DateTime.Today),
                FormField.Number("Amount", Texts.Get("Label.Montant")).Required(),
                FormField.Choice("Account", Texts.Get(isIn ? "Till2.FromBank" : "Till2.ToBank"), ShopBook.Accounts.Select(a => a.ToString()).Prepend(noAccount).ToList(), noAccount).Wide(),
                FormField.Info("Balance", Texts.Get("Label.SoldeDuCompte"), "-"),
                FormField.Text("Remark", Texts.Get("Label.Observation")),
            },
            2,
            520,
            360,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero")
                : !isIn && v.Number("Amount") > CashNow() ? Texts.Get("Label.IlNYAPasAssezDEspecesDansLaCaisse")
                : null,
            f => f.SetInfo("Balance", f.Values.Text("Account") == noAccount ? "-" : ShopDocuments.Dinars(MoneyLists.BalanceNow(f.Values.Text("Account")))),
            isIn ? ListTools.Green : ListTools.Red);
        if (values == null)
        {
            return;
        }

        var account = ShopBook.Accounts.FirstOrDefault(a => a.ToString() == values.Text("Account"));
        var day = values.Date("Date").Date.Add(DateTime.Now.TimeOfDay);
        var saved = await ShopDesk.RunAsync(owner, () => ShopDesk.MoveSafeAsync((isIn ? 1 : -1) * values.Number("Amount"), values.Text("Remark"), day, account));
        if (saved != null && ScreenCatalog.Ask(owner, Texts.Get("Till2.PrintSafe"), yesIsDefault: false))
        {
            DocumentPreview.Show(owner, ShopDocuments.SafeSlip(ShopBook.MoneyWith(saved)));
        }
    }

    private static async void RemoveSafe(Window owner, MoneyEntry entry)
    {
        if (entry.Kind is not (MoneyKind.SafeIn or MoneyKind.SafeOut))
        {
            ScreenCatalog.Notify(owner, Texts.Get("Till2.OnlySafe"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Till2.AskRemoveSafe", ShopDocuments.Dinars(entry.Amount)), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.CancelSafeAsync(entry));
        }
    }

    // ---- Opening floats ----

    private static RecordListDefinition Floats() => new RecordListDefinition<TillFloat>("Floats", Texts.Get("Till2.Floats"), () => ShopBook.Floats.OrderByDescending(f => f.Day))
        .OnTab(Texts.Get("Till2.Floats"))
        .Dated(f => f.Day, PeriodKind.Month)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditFloat(w, null)).Needs(RightsCatalog.ManageTill)
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", RemoveFloat).Needs(RightsCatalog.ManageTill)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditFloat, true).Needs(RightsCatalog.ManageTill)
        .Column(Texts.Get("Label.Date"), 120, f => ScreenDates.Day(f.Day), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.Utilisateur2"), 220, f => f.User)
        .Amount(Texts.Get("Till2.Float"), 160, f => f.Amount)
        .Sum(Texts.Get("Label.Total"), f => f.Amount, ListTools.Navy, true);

    private static async void EditFloat(Window owner, TillFloat opening)
    {
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Till2.Float"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), opening?.Day ?? DateTime.Today),
                FormField.OpenChoice("User", Texts.Get("Label.Utilisateur2"), ShopBook.UserNames, opening?.User ?? ShopBook.User).Required(),
                FormField.Number("Amount", Texts.Get("Label.Montant"), opening?.Amount ?? 0m).Required(),
            },
            1,
            400,
            340,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero") : null);
        if (values != null)
        {
            var changed = new TillFloat { Id = opening?.Id, Day = values.Date("Date"), User = values.Text("User"), Amount = values.Number("Amount") };
            await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(changed));
        }
    }

    private static async void RemoveFloat(Window owner, TillFloat opening)
    {
        if (ScreenCatalog.Ask(owner, Texts.Format("Till2.AskRemoveFloat", opening.User, ScreenDates.Day(opening.Day)), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(opening));
        }
    }

    // ---- Closings ----

    private static RecordListDefinition Closings() => new RecordListDefinition<TillClosing>("Closings", Texts.Get("Till2.Closings"), () => ShopBook.Closings.OrderByDescending(c => c.Day))
        .OnTab(Texts.Get("Till2.Closings"))
        .Dated(c => c.Day, PeriodKind.Month)
        .Button("CloseTill", Texts.Get("Till2.CloseTill"), "\uE72E", "#C000B0", CloseTill)
        .RowButton("Reopen", Texts.Get("Till2.Reopen"), ListTools.BackGlyph, ListTools.Red, Reopen).Needs(RightsCatalog.ManageTill)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", (w, c) => DocumentPreview.Show(w, ShopDocuments.Closing(c)), true)
        .PrintsLine((w, c) => DocumentPreview.Show(w, ShopDocuments.Closing(c)))
        .Column(Texts.Get("Label.Date"), 90, c => ScreenDates.Day(c.Day), HorizontalAlignment.Center)
        .Column(Texts.Get("Label.Utilisateur2"), 120, c => c.User)
        .Amount(Texts.Get("Till2.Float"), 110, c => c.Float)
        .Amount(Texts.Get("Till2.CashOfDay"), 120, c => c.Cash)
        .Amount(Texts.Get("Till2.Expected"), 120, c => c.Expected)
        .Amount(Texts.Get("Till2.Counted"), 120, c => c.Counted)
        .Amount(Texts.Get("Till2.Gap"), 100, c => c.Gap, c => ListTools.SignInk(c.Gap) ?? (c.Gap > 0 ? ListTools.Green : null))
        .Amount(Texts.Get("Till2.Since"), 110, c => c.Since, c => c.Since != 0 ? ListTools.Red : null)
        .Column(Texts.Get("Till2.ClosedBy"), 110, c => c.ClosedBy)
        .Column(Texts.Get("Label.Observation"), 160, c => c.Remark)
        .Total(Texts.Get("Label.Nombre"), all => all.Count.ToString(CultureInfo.InvariantCulture))
        .Sum(Texts.Get("Till2.Missing"), c => Math.Min(0m, c.Gap), ListTools.Red)
        .Sum(Texts.Get("Till2.TooMuch"), c => Math.Max(0m, c.Gap), ListTools.Green)
        .Sum(Texts.Get("Till2.Gaps"), c => c.Gap, ListTools.Navy, true);

    private static async void CloseTill(Window owner)
    {
        TillClosing Read(FormValues v) => new()
        {
            Day = v.Date("Date").Date,
            User = v.Text("User"),
            Float = ShopBook.FloatOf(v.Text("User"), v.Date("Date")),
            Cash = ShopBook.CashOf(v.Text("User"), v.Date("Date")),
            Counted = v.Number("Counted"),
            Remark = v.Text("Remark"),
        };
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Till2.CloseTill"),
            new[]
            {
                FormField.Date("Date", Texts.Get("Label.Date"), DateTime.Today),
                FormField.Choice("User", Texts.Get("Label.Utilisateur2"), ShopBook.UserNames, ShopBook.User).Required(),
                FormField.Info("Float", Texts.Get("Till2.Float"), string.Empty),
                FormField.Info("Cash", Texts.Get("Till2.CashOfDay"), string.Empty),
                FormField.Info("Expected", Texts.Get("Till2.Expected"), string.Empty),
                FormField.NumberAsTyped("Counted", Texts.Get("Till2.Counted"), string.Empty).Required(),
                FormField.Info("Gap", Texts.Get("Till2.Gap"), string.Empty),
                FormField.Text("Remark", Texts.Get("Label.Observation")),
            },
            2,
            560,
            430,
            v => v.Number("Counted") < 0 ? Texts.Get("Till2.CountBelowZero")
                : ShopBook.Closings.Any(c => c.User == v.Text("User") && c.Day == v.Date("Date").Date) ? Texts.Get("Err.till_closed")
                : null,
            f =>
            {
                var closing = Read(f.Values);
                f.SetInfo("Float", ShopDocuments.Dinars(closing.Float));
                f.SetInfo("Cash", ShopDocuments.Dinars(closing.Cash));
                f.SetInfo("Expected", ShopDocuments.Dinars(closing.Expected));
                f.SetInfo("Gap", f.Values.Text("Counted").Length == 0 ? "-" : ShopDocuments.Dinars(closing.Gap));
            },
            "#8E24AA");
        if (values == null)
        {
            return;
        }

        var asked = Read(values);
        if (asked.Gap != 0 && !ScreenCatalog.Ask(owner, Texts.Format("Till2.AskGap", ShopDocuments.Dinars(asked.Gap)), yesIsDefault: false, warning: true))
        {
            return;
        }

        var saved = await ShopDesk.RunAsync(owner, () => ShopDesk.CloseTillAsync(asked));
        if (saved != null && ShopBook.Closings.FirstOrDefault(c => c.Id == saved) is { } closed)
        {
            DocumentPreview.Show(owner, ShopDocuments.Closing(closed));
        }
    }

    private static async void Reopen(Window owner, TillClosing closing)
    {
        if (ScreenCatalog.Ask(owner, Texts.Format("Till2.AskReopen", closing.User, ScreenDates.Day(closing.Day)), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.ReopenTillAsync(closing));
        }
    }
}
