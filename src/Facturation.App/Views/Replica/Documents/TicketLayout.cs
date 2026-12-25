using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>
/// Draws a till ticket the way shops print it on an 80 mm roll: the shop in the middle, thin broken lines between the parts, each article on two
/// lines, the total large, then the payment, a closing word and the barcode. Only black: a thermal printer has no grey.
/// </summary>
internal static class TicketLayout
{
    /// <summary>The narrowest bar. It is three dots of a usual thermal printer (203 dots to the inch).</summary>
    private const double Bar = 1.5;

    /// <summary>The parts from top to bottom. A long ticket may be cut between any two of them.</summary>
    /// <param name="model">The document; it has a ticket.</param>
    /// <param name="width">The width that can be printed on.</param>
    internal static IEnumerable<FrameworkElement> Parts(PrintModel model, double width)
    {
        var ticket = model.Ticket;
        if (model.ShowsShop)
        {
            yield return Shop(ticket);
        }

        yield return Text(model.Title, 14, true, TextAlignment.Center, 6);
        if (ticket.Mark.Length > 0)
        {
            yield return Text(ticket.Mark, 13, true, TextAlignment.Center);
        }

        yield return Rule();
        foreach (var detail in ticket.Details)
        {
            yield return Pair(detail.Caption, detail.Value, 11.5, false);
        }

        yield return Rule();
        foreach (var item in ticket.Items)
        {
            yield return new StackPanel { Margin = new Thickness(0, 0, 0, 4), Children = { Text(item.Name, 12, true), Pair("   " + item.Detail, item.Amount, 12, false) } };
        }

        if (ticket.Totals.Count > 1)
        {
            yield return Rule(); // the total alone brings its own line
        }

        foreach (var total in ticket.Totals)
        {
            yield return total.IsStrong ? Total(total) : Pair(total.Caption, total.Value, 12, false);
        }

        foreach (var payment in ticket.Payments)
        {
            yield return Pair(payment.Caption, payment.Value, 12, payment.IsStrong);
        }

        yield return Rule();
        foreach (var note in model.Notes.Where(n => n.Length > 0))
        {
            yield return Text(note, 11.5);
        }

        if (ticket.Message.Length > 0)
        {
            yield return Text(ticket.Message, 12.5, true, TextAlignment.Center, 8);
        }

        if (Code128.CanWrite(ticket.Barcode) && Code128.Widths(ticket.Barcode).Sum() * Bar <= width)
        {
            yield return new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { Barcode(ticket.Barcode), Text(ticket.Barcode, 11, false, TextAlignment.Center) } };
        }
    }

    private static FrameworkElement Shop(TicketContent ticket)
    {
        var shop = new StackPanel();
        if (Forms.PictureInput.Read(ShopSettings.Text("ShopLogo")) is { } logo)
        {
            shop.Children.Add(new Image { Source = logo, MaxHeight = 70, MaxWidth = 180, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 4) });
        }

        shop.Children.Add(Text(ShopSettings.Text("ShopName"), 19, true, TextAlignment.Center));
        foreach (var line in new[] { ShopSettings.Text("ShopActivity"), ShopSettings.Text("ShopAddress"), ShopSettings.Text("ShopCity"), ticket.TaxNumbers }.Where(l => l.Length > 0))
        {
            shop.Children.Add(Text(line, 11, false, TextAlignment.Center));
        }

        return shop;
    }

    /// <summary>The amount to pay between two strong lines, so it is found at a glance.</summary>
    private static FrameworkElement Total(PrintFigure total) => new Border
    {
        BorderBrush = Brushes.Black,
        BorderThickness = new Thickness(0, 1.5, 0, 1.5),
        Padding = new Thickness(0, 3, 0, 4),
        Margin = new Thickness(0, 4, 0, 5),
        Child = Pair(Texts.Get("Ticket.Total"), total.Value, 19, true),
    };

    private static FrameworkElement Pair(string caption, string value, double size, bool bold)
    {
        var amount = Text(value, size, bold, TextAlignment.Right);
        amount.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(amount, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 0.5, 0, 0.5), Children = { amount, Text(caption, size, bold) } };
    }

    private static TextBlock Text(string text, double size, bool bold = false, TextAlignment align = TextAlignment.Left, double above = 0) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = Brushes.Black,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = align,
        Margin = new Thickness(0, above, 0, 0),
    };

    private static FrameworkElement Rule() => new Line
    {
        X2 = 1,
        Stretch = Stretch.Fill,
        Stroke = Brushes.Black,
        StrokeThickness = 1,
        StrokeDashArray = new DoubleCollection { 4, 3 },
        Margin = new Thickness(0, 6, 0, 6),
    };

    private static FrameworkElement Barcode(string text)
    {
        var bars = new Canvas { Height = 44, HorizontalAlignment = HorizontalAlignment.Center };
        var (left, isBar) = (0.0, true);
        foreach (var width in Code128.Widths(text).Select(w => w * Bar))
        {
            if (isBar)
            {
                var bar = new Rectangle { Width = width, Height = bars.Height, Fill = Brushes.Black };
                Canvas.SetLeft(bar, left);
                bars.Children.Add(bar);
            }

            left += width;
            isBar = !isBar;
        }

        bars.Width = left;
        return bars;
    }
}
