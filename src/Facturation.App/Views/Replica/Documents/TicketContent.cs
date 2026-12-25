using System;
using System.Collections.Generic;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>One article on a ticket: its name on a line of its own, then quantity x price and the amount.</summary>
internal sealed class TicketItem
{
    /// <summary>Creates an item.</summary>
    public TicketItem(string name, string detail, string amount)
    {
        Name = name;
        Detail = detail;
        Amount = amount;
    }

    /// <summary>The name.</summary>
    public string Name { get; }

    /// <summary>"2 x 4 000.00".</summary>
    public string Detail { get; }

    /// <summary>The amount.</summary>
    public string Amount { get; }
}

/// <summary>What a till ticket says, in the order shops print it: where, when, what, how much, how it was paid, and a word at the end.</summary>
internal sealed class TicketContent
{
    /// <summary>The shop's tax numbers, or empty.</summary>
    public string TaxNumbers { get; set; } = string.Empty;

    /// <summary>The mark of a second print, or empty.</summary>
    public string Mark { get; set; } = string.Empty;

    /// <summary>The number, the moment, the seller and the client.</summary>
    public IReadOnlyList<PrintFigure> Details { get; set; } = Array.Empty<PrintFigure>();

    /// <summary>The articles.</summary>
    public IReadOnlyList<TicketItem> Items { get; set; } = Array.Empty<TicketItem>();

    /// <summary>The totals; the strong one stands out.</summary>
    public IReadOnlyList<PrintFigure> Totals { get; set; } = Array.Empty<PrintFigure>();

    /// <summary>What was received, given back, still owed.</summary>
    public IReadOnlyList<PrintFigure> Payments { get; set; } = Array.Empty<PrintFigure>();

    /// <summary>The last words, chosen in the settings.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The number as a barcode, or empty.</summary>
    public string Barcode { get; set; } = string.Empty;
}
