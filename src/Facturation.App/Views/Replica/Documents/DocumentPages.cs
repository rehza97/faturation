using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>
/// Lays a document out on pages. The heading stands on the first page, the table goes on over as many pages as needed with its titles repeated,
/// and the totals follow the last line. A ticket is one long page. The layout is my own design.
/// </summary>
internal sealed class DocumentPages
{
    /// <summary>The empty border of a ticket.</summary>
    internal const double TicketMargin = 12;

    private static readonly Brush Accent = RecordBrush("#1F4E79");
    private static readonly Brush Pale = RecordBrush("#EAF0F7");
    private readonly PrintModel _model;
    private readonly PaperKind _paper;
    private readonly double _scale;
    private readonly Thickness _margin;
    private readonly double _height;

    private DocumentPages(PrintModel model, PaperKind paper, double longestTicket)
    {
        _height = paper == PaperKind.Ticket ? longestTicket : SizeOf(paper).Height;
        _model = model;
        _paper = paper;
        _scale = paper == PaperKind.A4 ? 1.0 : 0.82;
        _margin = paper == PaperKind.Ticket ? new Thickness(TicketMargin) : new Thickness(48 * _scale, 40 * _scale, 48 * _scale, 34 * _scale);
    }

    private double InnerWidth => SizeOf(_paper).Width - _margin.Left - _margin.Right;

    /// <summary>The page size in WPF units (1/96 inch). The height of a ticket depends on its content.</summary>
    internal static Size SizeOf(PaperKind paper) => paper switch
    {
        PaperKind.A4 => new Size(793.7, 1122.5),
        PaperKind.A5 => new Size(559.4, 793.7),
        _ => new Size(302.4, double.PositiveInfinity),
    };

    /// <summary>Builds new page elements, each already measured. They are built again for every use because an element can stand in one place only.</summary>
    /// <param name="model">The document.</param>
    /// <param name="paper">The paper.</param>
    /// <param name="longestTicket">The longest piece of roll the printer takes; a longer ticket goes on, between two lines, on a next piece.</param>
    internal static IReadOnlyList<FrameworkElement> Build(PrintModel model, PaperKind paper, double longestTicket = double.PositiveInfinity) =>
        new DocumentPages(model, paper, longestTicket).Build();

    private static Brush RecordBrush(string colour) => Lists.RecordCell.Brush(colour);

    private IReadOnlyList<FrameworkElement> Build()
    {
        var pages = new List<StackPanel>();
        var page = new StackPanel();
        var room = _height - _margin.Top - _margin.Bottom - 22;
        var left = room;

        void Add(FrameworkElement block, bool isRow = false)
        {
            block.Measure(new Size(InnerWidth, double.PositiveInfinity));
            var height = block.DesiredSize.Height;
            if (height > left && page.Children.Count > 0)
            {
                pages.Add(page);
                page = new StackPanel();
                left = room;
                if (isRow)
                {
                    Add(TableHeader());
                }
            }

            page.Children.Add(block);
            left -= height;
        }

        if (_paper == PaperKind.Ticket && _model.Ticket != null)
        {
            foreach (var part in TicketLayout.Parts(_model, InnerWidth))
            {
                Add(part);
            }

            pages.Add(page);
            return pages.Select((content, i) => Finish(content, i + 1, pages.Count)).ToList();
        }

        Add(Heading());
        if (_model.Columns.Count > 0)
        {
            Add(TableHeader());
            for (var i = 0; i < _model.Rows.Count; i++)
            {
                Add(TableRow(_model.Rows[i], false, i % 2 == 1), isRow: true);
            }
        }

        Add(Closing());
        pages.Add(page);
        return pages.Select((content, i) => Finish(content, i + 1, pages.Count)).ToList();
    }

    private FrameworkElement Finish(StackPanel content, int number, int count)
    {
        var sheet = new Grid { Background = Brushes.White, Width = SizeOf(_paper).Width };
        content.Margin = _margin;
        sheet.Children.Add(content);
        if (_paper != PaperKind.Ticket)
        {
            sheet.Height = SizeOf(_paper).Height;
            var foot = Line(Texts.Format("Print.Page", number, count), 9);
            foot.VerticalAlignment = VerticalAlignment.Bottom;
            foot.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Margin = new Thickness(0, 0, _margin.Right, 16);
            foot.Foreground = Brushes.Gray;
            sheet.Children.Add(foot);
        }

        sheet.Measure(SizeOf(_paper));
        sheet.Arrange(new Rect(sheet.DesiredSize));
        sheet.UpdateLayout();
        return sheet;
    }

