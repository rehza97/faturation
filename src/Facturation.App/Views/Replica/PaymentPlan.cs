using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica;

/// <summary>One unpaid note in the payment window.</summary>
internal sealed class PayableNote
{
    /// <summary>Describes a note.</summary>
    /// <param name="document">The note or purchase.</param>
    /// <param name="alreadyIn">The part the payment being corrected already pays on it.</param>
    public PayableNote(TradeDocument document, decimal alreadyIn = 0m)
    {
        Document = document;
        Left = ShopBook.LeftOn(document) + alreadyIn;
        IsChosen = alreadyIn > 0;
    }

    /// <summary>The note or purchase.</summary>
    public TradeDocument Document { get; }

    /// <summary>What is still to pay on it.</summary>
    public decimal Left { get; }

    /// <summary>True when the payment is for this note.</summary>
    public bool IsChosen { get; set; }

    /// <summary>The number.</summary>
    public string Number => Document.Number;

    /// <summary>The day.</summary>
    public string DateText => ScreenDates.Day(Document.Date);

    /// <summary>The invoice, when there is one.</summary>
    public string InvoiceNumber => Document.InvoiceNumber;

    /// <summary>Who delivered it.</summary>
    public string Carrier => Document.Carrier;

    /// <summary>The total.</summary>
    public string TotalText => ScreenAmounts.Format(Document.Gross);

    /// <summary>What was paid before.</summary>
    public string PaidText => ScreenAmounts.Format(Document.Gross - Left);

    /// <summary>What is still to pay.</summary>
    public string LeftText => ScreenAmounts.Format(Left);
}

/// <summary>Shares a payment out over the notes it is for.</summary>
internal static class PaymentPlan
{
    /// <summary>Pays the notes one after the other, oldest first. The last one gets what remains, so it may be paid in part.</summary>
    /// <param name="notes">The chosen notes.</param>
    /// <param name="amount">The payment; it must not be more than what is left on the notes.</param>
    internal static IReadOnlyDictionary<TradeDocument, decimal> Share(IEnumerable<PayableNote> notes, decimal amount)
    {
        var parts = new Dictionary<TradeDocument, decimal>();
        foreach (var note in notes.OrderBy(n => n.Document.Date))
        {
            var part = Math.Min(note.Left, amount);
            if (part > 0)
            {
                parts.Add(note.Document, part);
                amount -= part;
            }
        }

        return parts;
    }

    /// <summary>The notes of a client, or the purchases from a supplier, that are not fully paid, oldest first, and those the corrected payment is for.</summary>
    internal static List<PayableNote> NotesOf(ShopParty party, bool isClient, MoneyEntry corrected)
    {
        var before = corrected == null ? new Dictionary<TradeDocument, decimal>() : ShopBook.NotesPaidBy(corrected);
        return ShopBook.DocumentsOf(party)
            .Where(d => !d.Cancelled && d.Kind == (isClient ? TradeKind.Sale : TradeKind.Purchase))
            .Select(d => new PayableNote(d, before.TryGetValue(d, out var part) ? part : 0m))
            .Where(n => n.Left > 0).OrderBy(n => n.Document.Date).ToList();
    }
}
