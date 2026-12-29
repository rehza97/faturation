using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Lists;

/// <summary>One column of a list: its title, its share of the width, and how a record is shown in it.</summary>
internal sealed class RecordColumn
{
    /// <summary>The title.</summary>
    public string Header { get; set; }

    /// <summary>The width in pixels at the window's first size; the columns grow together.</summary>
    public double Width { get; set; }

    /// <summary>The text of a record.</summary>
    public Func<object, string> Text { get; set; }

    /// <summary>Where the text stands.</summary>
    public HorizontalAlignment Align { get; set; }

    /// <summary>The colour of the text, or null for the usual one.</summary>
    public Func<object, string> Ink { get; set; }

    /// <summary>The colour behind the text, or null for none.</summary>
    public Func<object, string> Back { get; set; }
}

/// <summary>One button of a list.</summary>
internal sealed class RecordAction
{
    /// <summary>The name UI tests use, after the list's name.</summary>
    public string Key { get; set; }

    /// <summary>The text.</summary>
    public string Caption { get; set; }

    /// <summary>The picture, a character of Segoe MDL2 Assets.</summary>
    public string Glyph { get; set; }

    /// <summary>The colour of the picture.</summary>
    public string Colour { get; set; }

    /// <summary>True when a line must be selected; without one the button does nothing.</summary>
    public bool NeedsRecord { get; set; }

    /// <summary>True when a double-click or Enter on a line does the same.</summary>
    public bool IsDefault { get; set; }

    /// <summary>True when it only shows something. An inspector gets no other button, so one that nobody marked stays away.</summary>
    public bool IsForReading { get; set; }

    /// <summary>What it does, with the window to open over and the selected record.</summary>
    public Action<Window, object> Run { get; set; }
}

/// <summary>A group of round buttons that keeps some records, or puts them in another order.</summary>
internal sealed class RecordFilter
{
    /// <summary>The text above.</summary>
    public string Caption { get; set; }

    /// <summary>The choices.</summary>
    public string[] Options { get; set; }

    /// <summary>True to show the choices in a drop-down, for names that can be many.</summary>
    public bool IsList { get; set; }

    /// <summary>The number of the choice made.</summary>
    public int Selected { get; set; }

    /// <summary>Applies the choice to the records.</summary>
    public Func<int, IEnumerable<object>, IEnumerable<object>> Apply { get; set; }
}

/// <summary>One figure under a list.</summary>
internal sealed class RecordTotal
{
    /// <summary>The text above the figure.</summary>
    public string Caption { get; set; }

    /// <summary>Computes the figure from the records shown.</summary>
    public Func<IReadOnlyList<object>, string> Value { get; set; }

    /// <summary>The colour.</summary>
    public string Colour { get; set; }

    /// <summary>True for the main figure, shown larger.</summary>
    public bool IsMain { get; set; }
}

/// <summary>Everything a list screen shows, described without any control. <see cref="RecordListScreen"/> draws it.</summary>
internal class RecordListDefinition
{
    /// <summary>The name UI tests use.</summary>
    public string Key { get; set; }

    /// <summary>The big title.</summary>
    public string Title { get; set; }

    /// <summary>The text of the tab, when the window has several lists.</summary>
    public string Tab { get; set; }

    /// <summary>Gives the records.</summary>
    public Func<IEnumerable<object>> Records { get; set; }

    /// <summary>Gives records computed for a period (one line per client, for example), or null.</summary>
    public Func<ScreenPeriod, IEnumerable<object>> RecordsIn { get; set; }

    /// <summary>The colour of the band behind the title.</summary>
    public string Band { get; set; } = "#00FFFFFF";

    /// <summary>True when a period can be chosen.</summary>
    public bool HasPeriod => DateOf != null || RecordsIn != null;

    /// <summary>Gives a record's date, or null when the list has no period.</summary>
    public Func<object, DateTime> DateOf { get; set; }

    /// <summary>The period at the start.</summary>
    public PeriodKind Period { get; set; } = PeriodKind.Month;

    /// <summary>The columns.</summary>
    public List<RecordColumn> Columns { get; } = new();

