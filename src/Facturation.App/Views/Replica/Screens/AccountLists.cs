using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What clients owe and what suppliers are owed, with payments and statements.</summary>
internal static class AccountLists
{
    /// <summary>The tabs of the payments window.</summary>
    internal static RecordListDefinition[] All() => new[]
    {
        Situation(true),
        Situation(false),
        Barter(),
    };

    /// <summary>The account of one client or supplier, line by line.</summary>
    internal static RecordListDefinition Statement(ShopParty party, bool isClient) => new RecordListDefinition<AccountLine>(
            "Statement", Texts.Format("Label.SituationP0", party.Name), () => ShopBook.Statement(party, isClient))
        .Dated(l => l.Date, PeriodKind.All)
        .Button("Pay", Texts.Get("Label.Versement"), ListTools.MoneyGlyph, ListTools.Green, w => Pay(w, party, isClient))
        .Button("Settle", Texts.Get("Label.Solder"), "\uE73E", ListTools.Blue, w => Settle(w, party, isClient))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, ListTools.Red, RemovePayment)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", ShowSource, true)
        .When(l => l.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, x => x.User)
        .Column(Texts.Get("Label.Operation"), 120, l => l.What)
        .Column(Texts.Get("Label.N"), 90, l => l.Number)
        .Column(Texts.Get("Label.Mode"), 90, l => l.Mode)
        .Amount(Texts.Get("Label.Versements"), 110, l => l.Payment, _ => ListTools.Green)
        .Amount(Texts.Get("Label.Montant"), 110, l => l.Charge, _ => ListTools.Red)
        .Amount(Texts.Get("Label.SoldeCapitals"), 120, l => l.Balance, l => ListTools.SignInk(l.Balance))
        .Sum(Texts.Get("Label.TotalVersements"), l => l.Payment, ListTools.Green)
        .Sum(isClient ? Texts.Get("Label.TotalDesVentes") : Texts.Get("Label.TotalDesAchats"), l => l.Charge)
        .Total(Texts.Get("Label.SoldeCapitals"), all => ShopDocuments.Dinars(party.Balance), ListTools.Navy, true);

    private static RecordListDefinition Situation(bool isClient) => new RecordListDefinition<ShopParty>(
            isClient ? "ClientDebts" : "SupplierDebts",
            isClient ? Texts.Get("Label.CreancesClients") : Texts.Get("Label.DettesFournisseurs"),
            () => isClient ? ShopParty.Clients.Where(c => c != ShopParty.Anonymous) : ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock))
        .OnTab(isClient ? Texts.Get("Label.Creances") : Texts.Get("Label.Dettes"))
        .RowButton("Pay", Texts.Get("Label.Versement"), ListTools.MoneyGlyph, ListTools.Green, (w, p) => Pay(w, p, isClient))
        .RowButton("Statement", Texts.Get("Label.SituationDetaillee"), ListTools.DetailsGlyph, "#333B47", (w, p) => ListTools.Open(w, Statement(p, isClient)), true)
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.NomVilleEcheanceSolde"), 0, (o, all) => o switch
        {
            0 => all.OrderBy(p => p.Name),
            1 => all.OrderBy(p => p.City),
            2 => all.OrderBy(p => p.DueDate ?? DateTime.MaxValue),
            _ => all.OrderBy(p => p.Balance),
        })
        .Filter(Texts.Get("Label.Signe"), Texts.Get("Label.Plus0Tous"), 3, (o, p) => o == 3 || Math.Sign(p.Balance) == (o == 0 ? 1 : o == 1 ? -1 : 0))
        .Column(isClient ? Texts.Get("Label.Clients") : Texts.Get("Label.Fournisseurs"), 240, p => p.Name)
        .Column(Texts.Get("Label.Villes"), 110, p => p.City)
        .Column(Texts.Get("Label.Tel"), 120, p => p.Phone)
        .Amount(Texts.Get("Label.TotalVersements"), 120, p => ShopBook.Statement(p, isClient).Sum(l => l.Payment))
        .Amount(isClient ? Texts.Get("Label.TotalVentes") : Texts.Get("Label.TotalAchats"), 120, p => ShopBook.Statement(p, isClient).Sum(l => l.Charge))
        .Amount(Texts.Get("Label.Solde"), 120, p => p.Balance, p => p.Balance == 0 ? null : p.Balance > 0 == isClient ? ListTools.Green : ListTools.Red)
        .Column(Texts.Get("Label.Echeance"), 90, p => ScreenDates.Day(p.DueDate), HorizontalAlignment.Center, p => p.DueDate < DateTime.Today ? ListTools.Red : null)
        .Column(Texts.Get("Label.DernierPassage"), 100, p => ScreenDates.Day(ShopBook.Documents.Where(d => d.Party == p).Select(d => (DateTime?)d.Date).Max()), HorizontalAlignment.Center)
        .Total(Texts.Get("Label.Nombre"), all => all.Count.ToString(CultureInfo.InvariantCulture))
        .Sum(isClient ? Texts.Get("Label.LesClientsDoivent") : Texts.Get("Label.AvoirsChezLesFournisseurs"), p => Math.Max(0m, -p.Balance), isClient ? ListTools.Red : ListTools.Green, isClient)
        .Sum(isClient ? Texts.Get("Label.AvoirsDesClients") : Texts.Get("Label.LeMagasinDoit"), p => Math.Max(0m, p.Balance), isClient ? ListTools.Green : ListTools.Red, !isClient);

    private static RecordListDefinition Barter() => new RecordListDefinition<ShopParty>("Barter", Texts.Get("Label.TROCClientsAussiFournisseurs"), () => ShopParty.Clients.Where(c => c.TradePartner != null))
        .OnTab(Texts.Get("Label.TROC"))
        .RowButton("PayIn", Texts.Get("Label.VersementDuClient"), ListTools.MoneyGlyph, ListTools.Green, (w, c) => Pay(w, c, true))
        .RowButton("PayOut", Texts.Get("Label.VersementAuFournisseur"), ListTools.MoneyGlyph, ListTools.Red, (w, c) => Pay(w, c.TradePartner, false))
        .Column(Texts.Get("Label.Client"), 220, c => c.Name)
        .Column(Texts.Get("Label.Fournisseur"), 220, c => c.TradePartner.Name)
        .Amount(Texts.Get("Label.SoldeDesVentes"), 130, c => c.Balance, c => ListTools.SignInk(c.Balance))
        .Amount(Texts.Get("Label.DetteDesAchats"), 130, c => c.TradePartner.Balance)
        .Amount(Texts.Get("Label.SoldeAPayer"), 130, c => c.Balance + c.TradePartner.Balance, c => ListTools.SignInk(c.Balance + c.TradePartner.Balance))
        .Sum(Texts.Get("Label.SoldeAPayer"), c => c.Balance + c.TradePartner.Balance, ListTools.Navy, true);

    /// <summary>What is still to pay: the client's debt, or the shop's debt to a supplier.</summary>
    private static decimal Owed(ShopParty party, bool isClient) => Math.Max(0m, isClient ? -party.Balance : party.Balance);

    private static async void Pay(Window owner, ShopParty party, bool isClient)
    {
        var values = FormDialog.Ask(
            owner,
            isClient ? Texts.Get("Label.VersementDUnClient") : Texts.Get("Label.VersementAUnFournisseur"),
            new[]
            {
                FormField.Info("Party", isClient ? Texts.Get("Label.Client") : Texts.Get("Label.Fournisseur"), party.Name).Wide(),
                FormField.Date("Date", Texts.Get("Label.Date"), DateTime.Today),
                FormField.Info("Balance", Texts.Get("Label.SoldeActuel"), ShopDocuments.Dinars(party.Balance)),
                FormField.Number("Amount", Texts.Get("Label.MontantVerse"), Owed(party, isClient)).Required(),
                FormField.Info("After", Texts.Get("Label.NouveauSolde"), string.Empty),
                FormField.Choice("Mode", Texts.Get("Label.Reglement"), MoneyLists.PaidModes, MoneyLists.Modes[0]),
                FormField.Text("Remark", Texts.Get("Label.Observation")),
                FormField.Text("Piece", Texts.Get("Pay2.Piece")),
                FormField.Choice("Account", Texts.Get("Pay2.MyAccount"), ShopBook.Accounts.Select(a => a.ToString()).ToList(), ShopBook.Accounts.FirstOrDefault()?.ToString() ?? string.Empty),
            },
            2,
            580,
            470,
            v => v.Number("Amount") <= 0 ? Texts.Get("Label.LeMontantDoitEtrePlusGrandQueZero") : null,
            f => f.SetInfo("After", ShopDocuments.Dinars(party.Balance + (isClient ? 1 : -1) * f.Values.Number("Amount"))),
            "#0E8A3A");
        if (values != null)
        {
            var isCash = values.Text("Mode") == MoneyLists.Modes[0];
            var account = isCash ? null : ShopBook.Accounts.FirstOrDefault(a => a.ToString() == values.Text("Account"));
            await RecordAsync(owner, party, values.Number("Amount"), values.Text("Mode"), values.Date("Date"), values.Text("Remark"), account, isCash ? string.Empty : values.Text("Piece"));
        }
    }

    private static async void Settle(Window owner, ShopParty party, bool isClient)
    {
        var owed = Owed(party, isClient);
        if (owed == 0)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.IlNeResteRienAPayer"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.EnregistrerUnVersementDeP0PourSolderCeCompte", ShopDocuments.Dinars(owed))))
        {
            await RecordAsync(owner, party, owed, MoneyLists.Modes[0], DateTime.Now, Texts.Get("Label.CompteSolde"));
        }
    }

    private static async Task RecordAsync(Window owner, ShopParty party, decimal amount, string mode, DateTime date, string remark, BankAccount account = null, string piece = "")
    {
        var saved = await ShopDesk.RunAsync(owner, () => ShopDesk.PayAsync(party, amount, mode, date, remark, account, piece));
        if (saved != null && ScreenCatalog.Ask(owner, Texts.Get("Label.ImprimerLeBonDeVersement")))
        {
            DocumentPreview.Show(owner, ShopDocuments.Voucher(ShopBook.MoneyWith(saved)));
        }
    }

    private static async void RemovePayment(Window owner, AccountLine line)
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

    private static void ShowSource(Window owner, AccountLine line)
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
}
