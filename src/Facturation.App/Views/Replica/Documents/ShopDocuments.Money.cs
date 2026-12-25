using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Credit notes, and the papers of the accounts and the till.</summary>
internal static partial class ShopDocuments
{
    /// <summary>The credit note of a return: the invoice it corrects, the goods and the amounts taken back.</summary>
    internal static PrintModel CreditNote(TradeDocument back) => new()
    {
        Title = Texts.Get("Credit2.Title"),
        Number = Texts.Format("Label.NP0", back.InvoiceNumber),
        Concerning = Texts.Format("Credit2.Concerning", ShopBook.InvoiceCorrectedBy(back.InvoiceNumber), back.Number),
        Date = back.InvoiceDate ?? back.Date,
        ShowsShopTaxNumbers = true,
        Party = PartyOf(ShopBook.BuyerOf(back.InvoiceNumber) ?? back.Party, Texts.Get("Label.Client"), withTaxNumbers: true),
        Columns = LineColumns(Texts.Get(back.IsTaxIncluded ? "Label.PrixUTTC" : "Label.PrixUHT"), false),
        Rows = LineRows(back.Lines, false, false),
        Figures = ReturnFigures(back),
        Notes = new[]
        {
            Texts.Format("Credit2.InWords", AmountInWords.Write(back.Gross)),
            Texts.Get(back.Refunded ? "Label.RembourseEnEspeces" : "Label.PorteAuCompteDuClient"),
            back.Remark,
            back.Cancelled ? Texts.Get("Credit2.CancelledStamp") : string.Empty,
        },
        Signatures = new[] { Texts.Get("Label.CachetEtSignature") },
    };

    /// <summary>The account of a client or a supplier on one page: what was bought, paid and is left.</summary>
    internal static PrintModel Account(ShopParty party, bool isClient)
    {
        var lines = ShopBook.Statement(party, isClient);
        return new PrintModel
        {
            Title = Texts.Get("Debt2.AccountTitle"),
            Party = PartyOf(party, Texts.Get(isClient ? "Label.Client" : "Label.Fournisseur")),
            Figures = new[]
            {
                new PrintFigure(Texts.Get("Label.SoldeInitial"), Dinars(party.OpeningBalance)),
                new PrintFigure(Texts.Get(isClient ? "Label.TotalDesVentes" : "Label.TotalDesAchats"), Dinars(lines.Sum(l => l.Charge))),
                new PrintFigure(Texts.Get("Label.TotalVersements"), Dinars(lines.Sum(l => l.Payment))),
                new PrintFigure(Texts.Get("Label.SoldeActuel"), Dinars(party.Balance), true),
            },
            Paper = PaperKind.A5,
        };
    }

    /// <summary>The slip of money put in the safe or taken out.</summary>
    internal static PrintModel SafeSlip(MoneyEntry movement) => new()
    {
        Title = MoneyLists.NameOf(movement.Kind),
        Date = movement.Date,
        Figures = new[] { new PrintFigure(Texts.Get("Label.Montant"), Dinars(Math.Abs(movement.Amount)), true) },
        Notes = new[]
        {
            Texts.Format("Label.LaSommeDeP0", AmountInWords.Write(Math.Abs(movement.Amount))),
            ShopBook.Bank.FirstOrDefault(b => b.Source == movement) is { } line ? Texts.Format("Till2.BankOfSlip", line.Account) : string.Empty,
            movement.Name,
        },
        Signatures = new[] { Texts.Get("Label.LeCaissier"), Texts.Get("Label.LeResponsable") },
        Paper = PaperKind.A5,
    };

    /// <summary>The slip of a closed till.</summary>
    internal static PrintModel Closing(TillClosing closing) => new()
    {
        Title = Texts.Get("Till2.ClosingTitle"),
        Number = closing.User,
        Concerning = Texts.Format("Till2.DayOfSlip", ScreenDates.Day(closing.Day)),
        Date = closing.ClosedAt,
        Figures = new[]
        {
            new PrintFigure(Texts.Get("Till2.Float"), Dinars(closing.Float)),
            new PrintFigure(Texts.Get("Till2.CashOfDay"), Dinars(closing.Cash)),
            new PrintFigure(Texts.Get("Till2.Expected"), Dinars(closing.Expected), true),
            new PrintFigure(Texts.Get("Till2.Counted"), Dinars(closing.Counted), true),
            new PrintFigure(Texts.Get("Till2.Gap"), Dinars(closing.Gap), true),
        },
        Notes = new[] { Texts.Format("Till2.CountedBy", closing.ClosedBy, ScreenDates.Day(closing.ClosedAt), ScreenDates.Hour(closing.ClosedAt)), closing.Remark },
        Signatures = new[] { Texts.Get("Label.LeCaissier"), Texts.Get("Label.LeResponsable") },
        Paper = PaperKind.A5,
    };

