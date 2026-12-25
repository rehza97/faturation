using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Facturation.App.Views.Replica.Lists;

/// <summary>One line of a list as it is drawn: the record behind it and its cells.</summary>
internal sealed class RecordRow
{
    /// <summary>Draws a record.</summary>
    public RecordRow(object record, IEnumerable<RecordColumn> columns)
    {
        Record = record;
        Cells = columns.Select(c => new RecordCell(c.Text(record), c.Ink?.Invoke(record), c.Back?.Invoke(record))).ToList();
    }

    /// <summary>The record.</summary>
    public object Record { get; }

    /// <summary>The cells, in the order of the columns.</summary>
    public IReadOnlyList<RecordCell> Cells { get; }

    /// <summary>The texts of the line, read by screen readers and UI tests.</summary>
    public override string ToString() => string.Join(" | ", Cells.Select(c => c.Text));
}

/// <summary>One cell: its text and its colours.</summary>
internal sealed class RecordCell
{
    private static readonly Dictionary<string, Brush> Brushes = new();

    /// <summary>Creates a cell; a colour left out means the usual one.</summary>
    public RecordCell(string text, string ink, string back)
    {
        Text = text;
        Ink = Brush(ink ?? "#101419");
        Back = Brush(back ?? "#00FFFFFF");
    }

    /// <summary>The text.</summary>
    public string Text { get; }

    /// <summary>The colour of the text.</summary>
    public Brush Ink { get; }

    /// <summary>The colour behind the text.</summary>
    public Brush Back { get; }

    /// <summary>The brush for a colour such as "#FF0000"; each is made once.</summary>
    internal static Brush Brush(string colour)
    {
        if (!Brushes.TryGetValue(colour, out var brush))
        {
            brush = (Brush)new BrushConverter().ConvertFromString(colour);
            brush.Freeze();
            Brushes[colour] = brush;
        }

        return brush;
    }
}
