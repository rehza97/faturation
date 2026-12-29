using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Lists;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What clients owe and what suppliers are owed: one line per account, line by line, and clients who are suppliers too.</summary>
internal static class AccountLists
{
    /// <summary>The tabs of the payments window.</summary>
    internal static RecordListDefinition[] All() => Access.May(RightsCatalog.Suppliers)
        ? new[] { Situation(true), Movements(true), Situation(false), Movements(false), Barter() }
        : new[] { Situation(true), Movements(true) };

    /// <summary>The account of one client or supplier, line by line.</summary>
    internal static RecordListDefinition Statement(ShopParty party, bool isClient) =>
        WithLines(
            new RecordListDefinition<AccountLine>("Statement", Texts.Format("Label.SituationP0", party.Name), () => ShopBook.Statement(party, isClient))
                .Button("Pay", Texts.Get("Label.Versement"), ListTools.MoneyGlyph, ListTools.Green, w => PaymentDesk.Pay(w, party, isClient)).Needs(RightsCatalog.Payments)
                .Button("Settle", Texts.Get("Label.Solder"), "\uE73E", ListTools.Blue, w => PaymentDesk.Settle(w, party, isClient)).Needs(RightsCatalog.Payments),
            isClient)
            .Dated(l => l.Date, PeriodKind.All)
            .Filter(Texts.Get("Label.Operation"), Texts.Get("Debt2.Kinds"), 0, IsKind)
            .Total(Texts.Get("Label.SoldeCapitals"), _ => ShopDocuments.Dinars(party.Balance), ListTools.Navy, true);

    /// <summary>A client who is a supplier too: sales, purchases and payments in one list with one balance.</summary>
    internal static RecordListDefinition BarterStatement(ShopParty client) => new RecordListDefinition<AccountLine>(
            "BarterLines", Texts.Format("Label.SituationP0", client.Name), () => BarterLines(client))
        .Dated(l => l.Date, PeriodKind.All)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", PaymentDesk.ShowSource, true).ForReading()
        .When(l => l.Date)
        .Column(Texts.Get("Label.Operation"), 120, l => l.What)
        .Column(Texts.Get("Label.N"), 90, l => l.Number)
        .Column(Texts.Get("Label.Mode"), 90, l => l.Mode)
        .Amount(Texts.Get("Debt2.Purchases"), 110, l => l.Party == client ? 0m : l.Charge)
        .Amount(Texts.Get("Debt2.PaidToSupplier"), 120, l => l.Party == client ? 0m : l.Payment)
        .Amount(Texts.Get("Debt2.Sales"), 110, l => l.Party == client ? l.Charge : 0m)
        .Amount(Texts.Get("Debt2.PaidByClient"), 120, l => l.Party == client ? l.Payment : 0m)
        .Amount(Texts.Get("Label.SoldeCapitals"), 120, l => l.Balance, l => ListTools.SignInk(l.Balance))
        .Total(Texts.Get("Label.SoldeAPayer"), _ => ShopDocuments.Dinars(client.Balance + client.TradePartner.Balance), ListTools.Navy, true);

    /// <summary>The lines of both accounts in order. The balance is above zero when the shop owes, like the balance of a client in credit.</summary>
    internal static IReadOnlyList<AccountLine> BarterLines(ShopParty client)
    {
        var balance = client.OpeningBalance + client.TradePartner.OpeningBalance;
        return ShopBook.Statement(client, true).Skip(1).Concat(ShopBook.Statement(client.TradePartner, false).Skip(1)).OrderBy(l => l.Date).Select(l =>
        {
            l.Balance = balance += l.Party == client ? l.Payment - l.Charge : l.Charge - l.Payment;
            return l;
        }).ToList();
    }

    private static RecordListDefinition Movements(bool isClient) =>
        WithLines(
            new RecordListDefinition<AccountLine>(
                isClient ? "ClientLines" : "SupplierLines",
                Texts.Get(isClient ? "Debt2.ClientLines" : "Debt2.SupplierLines"),
                () => Parties(isClient).SelectMany(p => ShopBook.Statement(p, isClient).Skip(1)).OrderByDescending(l => l.Date)).Column(Texts.Get(isClient ? "Label.Client" : "Label.Fournisseur"), 180, l => l.Party.Name),
            isClient)
            .OnTab(Texts.Get(isClient ? "Debt2.ClientLines" : "Debt2.SupplierLines"))
            .Dated(l => l.Date, PeriodKind.Month)
            .Filter(Texts.Get("Label.Operation"), Texts.Get("Debt2.Kinds"), 0, IsKind)
            .FilterBy(Texts.Get("Label.Mode"), MoneyLists.Modes, l => l.Mode)
            .FilterBy(Texts.Get("Label.Utilisateur2"), ShopBook.UserNames, l => l.User);

