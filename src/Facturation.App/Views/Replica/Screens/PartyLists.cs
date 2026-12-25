using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>The clients and suppliers and their forms.</summary>
internal static class PartyLists
{
    /// <summary>Typed in the credit-code box to take the code away; an empty box keeps it.</summary>
    private const string NoCode = "-";

    /// <summary>The clients.</summary>
    internal static RecordListDefinition Clients() => new RecordListDefinition<ShopParty>("Clients", Texts.Get("Label.Clients"), () => ShopParty.Clients.Where(c => c != ShopParty.Anonymous))
        .WithBand(ListTools.GreyBand)
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditClient(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", Remove)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditClient, true)
        .RowButton("Account", Texts.Get("Label.Situation"), ListTools.MoneyGlyph, ListTools.Green, (w, c) => ListTools.Open(w, AccountLists.Statement(c, true)))
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiqueCodeVilleMeilleurCA"), 0, (o, all) => o switch
        {
            0 => all.OrderBy(c => c.Name),
            1 => all.OrderBy(c => c.Code),
            2 => all.OrderBy(c => c.City),
            _ => all.OrderByDescending(Turnover),
        })
        .Column(Texts.Get("Label.Code"), 70, c => c.Code)
        .Column(Texts.Get("Label.Clients"), 260, c => c.Name)
        .Column(Texts.Get("Label.Tel"), 130, c => c.Phone)
        .Column(Texts.Get("Label.Villes"), 130, c => c.City)
        .Column(Texts.Get("Label.Categorie"), 90, c => c.Category)
        .Column(Texts.Get("Label.Regime"), 90, c => c.IsFlatRate ? Texts.Get("Label.Forfaitaire") : Texts.Get("Label.Reel"))
        .Column(Texts.Get("Label.FacturePossible"), 100, c => SalesLists.YesNo(c.HasTaxNumbers), HorizontalAlignment.Center, c => c.HasTaxNumbers ? ListTools.Green : ListTools.Red)
        .Amount(Texts.Get("Label.Solde"), 110, c => c.Balance, c => ListTools.SignInk(c.Balance))
        .Total(Texts.Get("Label.NombreDeClients"), all => all.Count.ToString(CultureInfo.InvariantCulture));

