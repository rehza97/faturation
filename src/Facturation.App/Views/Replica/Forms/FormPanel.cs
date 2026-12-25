using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>Lays out a list of fields in columns and reads back what was typed. Used by every form and by the settings screen.</summary>
internal sealed class FormPanel : Grid
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x10, 0x14, 0x19));
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0xA0));
    private readonly IReadOnlyList<FormField> _fields;
    private readonly Dictionary<string, Func<string>> _readers = new();
    private readonly Dictionary<string, Control> _controls = new();
    private readonly Dictionary<string, TextBlock> _infos = new();
    private readonly List<FrameworkElement> _cells = new();

    /// <summary>Builds the controls.</summary>
    /// <param name="fields">The fields, in order: they fill a row, then the next one.</param>
    /// <param name="columns">The number of columns.</param>
    public FormPanel(IReadOnlyList<FormField> fields, int columns)
    {
        _fields = fields;
        for (var i = 0; i < columns; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition());
        }

        foreach (var field in fields)
        {
            var cell = Build(field);
            cell.Margin = new Thickness(0, 0, 18, 8);
            _cells.Add(cell);
            Children.Add(cell);
        }

        Arrange();
        if (fields.Any(f => f.DecidedBy != null))
        {
            ValueChanged += Arrange;
        }
    }

    /// <summary>Raised when any value changes.</summary>
    public event Action ValueChanged;

    /// <summary>What is typed now.</summary>
    public FormValues Values => new(_readers.ToDictionary(r => r.Key, r => r.Value()));

    /// <summary>Changes a text that cannot be typed.</summary>
    public void SetInfo(string key, string text) => _infos[key].Text = text;

    /// <summary>Changes what stands in a box.</summary>
    public void SetText(string key, string text) => ((TextBox)_controls[key]).Text = text;

    /// <summary>Puts the cursor in the first box.</summary>
    public void FocusFirst() => _controls.Values.FirstOrDefault(c => c is TextBox or ComboBox or PasswordBox)?.Focus();

    /// <summary>Finds the first field that is missing or cannot be read, puts the cursor there and says what is wrong; null when all is well.</summary>
    public string FindProblem()
    {
        foreach (var field in _fields.Where(f => _readers.ContainsKey(f.Key) && IsShown(f)))
        {
            var value = _readers[field.Key]().Trim();
            var problem = field.IsRequired && value.Length == 0 ? "Form.Missing"
                : field.Kind == FieldKind.Number && value.Length > 0 && !ScreenAmounts.TryParse(value, out _) ? "Form.BadNumber"
                : null;
            if (problem != null)
            {
                _controls[field.Key].Focus();
                return problem == "Form.Missing" ? Texts.Format("Label.LeChampP0NePeutPasEtreVide", field.Caption) : Texts.Format("Label.LeChampP0DoitContenirUnNombre", field.Caption);
            }
        }

        return null;
    }

    private bool IsShown(FormField field) =>
        !field.IsRefused && (field.DecidedBy == null || _readers[field.DecidedBy]() == field.ShownWithOption.ToString(CultureInfo.InvariantCulture));

    /// <summary>Places the shown fields one after the other, so that a hidden one leaves no gap.</summary>
    private void Arrange()
    {
        int row = 0, column = 0, columns = ColumnDefinitions.Count;
        for (var i = 0; i < _fields.Count; i++)
        {
            var (field, cell) = (_fields[i], _cells[i]);
            cell.Visibility = IsShown(field) ? Visibility.Visible : Visibility.Collapsed;
            if (cell.Visibility != Visibility.Visible)
            {
                continue;
            }

            if (field.IsWide && column > 0)
            {
                row++;
                column = 0;
            }

            SetRow(cell, row);
            SetColumn(cell, column);
            SetColumnSpan(cell, field.IsWide ? columns : 1);
            column += field.IsWide ? columns : 1;
            if (column >= columns)
            {
                row++;
                column = 0;
            }
        }

        RowDefinitions.Clear();
        for (var i = 0; i <= row; i++)
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
    }

    private FrameworkElement Build(FormField field)
    {
        if (field.Kind == FieldKind.Heading)
        {
            return new Border
            {
                BorderBrush = Blue,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = new TextBlock { Text = field.Caption, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Blue, Margin = new Thickness(0, 8, 0, 2) },
            };
        }

        if (field.Kind == FieldKind.Check)
        {
            var box = new CheckBox { IsChecked = field.Value == "1", Content = Label(field.Caption, false), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0) };
            box.Click += (_, _) => ValueChanged?.Invoke();
            return Register(field, box, () => box.IsChecked == true ? "1" : "0");
        }

        var panel = new StackPanel();
        panel.Children.Add(Label(field.Caption, field.IsRequired));
        panel.Children.Add(BuildInput(field));
        return panel;
    }

    private FrameworkElement BuildInput(FormField field)
    {
        switch (field.Kind)
        {
            case FieldKind.Info:
                var info = new TextBlock { Text = field.Value, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Blue };
                AutomationProperties.SetAutomationId(info, "Form." + field.Key);
                _infos[field.Key] = info;
                return info;
            case FieldKind.Date:
                return BuildDate(field);
            case FieldKind.Radio:
                return BuildRadios(field);
            case FieldKind.Choice:
            case FieldKind.OpenChoice:
                return BuildList(field);
            case FieldKind.Secret:
                var secret = new PasswordBox { Password = field.Value, MinHeight = 0, FontSize = 14, Padding = new Thickness(3, 2, 3, 2), Height = 28 };
                secret.PasswordChanged += (_, _) => ValueChanged?.Invoke();
                return Register(field, secret, () => secret.Password);
            case FieldKind.Picture:
                var picture = new PictureInput(field.Value);
                picture.Changed += () => ValueChanged?.Invoke();
                return Register(field, picture, () => picture.Value);
            default:
                return BuildText(field);
        }
    }

    private TextBox BuildText(FormField field)
    {
        var box = new TextBox { Text = field.Value, MinHeight = 0, FontSize = 14, Padding = new Thickness(3, 2, 3, 2), Height = field.Kind == FieldKind.Notes ? 64 : 28 };
        if (field.Kind == FieldKind.Notes)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }

        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.TextChanged += (_, _) => ValueChanged?.Invoke();
        return Register(field, box, () => box.Text);
    }

    private ComboBox BuildList(FormField field)
    {
        var list = new ComboBox
        {
            ItemsSource = field.Options,
            IsEditable = field.Kind == FieldKind.OpenChoice,
            Text = field.Value,
            SelectedItem = field.Options.Contains(field.Value) ? field.Value : null,
            Height = 28,
            MinHeight = 0,
            FontSize = 14,
            Padding = new Thickness(5, 0, 5, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        list.SelectionChanged += (_, _) => ValueChanged?.Invoke();
        return Register(field, list, () => list.IsEditable ? list.Text ?? string.Empty : list.SelectedItem as string ?? string.Empty);
    }

    private DatePicker BuildDate(FormField field)
    {
        var date = new DatePicker
        {
            Language = XmlLanguage.GetLanguage("fr-FR"),
            SelectedDate = DateTime.ParseExact(field.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Height = 28,
            MinHeight = 0,
            FontSize = 14,
            Padding = new Thickness(2, 0, 2, 0),
        };
        date.Resources.Add(typeof(Button), new Style(typeof(Button)) { Setters = { new Setter(MarginProperty, new Thickness(0)) } });
        date.SelectedDateChanged += (_, _) => ValueChanged?.Invoke();
        return Register(field, date, () => date.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty);
    }

    private WrapPanel BuildRadios(FormField field)
    {
        var panel = new WrapPanel();
        var group = "form" + Guid.NewGuid().ToString("N");
        var buttons = new List<RadioButton>();
        for (var i = 0; i < field.Options.Count; i++)
        {
            var button = new RadioButton { GroupName = group, Content = Label(field.Options[i], false), Margin = new Thickness(0, 3, 14, 0), IsChecked = field.Value == i.ToString(CultureInfo.InvariantCulture) };
            AutomationProperties.SetAutomationId(button, "Form." + field.Key + "." + i.ToString(CultureInfo.InvariantCulture));
            button.Checked += (_, _) => ValueChanged?.Invoke();
            buttons.Add(button);
            panel.Children.Add(button);
        }

        _readers[field.Key] = () => Math.Max(0, buttons.FindIndex(b => b.IsChecked == true)).ToString(CultureInfo.InvariantCulture);
        return panel;
    }

    private T Register<T>(FormField field, T control, Func<string> read)
        where T : Control
    {
        AutomationProperties.SetAutomationId(control, "Form." + field.Key);
        _controls[field.Key] = control;
        _readers[field.Key] = read;
        return control;
    }

    private static TextBlock Label(string text, bool isRequired) => new() { Text = isRequired ? text + " *" : text, FontSize = 13, Foreground = Ink };
}