    private TextBlock Line(string text, double size, bool bold = false, HorizontalAlignment align = HorizontalAlignment.Left) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size * _scale * (_paper == PaperKind.Ticket ? 1.1 : 1.0),
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = Brushes.Black,
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = align,
        TextAlignment = align == HorizontalAlignment.Right ? TextAlignment.Right : align == HorizontalAlignment.Center ? TextAlignment.Center : TextAlignment.Left,
    };

    private FrameworkElement Heading()
    {
        var isTicket = _paper == PaperKind.Ticket;
        var side = isTicket ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        var shop = new StackPanel();
        if (_model.ShowsShop)
        {
            AddShop(shop, isTicket, side);
        }

        if (_model.ShowsShopTaxNumbers)
        {
            shop.Children.Add(Line(
                $"RC : {ShopSettings.Text("ShopRegister")}   NIF : {ShopSettings.Text("ShopTaxNumber")}   AI : {ShopSettings.Text("ShopTaxArticle")}   NIS : {ShopSettings.Text("ShopStatistics")}", 10, false, side));
        }

        var title = new StackPanel { Margin = new Thickness(0, isTicket ? 8 : 0, 0, 0) };
        var titleSide = isTicket ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        var name = Line(_model.Title, isTicket ? 15 : 24, true, titleSide);
        name.Foreground = isTicket ? Brushes.Black : Accent;
        title.Children.Add(name);
        if (_model.Number.Length > 0)
        {
            title.Children.Add(Line(_model.Number, isTicket ? 13 : 16, false, titleSide));
        }

        if (_model.Concerning.Length > 0)
        {
            title.Children.Add(Line(_model.Concerning, 12, false, titleSide));
        }

        title.Children.Add(Line(Texts.Format("Label.P0LeP1P2", ShopSettings.Text("ShopCity"), ScreenDates.Day(_model.Date), ScreenDates.Hour(_model.Date)).TrimStart(',', ' '), 11, false, titleSide));

        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12 * _scale) };
        if (isTicket)
        {
            heading.Children.Add(shop);
            heading.Children.Add(title);
        }
        else
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() } };
            Grid.SetColumn(title, 1);
            row.Children.Add(shop);
            row.Children.Add(title);
            heading.Children.Add(row);
            heading.Children.Add(new Border { Height = 2, Background = Accent, Margin = new Thickness(0, 8, 0, 8) });
        }

        if (_model.Party.Count > 0)
        {
            heading.Children.Add(PartyBlock(isTicket));
        }

        return heading;
    }

    private void AddShop(StackPanel shop, bool isTicket, HorizontalAlignment side)
    {
        if (Forms.PictureInput.Read(ShopSettings.Text("ShopLogo")) is { } logo)
        {
            shop.Children.Add(new Image { Source = logo, MaxHeight = 70 * _scale, MaxWidth = 180 * _scale, Stretch = Stretch.Uniform, HorizontalAlignment = side, Margin = new Thickness(0, 0, 0, 4) });
        }

        shop.Children.Add(Line(ShopSettings.Text("ShopName"), isTicket ? 16 : 20, true, side));
        foreach (var name in new[] { "ShopActivity", "ShopAddress" }.Where(n => ShopSettings.Text(n).Length > 0))
        {
            shop.Children.Add(Line(ShopSettings.Text(name), 11, false, side));
        }
    }

    private FrameworkElement PartyBlock(bool isTicket)
    {
        var lines = new StackPanel();
        foreach (var line in _model.Party.Where(p => p.Value.Length > 0))
        {
            lines.Children.Add(Line(line.Caption + " : " + line.Value, line.IsStrong ? 13 : 11, line.IsStrong));
        }

        return isTicket
            ? new Border { Margin = new Thickness(0, 6, 0, 0), Child = lines }
            : new Border { Background = Pale, Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(4), Child = lines };
    }

    private FrameworkElement TableHeader() => TableRow(_model.Columns.Select(c => c.Header).ToList(), true, false);

    private FrameworkElement TableRow(IReadOnlyList<string> texts, bool isHeader, bool isShaded)
    {
        var row = new Grid();
        for (var i = 0; i < _model.Columns.Count; i++)
        {
            if (_paper == PaperKind.Ticket && !_model.Columns[i].IsOnTicket)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
                continue;
            }

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_model.Columns[i].Share, GridUnitType.Star) });
            var text = Line(texts[i], _model.Columns.Count > 9 ? 8.5 : 11, isHeader, _model.Columns[i].Align);
            text.Margin = new Thickness(4, 3, 4, 3);
            text.Foreground = isHeader && _paper != PaperKind.Ticket ? Brushes.White : Brushes.Black;
            Grid.SetColumn(text, i);
            row.Children.Add(text);
        }

        var back = _paper == PaperKind.Ticket ? Brushes.White : isHeader ? Accent : isShaded ? Pale : Brushes.White;
        return new Border { Background = back, BorderBrush = isHeader ? Brushes.Black : Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, isHeader && _paper == PaperKind.Ticket ? 1 : 0.5), Child = row };
    }

    private FrameworkElement Closing()
    {
        var closing = new StackPanel { Margin = new Thickness(0, 12 * _scale, 0, 0) };
        var figures = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Width = _paper == PaperKind.Ticket ? InnerWidth : InnerWidth * 0.52 };
        foreach (var figure in _model.Figures)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var value = Line(figure.Value, figure.IsStrong ? 16 : 12, figure.IsStrong, HorizontalAlignment.Right);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(Line(figure.Caption, figure.IsStrong ? 13 : 12, figure.IsStrong));
            figures.Children.Add(row);
        }

        closing.Children.Add(figures);
        foreach (var note in _model.Notes.Where(n => n.Length > 0))
        {
            var line = Line(note, 11);
            line.Margin = new Thickness(0, 8, 0, 0);
            closing.Children.Add(line);
        }

        if (_model.Signatures.Count > 0 && _paper != PaperKind.Ticket)
        {
            var row = new UniformSignatures(_model.Signatures.Select(s => Line(s, 12, true, HorizontalAlignment.Center)));
            row.Margin = new Thickness(0, 28 * _scale, 0, 60 * _scale);
            closing.Children.Add(row);
        }

        return closing;
    }

    /// <summary>The places to sign, side by side.</summary>
    private sealed class UniformSignatures : Grid
    {
        /// <summary>Creates the row.</summary>
        public UniformSignatures(IEnumerable<TextBlock> texts)
        {
            foreach (var text in texts)
            {
                ColumnDefinitions.Add(new ColumnDefinition());
                SetColumn(text, ColumnDefinitions.Count - 1);
                Children.Add(text);
            }
        }
    }
}