    /// <summary>The suppliers.</summary>
    internal static RecordListDefinition Suppliers() => new RecordListDefinition<ShopParty>("Suppliers", Texts.Get("Label.Fournisseurs"), () => ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock))
        .Button("Add", Texts.Get("Label.Ajouter"), ListTools.AddGlyph, "#12A4E0", w => EditSupplier(w, null))
        .RowButton("Delete", Texts.Get("Label.Supprimer"), ListTools.RemoveGlyph, "#12A4E0", Remove)
        .RowButton("Edit", Texts.Get("Label.Modifier"), ListTools.EditGlyph, "#2C7BB6", EditSupplier, true)
        .RowButton("Account", Texts.Get("Label.Situation"), ListTools.MoneyGlyph, ListTools.Green, (w, s) => ListTools.Open(w, AccountLists.Statement(s, false)))
        .Sort(Texts.Get("Label.ClasserPar"), Texts.Get("Label.OrdreAlphabetiqueVille"), 0, (o, all) => o == 0 ? all.OrderBy(s => s.Name) : all.OrderBy(s => s.City))
        .Column(Texts.Get("Label.Code"), 70, s => s.Code)
        .Column(Texts.Get("Label.Fournisseur"), 280, s => s.Name)
        .Column(Texts.Get("Label.Tel"), 140, s => s.Phone)
        .Column(Texts.Get("Label.Adresse"), 220, s => s.Address)
        .Column(Texts.Get("Label.Villes"), 140, s => s.City)
        .Amount(Texts.Get("Label.Dette"), 120, s => s.Balance, s => s.Balance > 0 ? ListTools.Red : null)
        .Total(Texts.Get("Label.NombreDeFournisseurs"), all => all.Count.ToString(CultureInfo.InvariantCulture));

    /// <summary>What a client bought, less what was brought back.</summary>
    internal static decimal Turnover(ShopParty client) =>
        ShopBook.DocumentsOf(client).Where(d => !d.Cancelled).Sum(d => d.Kind == TradeKind.Sale ? d.Net : d.Kind == TradeKind.CustomerReturn ? -d.Net : 0m);

    /// <summary>The next free code: "CL" or "FR" and three figures.</summary>
    internal static string NextCode(string prefix, IEnumerable<ShopParty> parties) => NextCode(prefix, new HashSet<string>(parties.Select(p => p.Code)));

    /// <summary>The next free code.</summary>
    /// <param name="prefix">Its first letters.</param>
    /// <param name="used">Every code in use.</param>
    internal static string NextCode(string prefix, ICollection<string> used)
    {
        var next = 1;
        while (used.Contains(prefix + next.ToString("000", CultureInfo.InvariantCulture)))
        {
            next++;
        }

        return prefix + next.ToString("000", CultureInfo.InvariantCulture);
    }

    private static async void EditClient(Window owner, ShopParty client)
    {
        var c = client?.Copy() ?? new ShopParty(string.Empty, 0m) { Code = NextCode("CL", ShopParty.Clients) };
        var none = Texts.Get("Label.Aucun");
        var suppliers = new[] { none }.Concat(ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock).Select(s => s.Name)).ToList();
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.FicheClient"),
            new[]
            {
                FormField.Text("Name", Texts.Get("Label.Nom"), c.Name).Required().Wide(),
                FormField.Text("Code", Texts.Get("Label.Code"), c.Code).Required(),
                FormField.OpenChoice("Category", Texts.Get("Label.Categorie"), Texts.Get("Label.PublicGrossisteRevendeur").Split('|'), c.Category),
                FormField.Text("Activity", Texts.Get("Label.Activite"), c.Activity),
                FormField.Text("Address", Texts.Get("Label.Adresse"), c.Address),
                FormField.Text("City", Texts.Get("Label.Ville"), c.City),
                FormField.Text("Phone", Texts.Get("Label.Tel"), c.Phone),
                FormField.Text("Mobile", Texts.Get("Label.Mobile"), c.Mobile),
                FormField.Text("Email", Texts.Get("Label.EMail"), c.Email),
                FormField.Radio("Regime", Texts.Get("Label.RegimeFiscal"), Texts.Get("Label.ForfaitaireReel"), c.IsFlatRate ? 0 : 1),
                FormField.Heading(Texts.Get("Label.CoordonneesFiscalesObligatoiresPourUneFacture")),
                FormField.Text("Register", "RC", c.TradeRegister),
                FormField.Text("Tax", "NIF", c.TaxNumber),
                FormField.Text("TaxArticle", "AI", c.TaxArticle),
                FormField.Text("Statistics", "NIS", c.StatisticsNumber),
                FormField.Heading(Texts.Get("Label.Compte")),
                FormField.Number("Limit", Texts.Get("Label.PlafondDeCredit0SansLimite"), c.CreditLimit),
                FormField.Secret("CreditCode", Texts.Get(c.HasCreditCode ? "Client.CreditCodeChange" : "Client.CreditCode")),
                FormField.Radio("Side", Texts.Get("Label.SoldeInitial"), Texts.Get("Label.AvoirDuClientDetteDuClient"), c.OpeningBalance < 0 ? 1 : 0),
                FormField.Number("Opening", Texts.Get("Label.MontantDuSoldeInitial"), Math.Abs(c.OpeningBalance)),
                FormField.Choice("Partner", Texts.Get("Label.EstAussiLeFournisseurTROC"), suppliers, c.TradePartner?.Name ?? none),
            },
            3,
            860,
            640,
            v => Clash(client, v, ShopParty.Clients));
        if (values == null)
        {
            return;
        }

        c.Category = values.Text("Category");
        c.Activity = values.Text("Activity");
        c.TradeRegister = values.Text("Register");
        c.TaxNumber = values.Text("Tax");
        c.TaxArticle = values.Text("TaxArticle");
        c.StatisticsNumber = values.Text("Statistics");
        c.IsFlatRate = values.Option("Regime") == 0;
        c.CreditLimit = values.Number("Limit");
        c.TradePartner = ShopParty.Suppliers.FirstOrDefault(s => s.Name == values.Text("Partner"));
        Fill(c, values, values.Option("Side") == 0 ? 1 : -1);
        var code = values.Text("CreditCode");
        await ShopDesk.RunAsync(owner, () => code.Length == 0 ? ShopDesk.SaveAsync(false, c) : ShopDesk.SaveWithCodeAsync(c, code == NoCode ? string.Empty : code));
    }

    private static async void EditSupplier(Window owner, ShopParty supplier)
    {
        var s = supplier?.Copy() ?? new ShopParty(string.Empty, 0m) { Code = NextCode("FR", ShopParty.Suppliers) };
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.FicheFournisseur"),
            new[]
            {
                FormField.Text("Name", Texts.Get("Label.Fournisseur"), s.Name).Required().Wide(),
                FormField.Text("Code", Texts.Get("Label.Code"), s.Code).Required(),
                FormField.Text("Address", Texts.Get("Label.Adresse"), s.Address).Required(),
                FormField.Text("City", Texts.Get("Label.Ville"), s.City).Required(),
                FormField.Text("Phone", Texts.Get("Label.Tel"), s.Phone),
                FormField.Text("Mobile", Texts.Get("Label.Mobile"), s.Mobile),
                FormField.Text("Email", Texts.Get("Label.EMail"), s.Email),
                FormField.Text("Bank", Texts.Get("Label.Banque"), s.Bank),
                FormField.Text("Register", "RC", s.TradeRegister),
                FormField.Text("Tax", "NIF", s.TaxNumber),
                FormField.Number("Opening", Texts.Get("Label.DetteAuDepart"), s.OpeningBalance),
            },
            2,
            700,
            540,
            v => Clash(supplier, v, ShopParty.Suppliers));
        if (values == null)
        {
            return;
        }

        s.Bank = values.Text("Bank");
        s.TradeRegister = values.Text("Register");
        s.TaxNumber = values.Text("Tax");
        Fill(s, values, 1);
        await ShopDesk.RunAsync(owner, () => ShopDesk.SaveAsync(true, s));
    }

    /// <summary>Copies the fields both forms have; a changed opening balance moves the balance of today by the same amount.</summary>
    private static void Fill(ShopParty party, FormValues values, int sign)
    {
        party.Name = values.Text("Name");
        party.Code = values.Text("Code");
        party.Address = values.Text("Address");
        party.City = values.Text("City");
        party.Phone = values.Text("Phone");
        party.Mobile = values.Text("Mobile");
        party.Email = values.Text("Email");
        party.OpeningBalance = sign * values.Number("Opening");
    }

    private static string Clash(ShopParty party, FormValues values, IEnumerable<ShopParty> all) =>
        all.Any(p => p != party && p.Name == values.Text("Name")) ? Texts.Get("Label.CeNomExisteDeja")
        : all.Any(p => p != party && p.Code == values.Text("Code")) ? Texts.Get("Label.CeCodeEstDejaUtilise")
        : null;

    private static async void Remove(Window owner, ShopParty party)
    {
        if (party.Balance != 0 || ShopBook.DocumentsOf(party).Any() || ShopBook.MoneyOf(party).Any())
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.CetteFicheAUnSoldeOuDesOperationsElleNePeutPasEt"));
        }
        else if (ScreenCatalog.Ask(owner, Texts.Format("Label.SupprimerLaFicheP0", party.Name), yesIsDefault: false, warning: true))
        {
            await ShopDesk.RunAsync(owner, () => ShopDesk.RemoveAsync(party));
        }
    }
}
