using System;
using System.Collections.Generic;
using System.Globalization;
using Facturation.App.Services;
using Facturation.Contracts.Security;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>What a form field looks like.</summary>
internal enum FieldKind
{
    /// <summary>One line of text.</summary>
    Text,

    /// <summary>Several lines of text.</summary>
    Notes,

    /// <summary>A number of zero or more.</summary>
    Number,

    /// <summary>A day.</summary>
    Date,

    /// <summary>A list to choose from; the value is the text chosen.</summary>
    Choice,

    /// <summary>A list where another text may be typed.</summary>
    OpenChoice,

    /// <summary>Round buttons; the value is the number of the option.</summary>
    Radio,

    /// <summary>A tick box; the value is "1" or "0".</summary>
    Check,

    /// <summary>A title between two groups of fields.</summary>
    Heading,

    /// <summary>A text that cannot be changed.</summary>
    Info,

    /// <summary>A text shown as dots.</summary>
    Secret,

    /// <summary>A picture; the value is base64 text.</summary>
    Picture,
}

/// <summary>The description of one field of a form. The form builds the control from it.</summary>
internal sealed class FormField
{
    private FormField(FieldKind kind, string key, string caption, string value)
    {
        Kind = kind;
        Key = key;
        Caption = caption;
        Value = value ?? string.Empty;
    }

    /// <summary>What it looks like.</summary>
    public FieldKind Kind { get; }

    /// <summary>The name used to read the value.</summary>
    public string Key { get; }

    /// <summary>The label.</summary>
    public string Caption { get; }

    /// <summary>The value at the start.</summary>
    public string Value { get; }

    /// <summary>The options of a list or of round buttons.</summary>
    public IReadOnlyList<string> Options { get; private set; } = Array.Empty<string>();

    /// <summary>True when it must be filled in.</summary>
    public bool IsRequired { get; private set; }

    /// <summary>True when it takes the full width of the form.</summary>
    public bool IsWide { get; private set; }

    /// <summary>The key of the round buttons that decide whether this field is shown; null when it always is.</summary>
    public string DecidedBy { get; private set; }

    /// <summary>The option of <see cref="DecidedBy"/> with which this field is shown.</summary>
    public int ShownWithOption { get; private set; }

    /// <summary>True when the person signed in may not see the field.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>A line of text.</summary>
    public static FormField Text(string key, string caption, string value = "") => new(FieldKind.Text, key, caption, value);

    /// <summary>Several lines of text, over the full width.</summary>
    public static FormField Notes(string key, string caption, string value = "") => new(FieldKind.Notes, key, caption, value) { IsWide = true };

    /// <summary>A number.</summary>
    public static FormField Number(string key, string caption, decimal value = 0m) => new(FieldKind.Number, key, caption, value.ToString("0.##", CultureInfo.InvariantCulture));

    /// <summary>A number that may be left empty, shown exactly as it is stored.</summary>
    public static FormField NumberAsTyped(string key, string caption, string value) => new(FieldKind.Number, key, caption, value);

    /// <summary>A text shown as dots.</summary>
    public static FormField Secret(string key, string caption, string value = "") => new(FieldKind.Secret, key, caption, value);

    /// <summary>A picture.</summary>
    public static FormField Picture(string key, string caption, string value) => new(FieldKind.Picture, key, caption, value) { IsWide = true };

    /// <summary>A day.</summary>
    public static FormField Date(string key, string caption, DateTime value) => new(FieldKind.Date, key, caption, value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>A list to choose from.</summary>
    public static FormField Choice(string key, string caption, IReadOnlyList<string> options, string value = "") => new(FieldKind.Choice, key, caption, value) { Options = options };

    /// <summary>A list where another text may be typed.</summary>
    public static FormField OpenChoice(string key, string caption, IReadOnlyList<string> options, string value = "") => new(FieldKind.OpenChoice, key, caption, value) { Options = options };

    /// <summary>Round buttons; the options are separated by "|".</summary>
    public static FormField Radio(string key, string caption, string options, int value = 0) =>
        new(FieldKind.Radio, key, caption, value.ToString(CultureInfo.InvariantCulture)) { Options = options.Split('|') };

    /// <summary>A tick box.</summary>
    public static FormField Check(string key, string caption, bool value = false) => new(FieldKind.Check, key, caption, value ? "1" : "0");

    /// <summary>A title over the full width.</summary>
    public static FormField Heading(string caption) => new(FieldKind.Heading, string.Empty, caption, string.Empty) { IsWide = true };

    /// <summary>A text that cannot be changed.</summary>
    public static FormField Info(string key, string caption, string value) => new(FieldKind.Info, key, caption, value);

    /// <summary>Marks the field as one that must be filled in.</summary>
    public FormField Required()
    {
        IsRequired = true;
        return this;
    }

    /// <summary>Shows the field only while one option of some round buttons is chosen. A hidden field keeps its value.</summary>
    /// <param name="key">The key of the round buttons.</param>
    /// <param name="option">The number of the option.</param>
    public FormField ShownWith(string key, int option)
    {
        DecidedBy = key;
        ShownWithOption = option;
        return this;
    }

    /// <summary>Hides the field from somebody without a right. It keeps its value, so saving the form changes nothing in it.</summary>
    /// <param name="right">A name from <see cref="RightsCatalog"/>.</param>
    public FormField Needs(string right)
    {
        IsRefused = !Access.May(right);
        return this;
    }

    /// <summary>Gives the field the full width of the form.</summary>
    public FormField Wide()
    {
        IsWide = true;
        return this;
    }
}
