using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>An invoice: one delivery note, or several of the same client put together.</summary>
internal sealed class SalesInvoice
{
    /// <summary>Creates the invoice from its delivery notes.</summary>
    public SalesInvoice(IEnumerable<TradeDocument> notes)
    {
        Notes = notes.ToList();
        Party = ShopBook.BuyerOf(Number) ?? Notes[0].Party;
    }

    /// <summary>The identifier.</summary>
    public string Id => ShopBook.InvoiceIdOf(Number);

    /// <summary>The delivery notes.</summary>
    public IReadOnlyList<TradeDocument> Notes { get; }

    /// <summary>The number.</summary>
    public string Number => Notes[0].InvoiceNumber;

    /// <summary>When it was made out.</summary>
    public DateTime Date => Notes[0].InvoiceDate ?? Notes[0].Date;

    /// <summary>The client, with the name, address and tax numbers the invoice was made out with.</summary>
    public ShopParty Party { get; }

    /// <summary>The numbers of the delivery notes.</summary>
    public string NoteNumbers => string.Join(", ", Notes.Select(n => n.Number));

    /// <summary>The total without tax.</summary>
    public decimal Net => Notes.Sum(n => n.Net);

    /// <summary>The VAT.</summary>
    public decimal Vat => Notes.Sum(n => n.Vat);

    /// <summary>The stamp duty.</summary>
    public decimal Stamp => Notes.Sum(n => n.Stamp);

    /// <summary>The total with tax and stamp duty.</summary>
    public decimal Gross => Notes.Sum(n => n.Gross);

    /// <summary>What was paid, at once and later.</summary>
    public decimal Paid => Notes.Sum(ShopBook.PaidOn);

    /// <summary>What is still to pay.</summary>
    public decimal Left => Notes.Sum(ShopBook.LeftOn);

    /// <summary>True once cancelled.</summary>
    public bool Cancelled => Notes.All(n => n.Cancelled);

    /// <summary>Every invoice, oldest first.</summary>
    internal static IReadOnlyList<SalesInvoice> All() =>
        ShopBook.Of(TradeKind.Sale).Where(d => d.InvoiceNumber != null).GroupBy(d => d.InvoiceNumber).Select(g => new SalesInvoice(g)).OrderBy(i => i.Number, StringComparer.Ordinal).ToList();
}
