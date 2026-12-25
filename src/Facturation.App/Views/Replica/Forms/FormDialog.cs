using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>A window with a coloured title, a form, and OK / Annuler. OK is refused, with a notice, while a field is missing or cannot be read.</summary>
internal sealed class FormDialog : UserControl
{
    private readonly FormPanel _form;
    private readonly Func<FormValues, string> _check;

    private FormDialog(string title, string colour, IReadOnlyList<FormField> fields, int columns, Func<FormValues, string> check, Action<FormPanel> live)
    {
        _check = check;
        _form = new FormPanel(fields, columns) { Margin = new Thickness(22, 14, 4, 4) };
        if (live != null)
        {
            _form.ValueChanged += () => live(_form);
            live(_form);
        }

        var ok = FormButtons.Create(Texts.Get("Label.OK"), "Form.Ok", OnOk);
        ok.IsDefault = true;
        var cancel = FormButtons.Create(Texts.Get("Label.Annuler"), "Form.Cancel", (_, _) => Window.GetWindow(this)?.Close());
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 20, 14), Children = { ok, cancel } };
        var heading = new Border
        {
            Background = (Brush)new BrushConverter().ConvertFromString(colour),
            Child = new TextBlock { Text = title, FontSize = 30, Foreground = Brushes.White, Margin = new Thickness(20, 6, 0, 8) },
        };
        AutomationProperties.SetAutomationId(heading.Child, "Form.Title");
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel
        {
            Background = Brushes.White,
            Children = { heading, buttons, new ScrollViewer { Content = _form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
        Loaded += (_, _) => _form.FocusFirst();
    }

    /// <summary>What was typed, or null when the window was closed without OK.</summary>
    public FormValues Result { get; private set; }

    /// <summary>Shows a form and waits.</summary>
    /// <param name="owner">The window to open over.</param>
    /// <param name="title">The title.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="columns">The number of columns.</param>
    /// <param name="width">The window width.</param>
    /// <param name="height">The window height.</param>
    /// <param name="check">An extra check that gives the text of the problem, or null; may be left out.</param>
    /// <param name="live">Called after each change, to update the texts that follow what is typed; may be left out.</param>
    /// <param name="colour">The colour of the title band.</param>
    /// <returns>The values, or null when the person cancelled.</returns>
    public static FormValues Ask(
        Window owner, string title, IReadOnlyList<FormField> fields, int columns, double width, double height,
        Func<FormValues, string> check = null, Action<FormPanel> live = null, string colour = "#0000A0") =>
        ScreenCatalog.Show(new FormDialog(title, colour, fields, columns, check, live), owner, width, height).Result;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var problem = _form.FindProblem() ?? _check?.Invoke(_form.Values);
        if (problem != null)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), problem);
            return;
        }

        Result = _form.Values;
        Window.GetWindow(this)?.Close();
    }
}
