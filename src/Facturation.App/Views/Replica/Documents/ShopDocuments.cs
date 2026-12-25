using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Turns the shop's records into printable documents.</summary>
internal static class ShopDocuments
{
    /// <summary>The usual document of a sale, return, purchase, order or quote.</summary>
    internal static PrintModel For(TradeDocument document) => document.Kind switch
    {
        TradeKind.CustomerReturn => CustomerReturn(document),
        TradeKind.Purchase => Receipt(document),
        TradeKind.SupplierReturn => SupplierReturn(document, true),
        TradeKind.Order or TradeKind.Quote => Intent(document),
        _ => DeliveryNote(document),
    };

    /// <summary>A delivery note. The settings say whether it shows prices, the client's balance, the tax numbers, its number and the technical notes.</summary>
    internal static PrintModel DeliveryNote(TradeDocument sale)
    {
        var withPrices = !ShopSettings.IsOn("NoteQuantities");
        var withTaxNumbers = ShopSettings.IsOn("NoteTaxDetails");
        return new PrintModel
        {
            Title = ShopSettings.Text("NoteTitle"),
            Number = ShopSettings.IsOn("WithNoteNumber") ? Texts.Format("Label.NP0", sale.Number) : string.Empty,
            Date = sale.Date,
            ShowsShopTaxNumbers = withTaxNumbers,
            Party = PartyOf(sale.Party, Texts.Get("Label.Client"), withTaxNumbers),
            Columns = LineColumns(sale.IsTaxIncluded ? Texts.Get("Label.PrixUTTC") : Texts.Get("Label.PrixU"), true, withPrices),
            Rows = LineRows(sale.Lines, true, false, withPrices, ShopSettings.IsOn("NoteTechnical")),
            Figures = withPrices ? SaleFigures(sale, true, true) : new List<PrintFigure>(),
            Notes = NotesOf(sale),
            Signatures = new[] { Texts.Get("Label.LeClient"), Texts.Get("Label.LeVendeur") },
        };
    }

    /// <summary>The slip the client hands over to take the goods: quantities only.</summary>
    internal static PrintModel RemovalNote(TradeDocument sale) => new()
    {
        Title = Texts.Get("Doc.RemovalNote"),
        Number = Texts.Format("Label.NP0", sale.Number),
        Date = sale.Date,
        Party = PartyOf(sale.Party, Texts.Get("Label.Client")),
        Columns = LineColumns(string.Empty, true, false),
        Rows = LineRows(sale.Lines, true, false, false),
        Notes = NotesOf(sale),
        Signatures = new[] { Texts.Get("Label.LeClient"), Texts.Get("Label.LeMagasinier") },
    };

    /// <summary>A till ticket. VAT and stamp duty stand on their own lines only when the settings ask for it.</summary>
    internal static PrintModel Ticket(TradeDocument sale) => new()
    {
        Title = Texts.Get("Label.TicketDeCaisse"),
        Number = Texts.Format("Label.NP0", sale.Number),
        Date = sale.Date,
        Party = PartyOf(sale.Party, Texts.Get("Label.Client")),
        Columns = LineColumns(Texts.Get("Label.PrixU"), true),
        Rows = LineRows(sale.Lines, true, false),
        Figures = SaleFigures(sale, ShopSettings.IsOn("TicketVat"), ShopSettings.IsOn("TicketStamp")),
        Notes = NotesOf(sale),
        Paper = PaperKind.Ticket,
    };

    private static List<PrintFigure> SaleFigures(TradeDocument sale, bool withVat, bool withStamp)
    {
        var figures = Totals(sale, withVat, withStamp);
        var showsBalance = sale.Party != ShopParty.Anonymous && ShopSettings.IsOn("PrintDebts");
        if (showsBalance)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.AncienSoldeDuClient"), Dinars(sale.BalanceBefore)));
        }