    /// <summary>The money of a period, added up by what it was for.</summary>
    internal static PrintModel TillSummary(ScreenPeriod period)
    {
        var money = ShopBook.Money.Where(m => period.Contains(m.Date)).ToList();
        var total = new TillDay(DateTime.Today, money);
        var figures = Enum.GetValues(typeof(MoneyKind)).Cast<MoneyKind>().Select(k => new PrintFigure(MoneyLists.NameOf(k), Dinars(total.Of(k)))).ToList();
        figures.Add(new PrintFigure(Texts.Get("Till2.CashPart"), Dinars(total.Cash), true));
        figures.Add(new PrintFigure(Texts.Get("Till2.Balance"), Dinars(total.Balance), true));
        return new PrintModel
        {
            Title = Texts.Get("Label.RecapitulatifDeCaisse"),
            Number = period.Text,
            Figures = figures,
            Signatures = new[] { Texts.Get("Label.LeCaissier"), Texts.Get("Label.LeResponsable") },
            Paper = PaperKind.A5,
        };
    }

    /// <summary>The profit of a period, with the debts and the stock as they were on its last day.</summary>
    internal static PrintModel ProfitSummary(ScreenPeriod period)
    {
        var lines = ProfitLine.All().Where(p => period.Contains(p.Date)).ToList();
        var turnover = lines.Sum(p => p.Turnover);
        PrintFigure Part(string caption, decimal amount, bool isStrong = false) => new(Texts.Get(caption), $"{Dinars(amount)}  ({Percent(amount, turnover)})", isStrong);
        var day = period.LastDay < DateTime.Today ? period.LastDay : DateTime.Today;
        var clients = ShopParty.Clients.Where(c => c != ShopParty.Anonymous).Select(c => ShopBook.BalanceAt(c, true, day));
        var suppliers = ShopParty.Suppliers.Where(s => s != ShopParty.OpeningStock).Select(s => ShopBook.BalanceAt(s, false, day));
        return new PrintModel
        {
            Title = Texts.Get("Till2.ProfitSummary"),
            Number = period.Text,
            Figures = new List<PrintFigure>
            {
                new(Texts.Get("Label.CAHT"), Dinars(turnover), true),
                Part("Label.CoutDAchat", lines.Sum(p => p.Cost)),
                Part("Label.Frais", lines.Sum(p => p.Expense)),
                Part("Label.Benefice", lines.Sum(p => p.Profit), true),
                new(Texts.Format("Till2.DebtsAt", ScreenDates.Day(day)), Dinars(clients.Sum(b => Math.Max(0m, -b)))),
                new(Texts.Format("Till2.OwedAt", ScreenDates.Day(day)), Dinars(suppliers.Sum(b => Math.Max(0m, b)))),
                new(Texts.Format("Till2.StockAt", ScreenDates.Day(day)), Dinars(StockLevel.ValueAt(day))),
            },
            Paper = PaperKind.A5,
        };
    }

    /// <summary>A part of an amount in percent.</summary>
    internal static string Percent(decimal part, decimal whole) => whole == 0 ? "0 %" : ScreenAmounts.Quantity(decimal.Round(part * 100m / whole, 2)) + " %";

    private static List<PrintFigure> ReturnFigures(TradeDocument back)
    {
        var figures = new List<PrintFigure>();
        if (back.Discount > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.Remise"), Dinars(back.Discount)));
        }

        if (back.Vat > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.TotalHT"), Dinars(back.Net)));
            figures.Add(new PrintFigure(Texts.Get("Label.TVA"), Dinars(back.Vat)));
        }

        figures.Add(new PrintFigure(Texts.Get("Label.TotalDuRetour"), Dinars(back.Gross), true));
        return figures;
    }
}
