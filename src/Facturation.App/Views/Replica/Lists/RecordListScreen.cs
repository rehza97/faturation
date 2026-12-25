using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Shared;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Lists;

/// <summary>
/// Draws any list screen from its description: tabs, buttons, period, filters, search, table, figures, Excel and print.
/// The list refreshes by itself when the shop's data changes. Opened as a picker, a double-click or Enter chooses the line and closes the window.
/// </summary>
internal sealed class RecordListScreen : UserControl
{
    private readonly ListWindow _frame = new();
    private readonly ListView _table = new();
    private readonly TextBox _search = new();
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly bool _isPicker;
    private RecordListDefinition _list;
    private ScreenPeriod _period;
    private Button _periodButton;
    private IReadOnlyList<RecordRow> _rows = Array.Empty<RecordRow>();

    /// <summary>Creates the screen.</summary>
    /// <param name="lists">The lists; more than one gives tabs.</param>
    /// <param name="isPicker">True when another screen waits for a record.</param>
    public RecordListScreen(IReadOnlyList<RecordListDefinition> lists, bool isPicker = false)
    {
        _isPicker = isPicker;
        PrepareTable();
        BuildTabs(lists);
        Content = _frame;
        Show(lists[0]);
        Loaded += (_, _) =>
        {
            ShopBook.Changed += Refresh;
            _table.Focus();
        };
        Unloaded += (_, _) => ShopBook.Changed -= Refresh;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F10 || (e.Key == Key.System && e.SystemKey == Key.F10))
            {
                _search.Focus();
                e.Handled = true;
            }
        };
    }

    /// <summary>The record chosen, or null when the window was closed without choosing.</summary>
    public object Picked { get; private set; }

    private Window Host => Window.GetWindow(this);

    private object Selected => (_table.SelectedItem as RecordRow)?.Record;

    private void PrepareTable()
    {
        _table.SelectionMode = SelectionMode.Single;
        _table.FontSize = 13;
        _table.BorderThickness = new Thickness(0, 1, 0, 1);
        _table.ItemContainerStyle = (Style)Application.Current.FindResource("ListWindowRow");
        ScrollViewer.SetHorizontalScrollBarVisibility(_table, ScrollBarVisibility.Disabled);
        _table.SizeChanged += (_, _) => FitColumns();
        _table.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is FrameworkElement { DataContext: RecordRow })
            {
                RunDefault();
            }
        };
        _table.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                RunDefault();
            }
        };
        _search.Width = 150;
        _search.Height = 26;
        _search.MinHeight = 0;
        _search.FontSize = 13;
        _search.Padding = new Thickness(3, 0, 3, 0);
        _search.VerticalContentAlignment = VerticalAlignment.Center;
        _search.TextChanged += (_, _) => Refresh();
    }

    private void BuildTabs(IReadOnlyList<RecordListDefinition> lists)
    {
        if (lists.Count < 2)
        {
            return;
        }

        foreach (var list in lists)
        {
            var tab = new RadioButton
            {
                GroupName = "tabs",
                Content = new TextBlock { Text = list.Tab, FontSize = 14, Foreground = Brushes.Black },
                IsChecked = list == lists[0],
                Margin = new Thickness(0, 2, 18, 2),
            };
            AutomationProperties.SetAutomationId(tab, list.Key + ".Tab");
            tab.Checked += (_, _) => Show(list);
            _tabs.Children.Add(tab);
        }

        _frame.TopBar = _tabs;
    }

    private void Show(RecordListDefinition list)
    {
        _list = list;
        _period = new ScreenPeriod(list.HasPeriod ? list.Period : PeriodKind.All, DateTime.Today);
        _frame.Title = list.Title;
        _frame.TitleBackground = RecordCell.Brush(list.Band);
        _frame.Toolbar = BuildActions();
        _frame.Filters = BuildFilters();
        _frame.Trailing = BuildTrailing();
        AutomationProperties.SetAutomationId(_table, list.Key + ".List");
        AutomationProperties.SetAutomationId(_search, list.Key + ".Search");
        _search.Clear();
        BuildColumns();
        _frame.Content = _table;
        Refresh();
    }

    private StackPanel BuildActions()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var action in _list.Actions)
        {
            panel.Children.Add(ToolButton(action.Key, action.Caption, action.Glyph, action.Colour, () => Run(action)));
        }

        return panel;
    }

    private Button ToolButton(string key, string caption, string glyph, string colour, Action run)
    {
        var button = new Button { Style = (Style)Application.Current.FindResource("ToolButton"), Content = caption, Tag = glyph, Foreground = RecordCell.Brush(colour), Margin = new Thickness(0, 0, 4, 0) };
        AutomationProperties.SetAutomationId(button, _list.Key + "." + key);
        button.Click += (_, _) => run();
        return button;
    }

    private StackPanel BuildTrailing()
    {
        var close = ToolButton("Close", Texts.Get("Label.Fermer"), "\uE711", "#E5484D", () => _frame.RequestClose());
        var excel = ToolButton("Excel", Texts.Get("Label.Excel"), "\uE8A5", "#1D7A46", ExportToExcel);
        excel.Visibility = Access.May(RightsCatalog.Excel) ? Visibility.Visible : Visibility.Collapsed;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                excel,
                ToolButton("Print", Texts.Get("Label.Imprimer"), "\uE749", "#44546A", PrintList),
                close,
            },
        };
    }

    private WrapPanel BuildFilters()
    {
        var panel = new WrapPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var searchBlock = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
        if (_list.HasPeriod)
        {
            _periodButton = Forms.FormButtons.Create(Texts.Get("Label.Periode2"), _list.Key + ".Period", (_, _) => ChangePeriod(), 150);
            _periodButton.Height = 26;
            _periodButton.Margin = new Thickness(0, 0, 0, 4);
            searchBlock.Children.Add(_periodButton);
        }

        searchBlock.Children.Add(new TextBlock { Text = Texts.Get("Label.RechercherF10"), Style = (Style)Application.Current.FindResource("FilterCaption") });
        if (_search.Parent is Panel old)
        {
            old.Children.Remove(_search);
        }

        searchBlock.Children.Add(_search);
        panel.Children.Add(searchBlock);
        for (var i = 0; i < _list.Filters.Count; i++)
        {
            panel.Children.Add(BuildFilter(_list.Filters[i], i));
        }

        return panel;
    }

    private StackPanel BuildFilter(RecordFilter filter, int index)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
        block.Children.Add(new TextBlock { Text = filter.Caption, Style = (Style)Application.Current.FindResource("FilterCaption") });
        if (filter.IsList)
        {
            block.Children.Add(BuildNames(filter, index));
            return block;
        }

        for (var i = 0; i < filter.Options.Length; i++)
        {
            var option = i;
            var button = new RadioButton
            {
                GroupName = _list.Key + index,
                Content = new TextBlock { Text = filter.Options[i], FontSize = 13 },
                IsChecked = i == filter.Selected,
                Style = (Style)Application.Current.FindResource("FilterRadio"),
            };
            AutomationProperties.SetAutomationId(button, _list.Key + ".Filter" + index + "." + i);
            button.Checked += (_, _) =>
            {
                filter.Selected = option;
                Refresh();
            };
            block.Children.Add(button);
        }

        return block;
    }

    private ComboBox BuildNames(RecordFilter filter, int index)
    {
        var names = new ComboBox { ItemsSource = filter.Options, SelectedIndex = filter.Selected, Width = 130, Height = 26, MinHeight = 0, FontSize = 13, Padding = new Thickness(5, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(names, _list.Key + ".Filter" + index);
        names.SelectionChanged += (_, _) =>
        {
            filter.Selected = Math.Max(0, names.SelectedIndex);
            Refresh();
        };
        return names;
    }

    private void BuildColumns()
    {
        var header = new Style(typeof(GridViewColumnHeader), Application.Current.TryFindResource(typeof(GridViewColumnHeader)) as Style);
        header.Setters.Add(new Setter(BackgroundProperty, RecordCell.Brush("#CCCCFF")));
        header.Setters.Add(new Setter(FontSizeProperty, 12.0));
        header.Setters.Add(new Setter(PaddingProperty, new Thickness(2)));
        header.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
        var view = new GridView { ColumnHeaderContainerStyle = header };
        for (var i = 0; i < _list.Columns.Count; i++)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding($"Cells[{i}].Text"));
            text.SetBinding(TextBlock.ForegroundProperty, new Binding($"Cells[{i}].Ink"));
            text.SetValue(TextBlock.FontSizeProperty, 13.0);
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.NoWrap);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(HorizontalAlignmentProperty, _list.Columns[i].Align);
            text.SetValue(MarginProperty, new Thickness(3, 1, 3, 1));
            var cell = new FrameworkElementFactory(typeof(Border));
            cell.SetBinding(Border.BackgroundProperty, new Binding($"Cells[{i}].Back"));
            cell.SetValue(MarginProperty, new Thickness(-5, 0, -5, 0));
            cell.AppendChild(text);
            view.Columns.Add(new GridViewColumn { Header = _list.Columns[i].Header, CellTemplate = new DataTemplate { VisualTree = cell } });
        }

        _table.View = view;
        FitColumns();
    }

    /// <summary>Shares the width of the table between the columns, in proportion to their first widths.</summary>
    private void FitColumns()
    {
        if (_table.View is not GridView view || _table.ActualWidth < 100)
        {
            return;
        }

        var scale = (_table.ActualWidth - 30) / _list.Columns.Sum(c => c.Width);
        for (var i = 0; i < view.Columns.Count; i++)
        {
            view.Columns[i].Width = _list.Columns[i].Width * scale;
        }
    }

    private void Refresh()
    {
        if (_list == null)
        {
            return;
        }

        var selected = Selected;
        var records = _list.RecordsIn?.Invoke(_period) ?? _list.Records();
        if (_list.DateOf != null)
        {
            records = records.Where(r => _period.Contains(_list.DateOf(r)));
        }

        foreach (var filter in _list.Filters)
        {
            records = filter.Apply(filter.Selected, records);
        }

        var wanted = _search.Text.Trim();
        _rows = records.Select(r => new RecordRow(r, _list.Columns))
            .Where(r => wanted.Length == 0 || r.Cells.Any(c => c.Text.IndexOf(wanted, StringComparison.CurrentCultureIgnoreCase) >= 0))
            .ToList();
        _table.ItemsSource = _rows;
        _table.SelectedItem = _rows.FirstOrDefault(r => r.Record == selected) ?? _rows.FirstOrDefault();
        _frame.Period = _list.HasPeriod ? _period.Text : string.Empty;
        _frame.Footer = BuildFooter();
    }

    private StackPanel BuildFooter()
    {
        var footer = new StackPanel();
        if (_list.Legend.Count > 0)
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var (colour, meaning) in _list.Legend)
            {
                legend.Children.Add(new Border { Width = 14, Height = 14, Margin = new Thickness(14, 0, 5, 0), Background = RecordCell.Brush(colour) });
                legend.Children.Add(new TextBlock { Text = meaning, FontSize = 11 });
            }

            footer.Children.Add(legend);
        }

        var figures = new Grid { MinHeight = 40 };
        var records = _rows.Select(r => r.Record).ToList();
        for (var i = 0; i < _list.Totals.Count; i++)
        {
            var total = _list.Totals[i];
            var isLast = i == _list.Totals.Count - 1 && i > 0;
            figures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(total.IsMain ? 1.6 : 1, GridUnitType.Star) });
            var block = new StackPanel { HorizontalAlignment = isLast ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            block.Children.Add(new TextBlock { Text = total.Caption, FontSize = 12, HorizontalAlignment = block.HorizontalAlignment });
            var figure = new TextBlock { Text = total.Value(records), FontSize = total.IsMain ? 22 : 14, FontWeight = FontWeights.Bold, Foreground = RecordCell.Brush(total.Colour), TextWrapping = TextWrapping.NoWrap };
            AutomationProperties.SetAutomationId(figure, _list.Key + ".Total" + i);
            block.Children.Add(figure);
            Grid.SetColumn(block, i);
            figures.Children.Add(block);
        }

        footer.Children.Add(figures);
        return footer;
    }

    private void Run(RecordAction action)
    {
        var record = Selected;
        if (action.NeedsRecord && record == null)
        {
            ScreenCatalog.Notify(Host, Texts.Get("Label.SelectionnezDAbordUneLigne"));
            return;
        }

        action.Run(Host, record);
        Refresh();
    }

    private void RunDefault()
    {
        if (_isPicker)
        {
            Picked = Selected;
            Host?.Close();
            return;
        }

        var action = _list.Actions.FirstOrDefault(a => a.IsDefault);
        if (action != null && Selected != null)
        {
            Run(action);
        }
    }

    private void ChangePeriod()
    {
        _period = ScreenPeriod.Ask(Host, _period) ?? _period;
        Refresh();
    }

    private void ExportToExcel() =>
        SpreadsheetExport.Save(Host, _list.Title, _list.Columns.Select(c => c.Header).ToList(), _rows.Select(r => (IReadOnlyList<string>)r.Cells.Select(c => c.Text).ToList()).ToList());

    private void PrintList()
    {
        if (_list.PrintRecord != null && Selected is { } record)
        {
            var chosen = ChoiceDialog.Ask(Host, Texts.Get("Label.Imprimer"), Texts.Get("Print.Line"), Texts.Get("Label.Historique"));
            if (chosen == 0)
            {
                _list.PrintRecord(Host, record);
            }

            if (chosen != 1)
            {
                return;
            }
        }

        var records = _rows.Select(r => r.Record).ToList();
        DocumentPreview.Show(Host, new PrintModel
        {
            Title = _list.Title,
            Number = _frame.Period,
            Columns = _list.Columns.Select(c => new PrintColumn(c.Header, c.Width, c.Align)).ToList(),
            Rows = _rows.Select(r => (IReadOnlyList<string>)r.Cells.Select(c => c.Text).ToList()).ToList(),
            Figures = _list.Totals.Select(t => new PrintFigure(t.Caption, t.Value(records), t.IsMain)).ToList(),
        });
    }
}