    /// <summary>The columns, buttons and sums every list of account lines has.</summary>
    private static RecordListDefinition<AccountLine> WithLines(RecordListDefinition<AccountLine> list, bool isClient) => list
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", PaymentDesk.Correct).Needs(RightsCatalog.EditPayments)
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, ListTools.Red, PaymentDesk.Remove).Needs(RightsCatalog.EditPayments)
        .RowButton("Document", Texts.Get("Label.VoirLeBon"), ListTools.DocumentGlyph, "#44546A", PaymentDesk.ShowSource, true).ForReading()
        .When(l => l.Date)
        .Column(Texts.Get("Label.Utilisateur2"), 90, l => l.User)
        .Column(Texts.Get("Label.Operation"), 90, l => l.What)
        .Column(Texts.Get("Label.N"), 90, l => l.Number)
        .Column(Texts.Get("Label.NFact"), 70, l => (l.Source as TradeDocument)?.InvoiceNumber)
        .Column(Texts.Get("Label.Mode"), 90, l => l.Mode)
        .Column(Texts.Get("Label.Livreur"), 90, l => (l.Source as TradeDocument)?.Carrier)
        .Amount(Texts.Get("Label.Versements"), 110, l => l.Payment, _ => ListTools.Green)
        .Amount(Texts.Get("Label.Montant"), 110, l => l.Charge, _ => ListTools.Red)
        .Amount(Texts.Get("Label.SoldeCapitals"), 120, l => l.Balance, l => l.Balance == 0 ? null : l.Balance > 0 == isClient ? ListTools.Green : ListTools.Red)
        .Sum(Texts.Get("Label.TotalVersements"), l => IsReturn(l) ? 0m : l.Payment, ListTools.Green)
        .Sum(Texts.Get(isClient ? "Label.TotalDesVentes" : "Label.TotalDesAchats"), l => l.Charge)
        .Sum(Texts.Get("Debt2.Credits"), l => IsReturn(l) ? l.Payment : 0m);

    private static bool IsReturn(AccountLine line) => line.Source is TradeDocument { Kind: TradeKind.CustomerReturn or TradeKind.SupplierReturn };

    private static bool IsKind(int option, AccountLine line) => option switch
    {
        0 => true,
        1 => line.Source is TradeDocument && !IsReturn(line),
        2 => line.Source is MoneyEntry,
        _ => IsReturn(line),
    };

    private static IEnumerable<ShopParty> Parties(bool isClient) => isClient ? ShopParty.Clients.Where(c => c != ShopParty.Anonymous) : ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock);

    private static DateTime? LastVisit(ShopParty party) => ShopBook.DocumentsOf(party).Where(d => !d.Cancelled).Select(d => (DateTime?)d.Date).Max();

    private static RecordListDefinition Situation(bool isClient)
    {
        var list = new RecordListDefinition<ShopParty>(
                isClient ? "ClientDebts" : "SupplierDebts", Texts.Get(isClient ? "Label.CreancesClients" : "Label.DettesFournisseurs"), () => Parties(isClient))
            .OnTab(Texts.Get(isClient ? "Label.Creances" : "Label.Dettes"))
            .RowButton("Pay", Texts.Get("Label.Versement"), ListTools.MoneyGlyph, ListTools.Green, (w, p) => PaymentDesk.Pay(w, p, isClient))
            .RowButton("Settle", Texts.Get("Label.Solder"), "\uE73E", ListTools.Blue, (w, p) => PaymentDesk.Settle(w, p, isClient))
            .RowButton("Statement", Texts.Get("Label.SituationDetaillee"), ListTools.DetailsGlyph, "#333B47", (w, p) => ListTools.Open(w, Statement(p, isClient)), true).ForReading()
            .PrintsLine((w, p) => DocumentPreview.Show(w, ShopDocuments.Account(p, isClient)))
            .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Debt2.Orders"), 0, (o, all) => o switch
            {
                0 => all.OrderBy(p => p.Name),
                1 => all.OrderBy(p => p.City),
                2 => all.OrderBy(p => p.DueDate ?? DateTime.MaxValue),
                3 => all.OrderBy(p => p.Balance),
                _ => all.OrderByDescending(p => LastVisit(p) ?? DateTime.MinValue),
            })
            .Filter(Texts.Get("Label.Signe"), Texts.Get("Label.Plus0Tous"), 3, (o, p) => o == 3 || Math.Sign(p.Balance) == (o == 0 ? 1 : o == 1 ? -1 : 0))
            .FilterBy(Texts.Get("Label.Villes"), Parties(isClient).Select(p => p.City), p => p.City);
        if (isClient)
        {
            list.FilterBy(Texts.Get("Label.Categorie"), Parties(true).Select(p => p.Category), p => p.Category);
        }

        return list
            .Column(Texts.Get(isClient ? "Label.Clients" : "Label.Fournisseurs"), 240, p => p.Name)
            .Column(Texts.Get("Label.Villes"), 110, p => p.City)
            .Column(Texts.Get("Label.Tel"), 120, p => p.Phone)
            .Amount(Texts.Get("Label.TotalVersements"), 120, p => ShopBook.Statement(p, isClient).Sum(l => l.Payment))
            .Amount(Texts.Get(isClient ? "Label.TotalVentes" : "Label.TotalAchats"), 120, p => ShopBook.Statement(p, isClient).Sum(l => l.Charge))
            .Amount(Texts.Get("Label.Solde"), 120, p => p.Balance, p => p.Balance == 0 ? null : p.Balance > 0 == isClient ? ListTools.Green : ListTools.Red)
            .Column(Texts.Get("Label.Echeance"), 90, p => ScreenDates.Day(p.DueDate), HorizontalAlignment.Center, p => p.DueDate < DateTime.Today ? ListTools.Red : null)
            .Column(Texts.Get("Label.DernierPassage"), 100, p => ScreenDates.Day(LastVisit(p)), HorizontalAlignment.Center)
            .Total(Texts.Get("Label.Nombre"), all => all.Count.ToString(CultureInfo.InvariantCulture))
            .Sum(Texts.Get(isClient ? "Label.LesClientsDoivent" : "Label.AvoirsChezLesFournisseurs"), p => Math.Max(0m, -p.Balance), isClient ? ListTools.Red : ListTools.Green, isClient)
            .Sum(Texts.Get(isClient ? "Label.AvoirsDesClients" : "Label.LeMagasinDoit"), p => Math.Max(0m, p.Balance), isClient ? ListTools.Green : ListTools.Red, !isClient);
    }

    private static RecordListDefinition Barter() => new RecordListDefinition<ShopParty>("Barter", Texts.Get("Label.TROCClientsAussiFournisseurs"), () => ShopParty.Clients.Where(c => c.TradePartner != null))
        .OnTab(Texts.Get("Label.TROC"))
        .RowButton("PayIn", Texts.Get("Label.VersementDuClient"), ListTools.MoneyGlyph, ListTools.Green, (w, c) => PaymentDesk.Pay(w, c, true))
        .RowButton("PayOut", Texts.Get("Label.VersementAuFournisseur"), ListTools.MoneyGlyph, ListTools.Red, (w, c) => PaymentDesk.Pay(w, c.TradePartner, false))
        .RowButton("Statement", Texts.Get("Label.SituationDetaillee"), ListTools.DetailsGlyph, "#333B47", (w, c) => ListTools.Open(w, BarterStatement(c)), true).ForReading()
        .Column(Texts.Get("Label.Client"), 220, c => c.Name)
        .Column(Texts.Get("Label.Fournisseur"), 220, c => c.TradePartner.Name)
        .Amount(Texts.Get("Label.SoldeDesVentes"), 130, c => c.Balance, c => ListTools.SignInk(c.Balance))
        .Amount(Texts.Get("Label.DetteDesAchats"), 130, c => c.TradePartner.Balance)
        .Amount(Texts.Get("Label.SoldeAPayer"), 130, c => c.Balance + c.TradePartner.Balance, c => ListTools.SignInk(c.Balance + c.TradePartner.Balance))
        .Sum(Texts.Get("Label.SoldeAPayer"), c => c.Balance + c.TradePartner.Balance, ListTools.Navy, true);
}
