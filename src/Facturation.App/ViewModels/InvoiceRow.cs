using Facturation.App.Resources;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Formatting;

namespace Facturation.App.ViewModels;

/// <summary>One line of the invoice list, with everything already turned into the text shown on screen.</summary>
public sealed class InvoiceRow
{
    /// <summary>Creates a row from the service's answer.</summary>
    public InvoiceRow(InvoiceSummary invoice)
    {
        Invoice = invoice;
        TotalText = DinarFormatter.Format(invoice.TotalMinor);
        var owed = invoice.TotalMinor - invoice.PaidMinor;
        StatusText = Texts.Get(owed <= 0 ? "Invoices.Paid" : invoice.PaidMinor == 0 ? "Invoices.Unpaid" : "Invoices.Partial");
        OwedText = owed > 0 ? DinarFormatter.Format(owed) : string.Empty;
    }

    /// <summary>The service's data for this invoice.</summary>
    public InvoiceSummary Invoice { get; }

    /// <summary>The identifier.</summary>
    public string Id => Invoice.Id;

    /// <summary>The number, for example "2026-000123".</summary>
    public string Number => Invoice.Number;

    /// <summary>The date, "2026-12-23".</summary>
    public string Date => Invoice.Date;

    /// <summary>The customer's name, or "Client anonyme".</summary>
    public string Buyer => Invoice.BuyerName ?? Texts.Get("Sale.Anonymous");

    /// <summary>The total as "1 250,00 DA".</summary>
    public string TotalText { get; }

    /// <summary>"Payée", "Partielle" or "Non payée".</summary>
    public string StatusText { get; }

    /// <summary>What is still owed, or empty when paid.</summary>
    public string OwedText { get; }
}

/// <summary>One line of an open invoice, as shown in the detail panel.</summary>
public sealed class InvoiceLineRow
{
    /// <summary>Creates the row from the service's answer.</summary>
    public InvoiceLineRow(InvoiceLineInfo line)
    {
        Label = line.Label;
        QuantityText = InputParser.FormatQuantity(line.QuantityScaled);
        PriceText = DinarFormatter.Format(line.UnitPriceMinor);
        TaxText = Texts.Format("Products.TaxText", InputParser.FormatPercent(line.TaxRateScaled));
        TotalText = DinarFormatter.Format(line.TotalMinor);
    }

    /// <summary>The product name when sold.</summary>
    public string Label { get; }

    /// <summary>The quantity.</summary>
    public string QuantityText { get; }

    /// <summary>The unit price.</summary>
    public string PriceText { get; }

    /// <summary>The tax rate.</summary>
    public string TaxText { get; }

    /// <summary>The line total.</summary>
    public string TotalText { get; }
}