    /// <summary>The buttons on the left.</summary>
    public List<RecordAction> Actions { get; } = new();

    /// <summary>The buttons this person gets.</summary>
    public IEnumerable<RecordAction> OfferedActions => Actions.Where(a => a.IsForReading || !Access.IsReadOnly);

    /// <summary>What a double-click or Enter does, or null. When that would change something, an inspector gets the first button about the line.</summary>
    public RecordAction DefaultAction => OfferedActions.FirstOrDefault(a => a.IsDefault) ?? (Access.IsReadOnly ? OfferedActions.FirstOrDefault(a => a.NeedsRecord) : null);

    /// <summary>The filter and sort groups.</summary>
    public List<RecordFilter> Filters { get; } = new();

    /// <summary>The figures under the list.</summary>
    public List<RecordTotal> Totals { get; } = new();

    /// <summary>Prints the selected record, or null. With it, "Imprimer" first asks for the line or the whole list.</summary>
    public Action<Window, object> PrintRecord { get; set; }

    /// <summary>The colours explained under the list: colour and meaning.</summary>
    public List<(string Colour, string Meaning)> Legend { get; } = new();
}

/// <summary>Builds a list description for one type of record, so the columns and buttons are written with that type.</summary>
/// <typeparam name="T">The type of record.</typeparam>
internal sealed class RecordListDefinition<T> : RecordListDefinition
    where T : class
{
    private IList _last;
    private RecordAction _lastAction;

    /// <summary>Starts a description.</summary>
    public RecordListDefinition(string key, string title, Func<IEnumerable<T>> records = null)
    {
        Key = key;
        Title = title;
        Records = records;
    }

    /// <summary>Takes the column, button, figure or colour just added away again when the person does not have a right.</summary>
    /// <param name="right">A name from <see cref="RightsCatalog"/>.</param>
    public RecordListDefinition<T> Needs(string right)
    {
        if (!Access.May(right))
        {
            _last.RemoveAt(_last.Count - 1);
        }

        return this;
    }

    /// <summary>Says that the button just added only shows something.</summary>
    public RecordListDefinition<T> ForReading()
    {
        _lastAction.IsForReading = true;
        return this;
    }

    /// <summary>Lets the person choose a period.</summary>
    public RecordListDefinition<T> Dated(Func<T, DateTime> date, PeriodKind period)
    {
        DateOf = r => date((T)r);
        Period = period;
        return this;
    }

    /// <summary>Shows records computed for the chosen period.</summary>
    public RecordListDefinition<T> ForPeriod(Func<ScreenPeriod, IEnumerable<T>> records, PeriodKind period)
    {
        RecordsIn = records;
        Period = period;
        return this;
    }

    /// <summary>Colours the band behind the title.</summary>
    public RecordListDefinition<T> WithBand(string colour)
    {
        Band = colour;
        return this;
    }

    /// <summary>Adds a text column.</summary>
    public RecordListDefinition<T> Column(
        string header, double width, Func<T, string> text, HorizontalAlignment align = HorizontalAlignment.Left, Func<T, string> ink = null, Func<T, string> back = null)
    {
        _last = Columns;
        Columns.Add(new RecordColumn
        {
            Header = header,
            Width = width,
            Text = r => text((T)r) ?? string.Empty,
            Align = align,
            Ink = ink == null ? null : r => ink((T)r),
            Back = back == null ? null : r => back((T)r),
        });
        return this;
    }

    /// <summary>Adds a column of amounts.</summary>
    public RecordListDefinition<T> Amount(string header, double width, Func<T, decimal> amount, Func<T, string> ink = null, Func<T, string> back = null) =>
        Column(header, width, r => ScreenAmounts.Format(amount(r)), HorizontalAlignment.Right, ink, back);

    /// <summary>Adds a column of quantities.</summary>
    public RecordListDefinition<T> Quantity(string header, double width, Func<T, decimal> quantity, Func<T, string> ink = null, Func<T, string> back = null) =>
        Column(header, width, r => ScreenAmounts.Quantity(quantity(r)), HorizontalAlignment.Center, ink, back);

    /// <summary>Adds the date and hour columns.</summary>
    public RecordListDefinition<T> When(Func<T, DateTime> date) =>
        Column(Texts.Get("Label.Date"), 84, r => ScreenDates.Day(date(r)), HorizontalAlignment.Center).Column(Texts.Get("Label.Heure"), 52, r => ScreenDates.Hour(date(r)), HorizontalAlignment.Center);

    /// <summary>Adds a button that works without a selected line.</summary>
    public RecordListDefinition<T> Button(string key, string caption, string glyph, string colour, Action<Window> run) =>
        Add(new RecordAction { Key = key, Caption = caption, Glyph = glyph, Colour = colour, Run = (w, _) => run(w) });

    /// <summary>Adds a button that works on the selected line.</summary>
    public RecordListDefinition<T> RowButton(string key, string caption, string glyph, string colour, Action<Window, T> run, bool isDefault = false) =>
        Add(new RecordAction { Key = key, Caption = caption, Glyph = glyph, Colour = colour, NeedsRecord = true, IsDefault = isDefault, Run = (w, r) => run(w, (T)r) });

    private RecordListDefinition<T> Add(RecordAction action)
    {
        _last = Actions;
        _lastAction = action;
        Actions.Add(action);
        return this;
    }

    /// <summary>Adds round buttons that keep some records. The options are separated by "|".</summary>
    public RecordListDefinition<T> Filter(string caption, string options, int selected, Func<int, T, bool> keep)
    {
        Filters.Add(new RecordFilter { Caption = caption, Options = options.Split('|'), Selected = selected, Apply = (option, records) => records.Where(r => keep(option, (T)r)) });
        return this;
    }

    /// <summary>Adds a drop-down that keeps the records with one of the names. Without any name to choose from there is nothing to filter, and nothing is added.</summary>
    public RecordListDefinition<T> FilterBy(string caption, IEnumerable<string> names, Func<T, string> nameOf)
    {
        var options = names.Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n, StringComparer.CurrentCulture).Prepend(Texts.Get("List.All")).ToArray();
        if (options.Length > 1)
        {
            Filters.Add(new RecordFilter { Caption = caption, Options = options, IsList = true, Apply = (option, records) => option == 0 ? records : records.Where(r => nameOf((T)r) == options[option]) });
        }

        return this;
    }

    /// <summary>Adds round buttons that choose the order. The options are separated by "|".</summary>
    public RecordListDefinition<T> Sort(string caption, string options, int selected, Func<int, IEnumerable<T>, IEnumerable<T>> order)
    {
        Filters.Add(new RecordFilter { Caption = caption, Options = options.Split('|'), Selected = selected, Apply = (option, records) => order(option, records.Cast<T>()) });
        return this;
    }

    /// <summary>Adds a figure under the list.</summary>
    public RecordListDefinition<T> Total(string caption, Func<IReadOnlyList<T>, string> value, string colour = "#101419", bool isMain = false)
    {
        _last = Totals;
        Totals.Add(new RecordTotal { Caption = caption, Value = records => value(records.Cast<T>().ToList()), Colour = colour, IsMain = isMain });
        return this;
    }

    /// <summary>Adds an amount under the list.</summary>
    public RecordListDefinition<T> Sum(string caption, Func<T, decimal> amount, string colour = "#101419", bool isMain = false) =>
        Total(caption, records => ScreenAmounts.WithSymbol(records.Sum(amount)), colour, isMain);

    /// <summary>Explains a colour under the list.</summary>
    public RecordListDefinition<T> Explain(string colour, string meaning)
    {
        _last = Legend;
        Legend.Add((colour, meaning));
        return this;
    }

    /// <summary>Lets "Imprimer" print the selected record alone.</summary>
    public RecordListDefinition<T> PrintsLine(Action<Window, T> print)
    {
        PrintRecord = (w, r) => print(w, (T)r);
        return this;
    }

    /// <summary>Names the tab, for a window with several lists.</summary>
    public RecordListDefinition<T> OnTab(string tab)
    {
        Tab = tab;
        return this;
    }
}
