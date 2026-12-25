using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>The kinds of documents the shop makes.</summary>
internal enum TradeKind
{
    /// <summary>A sale: delivery note, and invoice when it has an invoice number.</summary>
    Sale,

    /// <summary>Goods a client brings back.</summary>
    CustomerReturn,

    /// <summary>Goods received from a supplier.</summary>
    Purchase,

    /// <summary>Goods sent back to a supplier.</summary>
    SupplierReturn,

    /// <summary>An order to a supplier.</summary>
    Order,

    /// <summary>A quote for a client.</summary>
    Quote,
}

/// <summary>One line of a document. The quantity is always above zero; the kind of document says which way the goods go.</summary>
internal sealed class TradeLine
{
    /// <summary>Creates a line.</summary>
    public TradeLine(ShopArticle article, decimal quantity, decimal price, decimal cost, bool delivered = true)
    {
        Article = article;
        Quantity = quantity;
        Price = price;
        Cost = cost;
        Delivered = delivered;
        Name = article.Name;
        VatRate = article.VatRate;
    }

    /// <summary>The identifier; null until it is saved.</summary>
    public string Id { get; set; }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; }

    /// <summary>The name of the article when the document was made.</summary>
    public string Name { get; set; }

    /// <summary>The VAT rate in percent when the document was made.</summary>
    public decimal VatRate { get; set; }

    /// <summary>The quantity.</summary>
    public decimal Quantity { get; }

    /// <summary>The sale price of one unit.</summary>
    public decimal Price { get; }

    /// <summary>The purchase price of one unit at that moment.</summary>
    public decimal Cost { get; }

    /// <summary>True when the goods left the shop.</summary>
    public bool Delivered { get; set; }

    /// <summary>The document the line belongs to.</summary>
    public TradeDocument Document { get; set; }
}

/// <summary>A sale, return, purchase, order or quote. A new one is filled in by a screen and sent; a saved one comes back from the service with its number.</summary>
internal sealed class TradeDocument
{
    /// <summary>Creates a document.</summary>
    public TradeDocument(TradeKind kind, string number, ShopParty party, IEnumerable<TradeLine> lines)
    {
        Kind = kind;
        Number = number;
        Party = party;
        SetLines(lines);
    }

    /// <summary>The identifier; null until it is saved.</summary>
    public string Id { get; set; }

    /// <summary>The kind.</summary>
    public TradeKind Kind { get; }

    /// <summary>The number.</summary>
    public string Number { get; set; }

    /// <summary>The client or supplier.</summary>
    public ShopParty Party { get; set; }

    /// <summary>The lines.</summary>
    public IReadOnlyList<TradeLine> Lines { get; private set; }

    /// <summary>When it was made.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>Who recorded it.</summary>
    public string User { get; set; } = ShopBook.User;

    /// <summary>The invoice number, or null when there is only a note.</summary>
    public string InvoiceNumber { get; set; }

    /// <summary>When the invoice was made out.</summary>
    public DateTime? InvoiceDate { get; set; }

    /// <summary>The amount taken off the total.</summary>
    public decimal Discount { get; set; }

    /// <summary>The VAT added.</summary>
    public decimal Vat { get; set; }

    /// <summary>True when the prices already hold the VAT: it is then part of the total instead of added to it.</summary>
    public bool IsTaxIncluded { get; set; }

    /// <summary>The stamp duty added.</summary>
    public decimal Stamp { get; set; }

    /// <summary>The amount paid at once.</summary>
    public decimal Paid { get; set; }

    /// <summary>How it was paid.</summary>
    public string Mode { get; set; } = "Espèce";

    /// <summary>The client's bank, for a cheque or a transfer.</summary>
    public string PartyBank { get; set; } = string.Empty;

    /// <summary>The number of the cheque, transfer or deposit slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The shop's account the money goes to or comes from, or null for cash.</summary>
    public BankAccount Account { get; set; }

    /// <summary>The party's balance just before.</summary>
    public decimal BalanceBefore { get; set; }

    /// <summary>The day the unpaid part is due, or null.</summary>
    public DateTime? DueDate { get; set; }

    /// <summary>True for a return settled in cash instead of on the account.</summary>
    public bool Refunded { get; set; }

    /// <summary>The old note a return comes from, or null.</summary>
    public string SourceNumber { get; set; }

    /// <summary>Who delivers the goods.</summary>
    public string Carrier { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>True once cancelled.</summary>
    public bool Cancelled { get; set; }

    /// <summary>The sum of the lines: at purchase prices for what comes from or goes to a supplier, at sale prices otherwise.</summary>
    public decimal LinesTotal => Lines.Sum(AmountOf);

    /// <summary>The line totals with the VAT rate of each article.</summary>
    public IEnumerable<TaxedAmount> TaxedLines => Lines.Select(l => new TaxedAmount(AmountOf(l), l.VatRate));

    /// <summary>The total without tax.</summary>
    public decimal Net => LinesTotal - Discount - (IsTaxIncluded ? Vat : 0m);

    /// <summary>The part of the total without tax that belongs to one line, after the discount on the whole document.</summary>
    public decimal NetOf(TradeLine line) => LinesTotal == 0 ? 0m : decimal.Round(Net * AmountOf(line) / LinesTotal, 2, MidpointRounding.AwayFromZero);

    /// <summary>The total with tax and stamp duty.</summary>
    public decimal Gross => Net + Vat + Stamp;

    /// <summary>What is left to pay on this document.</summary>
    public decimal Unpaid => Math.Max(0m, Gross - Paid);

    /// <summary>What the sold goods earned.</summary>
    public decimal Profit => Net - Lines.Sum(l => l.Quantity * l.Cost);

    /// <summary>True when the other side is a supplier.</summary>
    public bool IsWithSupplier => Kind is TradeKind.Purchase or TradeKind.SupplierReturn or TradeKind.Order;

    /// <summary>Puts other lines in the document (an order or a quote that was changed).</summary>
    public void SetLines(IEnumerable<TradeLine> lines)
    {
        Lines = lines.ToList();
        foreach (var line in Lines)
        {
            line.Document = this;
        }
    }

    private decimal AmountOf(TradeLine line) => ShopTaxes.Line(line.Quantity, IsWithSupplier ? line.Cost : line.Price);
}
