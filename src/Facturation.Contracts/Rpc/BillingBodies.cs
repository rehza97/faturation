using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>One line of an <c>IssueInvoice</c> command. The service reads the tax rate from the catalogue; the screen only says what it showed.</summary>
public sealed class IssueInvoiceLine
{
    /// <summary>The product being sold.</summary>
    public string ItemId { get; set; }

    /// <summary>The quantity times 1000 (2,5 is 2500).</summary>
    public long QuantityScaled { get; set; }

    /// <summary>The tax-inclusive unit price in centimes the screen showed. If the catalogue price is different the sale is refused (<c>price_changed</c>).</summary>
    public long UnitPriceMinor { get; set; }
}

/// <summary>One payment of an <c>IssueInvoice</c> command.</summary>
public sealed class IssueInvoicePayment
{
    /// <summary>"Cash", "Card" or "Bank".</summary>
    public string Method { get; set; }

    /// <summary>The amount in centimes.</summary>
    public long AmountMinor { get; set; }
}

/// <summary>The content of the <c>IssueInvoice</c> command: the whole sale in one message, so it either happens completely or not at all.</summary>
public sealed class IssueInvoicePayload
{
    /// <summary>The named customer, or null for an anonymous sale (which must be paid in full).</summary>
    public string CustomerId { get; set; }

    /// <summary>What is sold.</summary>
    public List<IssueInvoiceLine> Lines { get; set; } = new();

    /// <summary>What was paid now. Anything not paid is owed by the named customer.</summary>
    public List<IssueInvoicePayment> Payments { get; set; } = new();
}

/// <summary>The content of the <c>OpenCashSession</c> command.</summary>
public sealed class OpenCashSessionPayload
{
    /// <summary>The money put in the drawer to start, in centimes (may be zero).</summary>
    public long FloatMinor { get; set; }
}

/// <summary>An invoice in a list: enough to find it, not its lines.</summary>
public sealed class InvoiceSummary
{
    /// <summary>Identifier.</summary>
    public string Id { get; set; }

    /// <summary>The number as printed, for example "2026-000123".</summary>
    public string Number { get; set; }

    /// <summary>The shop's local date, "yyyy-MM-dd".</summary>
    public string Date { get; set; }

    /// <summary>The customer's name when issued, or null for an anonymous sale.</summary>
    public string BuyerName { get; set; }

    /// <summary>The customer's code when issued, or null.</summary>
    public string BuyerCode { get; set; }

    /// <summary>The total, tax included, in centimes.</summary>
    public long TotalMinor { get; set; }

    /// <summary>How much has been paid, in centimes.</summary>
    public long PaidMinor { get; set; }
}

/// <summary>The answer to <c>ListInvoices</c>: one page, newest first.</summary>
public sealed class InvoicesInfo
{
    /// <summary>The invoices on this page.</summary>
    public List<InvoiceSummary> Invoices { get; set; } = new();

    /// <summary>How many invoices match in all.</summary>
    public int Total { get; set; }

    /// <summary>Where this page starts.</summary>
    public int Offset { get; set; }
}

/// <summary>One line of an invoice as it was sold.</summary>
public sealed class InvoiceLineInfo
{
    /// <summary>The product's name when sold.</summary>
    public string Label { get; set; }

    /// <summary>The product's SKU when sold, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The quantity times 1000.</summary>
    public long QuantityScaled { get; set; }

    /// <summary>The tax-inclusive unit price in centimes.</summary>
    public long UnitPriceMinor { get; set; }

    /// <summary>The tax rate times 100.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>The line total, tax included.</summary>
    public long TotalMinor { get; set; }
}

/// <summary>The answer to <c>GetInvoice</c>: one invoice with its lines.</summary>
public sealed class InvoiceDetail
{
    /// <summary>The header, as in the list.</summary>
    public InvoiceSummary Invoice { get; set; }

    /// <summary>The shop's legal name when issued.</summary>
    public string SellerName { get; set; }

    /// <summary>The total before tax.</summary>
    public long SubtotalMinor { get; set; }

    /// <summary>The tax contained in the total.</summary>
    public long TaxMinor { get; set; }

    /// <summary>The lines.</summary>
    public List<InvoiceLineInfo> Lines { get; set; } = new();
}

/// <summary>The answer to <c>GetCashSession</c>: the open drawer session, or <see cref="IsOpen"/> false.</summary>
public sealed class CashSessionInfo
{
    /// <summary>True when a session is open.</summary>
    public bool IsOpen { get; set; }

    /// <summary>The session identifier when open.</summary>
    public string Id { get; set; }

    /// <summary>When it was opened (ISO 8601).</summary>
    public string OpenedAt { get; set; }

    /// <summary>The opening float in centimes.</summary>
    public long OpeningFloatMinor { get; set; }

    /// <summary>The cash received during the session in centimes (without the float).</summary>
    public long CashReceivedMinor { get; set; }
}

/// <summary>The body of <c>GetInvoice</c>.</summary>
public sealed class GetInvoiceQuery
{
    /// <summary>The invoice identifier.</summary>
    public string Id { get; set; }
}

/// <summary>The body of <c>GetCustomerBalance</c>.</summary>
public sealed class GetCustomerBalanceQuery
{
    /// <summary>The customer identifier.</summary>
    public string Id { get; set; }
}

/// <summary>The answer to <c>GetCustomerBalance</c>.</summary>
public sealed class CustomerBalanceInfo
{
    /// <summary>What the customer owes the shop in centimes (negative: the shop owes the customer).</summary>
    public long BalanceMinor { get; set; }
}

/// <summary>The answer to <c>PreviewInvoice</c>: what the sale would come to, worked out by the service so the screen never does its own tax maths.</summary>
public sealed class InvoicePreview
{
    /// <summary>The total, tax included, in centimes.</summary>
    public long TotalMinor { get; set; }

    /// <summary>The tax contained in the total, in centimes.</summary>
    public long TaxMinor { get; set; }

    /// <summary>The total of each requested line, in the same order.</summary>
    public List<long> LineTotalsMinor { get; set; } = new();
}
