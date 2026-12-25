using System;
using System.Collections.Generic;
using System.Windows;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>The paper sizes.</summary>
internal enum PaperKind
{
    /// <summary>A4.</summary>
    A4,

    /// <summary>A5.</summary>
    A5,

    /// <summary>An 80 mm till roll.</summary>
    Ticket,
}

/// <summary>A column of a printed table.</summary>
internal sealed class PrintColumn
{
    /// <summary>Creates a column.</summary>
    public PrintColumn(string header, double share, HorizontalAlignment align = HorizontalAlignment.Left, bool isOnTicket = true)
    {
        IsOnTicket = isOnTicket;
        Header = header;
        Share = share;
        Align = align;
    }

    /// <summary>The title.</summary>
    public string Header { get; }

    /// <summary>True when the narrow till ticket shows it too.</summary>
    public bool IsOnTicket { get; }

    /// <summary>The share of the width.</summary>
    public double Share { get; }

    /// <summary>Where the text stands.</summary>
    public HorizontalAlignment Align { get; }
}

/// <summary>A line of totals.</summary>
internal sealed class PrintFigure
{
    /// <summary>Creates a line.</summary>
    public PrintFigure(string caption, string value, bool isStrong = false)
    {
        Caption = caption;
        Value = value;
        IsStrong = isStrong;
    }

    /// <summary>The words.</summary>
    public string Caption { get; }

    /// <summary>The figure.</summary>
    public string Value { get; }

    /// <summary>True for a figure that must stand out.</summary>
    public bool IsStrong { get; }
}

/// <summary>What a printed document says, without any layout. <see cref="DocumentPages"/> lays it out for each paper size.</summary>
internal sealed class PrintModel
{
    /// <summary>The title, for example "Bon de livraison".</summary>
    public string Title { get; set; }

    /// <summary>The line under the title: the number, or the period of a list.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>The document it refers to, or empty.</summary>
    public string Concerning { get; set; } = string.Empty;

    /// <summary>When it was made.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>True to print the shop's tax numbers.</summary>
    public bool ShowsShopTaxNumbers { get; set; }

    /// <summary>True to print the shop's name, logo and address at the top.</summary>
    public bool ShowsShop { get; set; } = ShopSettings.IsOn("WithHeader");

    /// <summary>The client or supplier: label and value.</summary>
    public IReadOnlyList<PrintFigure> Party { get; set; } = Array.Empty<PrintFigure>();

    /// <summary>The columns of the table.</summary>
    public IReadOnlyList<PrintColumn> Columns { get; set; } = Array.Empty<PrintColumn>();

    /// <summary>The lines of the table.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; set; } = Array.Empty<IReadOnlyList<string>>();

    /// <summary>The totals.</summary>
    public IReadOnlyList<PrintFigure> Figures { get; set; } = Array.Empty<PrintFigure>();

    /// <summary>Sentences under the totals, for example the amount in words.</summary>
    public IReadOnlyList<string> Notes { get; set; } = Array.Empty<string>();

    /// <summary>The places to sign.</summary>
    public IReadOnlyList<string> Signatures { get; set; } = Array.Empty<string>();

    /// <summary>What it says on a till roll, or null when the usual layout is made narrow instead.</summary>
    public TicketContent Ticket { get; set; }

    /// <summary>The paper proposed first.</summary>
    public PaperKind Paper { get; set; } = ShopSettings.Is("PaperSize", 1) ? PaperKind.A5 : PaperKind.A4;
}