        figures.Add(new PrintFigure(Texts.Get("Label.Verse"), Dinars(sale.Paid)));
        if (showsBalance)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.NouveauSoldeDuClient"), Dinars(sale.BalanceBefore + sale.Paid - sale.Gross), true));
        }

        return figures;
    }

    private static string[] NotesOf(TradeDocument sale) => new[]
    {
        CountOf(sale.Lines),
        ShopSettings.IsOn("ShowSeller") ? Texts.Format("Doc.Seller", sale.User) : string.Empty,
        sale.DueDate == null ? string.Empty : Texts.Format("Label.EcheanceP0", ScreenDates.Day(sale.DueDate)),
        sale.Carrier.Length == 0 ? string.Empty : Texts.Format("Label.LivreurP0", sale.Carrier),
        sale.Remark,
        sale.Cancelled ? Texts.Get("Label.DOCUMENTANNULE") : string.Empty,
    };

    /// <summary>"Chèque, n° 123, BANQUE 2" for a payment that goes through a bank; only the mode for cash.</summary>
    private static string ModeOf(TradeDocument sale) =>
        string.Join(", ", new[] { sale.Mode, sale.PieceNumber.Length == 0 ? string.Empty : Texts.Format("Label.NP0", sale.PieceNumber), sale.PartyBank }.Where(t => t.Length > 0));

    /// <summary>An invoice with VAT, stamp duty and the amount in words.</summary>
    internal static PrintModel Invoice(SalesInvoice invoice)
    {
        var figures = new List<PrintFigure> { new(Texts.Get("Label.TotalHT"), Dinars(invoice.Net + invoice.Notes.Sum(n => n.Discount))) };
        if (invoice.Notes.Sum(n => n.Discount) > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.Remise"), Dinars(invoice.Notes.Sum(n => n.Discount))));
        }

        figures.Add(new PrintFigure(Texts.Get("Label.TVA"), Dinars(invoice.Vat)));
        figures.Add(new PrintFigure(Texts.Get("Label.DroitDeTimbre"), Dinars(invoice.Stamp)));
        figures.Add(new PrintFigure(Texts.Get("Label.TotalTTC"), Dinars(invoice.Gross), true));
        return new PrintModel
        {
            Title = Texts.Get("Label.Facture"),
            Number = Texts.Format("Label.NP0", invoice.Number),
            Concerning = Texts.Format("Label.BonDeLivraisonP0", invoice.NoteNumbers),
            Date = invoice.Date,
            ShowsShopTaxNumbers = true,
            Party = PartyOf(invoice.Party, Texts.Get("Label.Client"), withTaxNumbers: true),
            Columns = LineColumns(invoice.Notes[0].IsTaxIncluded ? Texts.Get("Label.PrixUTTC") : Texts.Get("Label.PrixUHT"), false),
            Rows = LineRows(invoice.Notes.SelectMany(n => n.Lines).ToList(), false, false),
            Figures = figures,
            Notes = new[]
            {
                Texts.Format("Label.ArreteeLaPresenteFactureALaSommeDeP0", AmountInWords.Write(invoice.Gross)),
                Texts.Format("Label.ModeDeReglementP0", ModeOf(invoice.Notes[0])),
                ShopSettings.Text("ShopAccount").Length == 0 ? string.Empty : Texts.Format("Doc.ShopAccount", ShopSettings.Text("ShopAccount")),
                invoice.Cancelled ? Texts.Get("Label.FACTUREANNULEE") : string.Empty,
            },
            Signatures = new[] { Texts.Get("Label.CachetEtSignature") },
        };
    }

    /// <summary>A slip for goods sent back to a supplier, at purchase or at sale prices.</summary>
    internal static PrintModel SupplierReturn(TradeDocument back, bool withCost)
    {
        var total = back.Lines.Sum(l => l.Quantity * (withCost ? l.Cost : l.Price));
        return new PrintModel
        {
            Title = Texts.Get("Label.BonDeRetourFournisseur"),
            Number = Texts.Format("Label.NP0", back.Number),
            Concerning = Texts.Format("Label.ConcerneLeBonP0", back.SourceNumber),
            Date = back.Date,
            Party = PartyOf(back.Party, Texts.Get("Label.Fournisseur")),
            Columns = LineColumns(withCost ? Texts.Get("Label.PrixDAchat") : Texts.Get("Label.PrixDeVente"), false),
            Rows = LineRows(back.Lines, false, withCost),
            Figures = new[] { new PrintFigure(Texts.Get("Label.Total"), Dinars(total), true) },
            Notes = new[] { back.Refunded ? Texts.Get("Label.RembourseEnEspeces") : Texts.Get("Label.ADeduireDeLaDette"), back.Remark },
            Signatures = new[] { Texts.Get("Label.LeFournisseur"), Texts.Get("Label.LeMagasinier") },
        };
    }

    /// <summary>The voucher of a later payment.</summary>
    internal static PrintModel Voucher(MoneyEntry payment)
    {
        var isClient = payment.Kind == MoneyKind.ClientPayment;
        return new PrintModel
        {
            Title = Texts.Get("Label.BonDeVersement"),
            Number = Texts.Format("Label.NP0", payment.Number),
            Date = payment.Date,
            Party = PartyOf(payment.Party, isClient ? Texts.Get("Label.RecuDe") : Texts.Get("Label.PayeA")),
            Figures = !ShopSettings.IsOn("VoucherBalance") ? new[] { new PrintFigure(Texts.Get("Label.Versement"), Dinars(System.Math.Abs(payment.Amount)), true) } : new[]
            {
                new PrintFigure(isClient ? Texts.Get("Label.AncienSoldeDuClient") : Texts.Get("Label.AncienneDette"), Dinars(payment.BalanceBefore)),
                new PrintFigure(Texts.Get("Label.Versement"), Dinars(System.Math.Abs(payment.Amount)), true),
                new PrintFigure(isClient ? Texts.Get("Label.NouveauSoldeDuClient") : Texts.Get("Label.NouvelleDette"), Dinars(payment.BalanceBefore + payment.Amount)),
            },
            Notes = new[]
            {
                Texts.Format("Label.LaSommeDeP0", AmountInWords.Write(System.Math.Abs(payment.Amount))),
                Texts.Format("Label.ModeDeReglementP0", payment.Mode),
                payment.Remark,
            },
            Signatures = new[] { isClient ? Texts.Get("Label.LeClient") : Texts.Get("Label.LeFournisseur"), Texts.Get("Label.LeCaissier") },
            Paper = PaperKind.A5,
        };
    }

    /// <summary>The slip of a general expense.</summary>
    internal static PrintModel Expense(ExpenseRecord expense) => new()
    {
        Title = Texts.Get("Label.BonDeFrais"),
        Number = Texts.Format("Label.NP0", expense.Number),
        Date = expense.Date,
        Party = new[] { new PrintFigure(Texts.Get("Label.PayeA"), expense.Recipient, true), new PrintFigure(Texts.Get("Label.Type"), expense.Type) },
        Figures = new[] { new PrintFigure(Texts.Get("Label.Montant"), Dinars(expense.Amount), true) },
        Notes = new[]
        {
            Texts.Format("Label.LaSommeDeP0", AmountInWords.Write(expense.Amount)),
            Texts.Format("Label.ModeDeReglementP0", expense.Mode),
            expense.Remark,
        },
        Signatures = new[] { Texts.Get("Label.LeBeneficiaire"), Texts.Get("Label.LeCaissier") },
        Paper = PaperKind.A5,
    };

    /// <summary>An amount as the documents write it.</summary>
    internal static string Dinars(decimal amount) => ScreenAmounts.WithSymbol(amount);

    private static PrintModel CustomerReturn(TradeDocument back) => new()
    {
        Title = Texts.Get("Label.BonDeRetour"),
        Number = Texts.Format("Label.NP0", back.Number),
        Concerning = back.SourceNumber == null ? string.Empty : Texts.Format("Label.ConcerneLeBonP0", back.SourceNumber),
        Date = back.Date,
        Party = PartyOf(back.Party, Texts.Get("Label.Client")),
        Columns = LineColumns(Texts.Get("Label.PrixU"), false),
        Rows = LineRows(back.Lines, false, false),
        Figures = new[] { new PrintFigure(Texts.Get("Label.TotalDuRetour"), Dinars(back.Gross), true) },
        Notes = new[] { back.Refunded ? Texts.Get("Label.RembourseEnEspeces") : Texts.Get("Label.PorteAuCompteDuClient"), back.Remark },
        Signatures = new[] { Texts.Get("Label.LeClient"), Texts.Get("Label.LeVendeur") },
    };

    private static PrintModel Receipt(TradeDocument purchase)
    {
        var figures = Totals(purchase);
        figures.Add(new PrintFigure(Texts.Get("Label.Verse"), Dinars(purchase.Paid)));
        figures.Add(new PrintFigure(Texts.Get("Label.ResteSurCeBon"), Dinars(purchase.Unpaid)));
        return new PrintModel
        {
            Title = Texts.Get("Label.BonDeReception"),
            Number = Texts.Format("Label.NP0", purchase.Number),
            Concerning = string.IsNullOrEmpty(purchase.InvoiceNumber) ? string.Empty : Texts.Format("Label.FactureDuFournisseurP0", purchase.InvoiceNumber),
            Date = purchase.Date,
            Party = PartyOf(purchase.Party, Texts.Get("Label.Fournisseur")),
            Columns = LineColumns(Texts.Get("Label.PrixDAchat"), false),
            Rows = LineRows(purchase.Lines, false, true),
            Figures = figures,
            Notes = new[] { CountOf(purchase.Lines), purchase.Remark },
            Signatures = new[] { Texts.Get("Label.LeFournisseur"), Texts.Get("Label.LeMagasinier") },
        };
    }

    private static PrintModel Intent(TradeDocument document)
    {
        var isOrder = document.Kind == TradeKind.Order;
        return new PrintModel
        {
            Title = isOrder ? Texts.Get("Label.BonDeCommande") : Texts.Get("Label.FactureProforma"),
            Number = Texts.Format("Label.NP0", document.Number),
            Date = document.Date,
            ShowsShopTaxNumbers = !isOrder,
            Party = PartyOf(document.Party, isOrder ? Texts.Get("Label.Fournisseur") : Texts.Get("Label.Client"), withTaxNumbers: !isOrder),
            Columns = LineColumns(Texts.Get("Label.PrixUHT"), false),
            Rows = LineRows(document.Lines, false, isOrder),
            Figures = Totals(document),
            Notes = new[] { isOrder ? string.Empty : Texts.Format("Label.ArreteeLaPresenteProformaALaSommeDeP0", AmountInWords.Write(document.Gross)), document.Remark },
            Signatures = new[] { Texts.Get("Label.CachetEtSignature") },
        };
    }

    private static List<PrintFigure> Totals(TradeDocument document, bool withVat = true, bool withStamp = true)
    {
        var figures = new List<PrintFigure>();
        if (document.Discount > 0 || (withVat && document.Vat > 0) || (withStamp && document.Stamp > 0))
        {
            figures.Add(new PrintFigure(Texts.Get("Label.TotalHT"), Dinars(document.Net + document.Discount)));
        }

        if (document.Discount > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.Remise"), Dinars(document.Discount)));
        }

        if (withVat && document.Vat > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.TVA"), Dinars(document.Vat)));
        }

        if (withStamp && document.Stamp > 0)
        {
            figures.Add(new PrintFigure(Texts.Get("Label.DroitDeTimbre"), Dinars(document.Stamp)));
        }

        figures.Add(new PrintFigure(Texts.Get("Label.TotalAPayer"), Dinars(document.Gross), true));
        return figures;
    }

    private static IReadOnlyList<PrintFigure> PartyOf(ShopParty party, string caption, bool withTaxNumbers = false)
    {
        var lines = new List<PrintFigure>
        {
            new(caption, party.Name, true),
            new(Texts.Get("Label.Adresse"), string.Join(", ", new[] { party.Address, party.City }.Where(t => t.Length > 0))),
            new(Texts.Get("Label.Tel"), party.Phone),
        };
        if (withTaxNumbers)
        {
            lines.Add(new PrintFigure("RC", party.TradeRegister));
            lines.Add(new PrintFigure("NIF", party.TaxNumber));
            lines.Add(new PrintFigure("AI", party.TaxArticle));
            lines.Add(new PrintFigure("NIS", party.StatisticsNumber));
        }

        return lines;
    }

    private static IReadOnlyList<PrintColumn> LineColumns(string priceHeader, bool showsDelivered, bool withPrices = true)
    {
        var columns = new List<PrintColumn>
        {
            new(Texts.Get("Label.N"), 34, HorizontalAlignment.Center, false),
            new(Texts.Get("Label.Ref"), 80, HorizontalAlignment.Left, false),
            new(Texts.Get("Label.Designation"), 250),
            new(Texts.Get("Label.Qte"), 54, HorizontalAlignment.Center),
            new(Texts.Get("Label.Unite"), 48, HorizontalAlignment.Center, false),
        };
        if (withPrices)
        {
            columns.Add(new PrintColumn(priceHeader, 100, HorizontalAlignment.Right));
            columns.Add(new PrintColumn(Texts.Get("Label.Total"), 110, HorizontalAlignment.Right));
        }

        if (showsDelivered)
        {
            columns.Insert(3, new PrintColumn(Texts.Get("Label.Livre"), 48, HorizontalAlignment.Center, false));
        }

        return columns;
    }

    private static IReadOnlyList<IReadOnlyList<string>> LineRows(IReadOnlyList<TradeLine> lines, bool showsDelivered, bool atCost, bool withPrices = true, bool withTechnicalNotes = false) => lines.Select((line, i) =>
    {
        var price = atCost ? line.Cost : line.Price;
        var row = new List<string>
        {
            (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            line.Article.Reference,
            withTechnicalNotes && line.Article.Notes.Length > 0 ? line.Name + "\n" + line.Article.Notes : line.Name,
            ScreenAmounts.Quantity(line.Quantity),
            line.Article.Unit,
        };
        if (withPrices)
        {
            row.Add(ScreenAmounts.Format(price));
            row.Add(ScreenAmounts.Format(price * line.Quantity));
        }

        if (showsDelivered)
        {
            row.Insert(3, line.Delivered ? Texts.Get("Label.Oui") : Texts.Get("Label.Non"));
        }

        return (IReadOnlyList<string>)row;
    }).ToList();

    private static string CountOf(IReadOnlyList<TradeLine> lines) =>
        Texts.Format("Label.ArticlesP0PiecesP1EtabliParP2", lines.Count, ScreenAmounts.Quantity(lines.Sum(l => l.Quantity)));
}
