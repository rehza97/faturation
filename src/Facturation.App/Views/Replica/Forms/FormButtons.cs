using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Facturation.App.Views.Replica.Forms;

/// <summary>Builds the plain framed buttons used by the windows made in code.</summary>
internal static class FormButtons
{
    /// <summary>Creates a button.</summary>
    /// <param name="caption">The text.</param>
    /// <param name="automationId">The name UI tests use.</param>
    /// <param name="click">What it does.</param>
    /// <param name="width">The smallest width.</param>
    internal static Button Create(string caption, string automationId, RoutedEventHandler click, double width = 96)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("FrameButton"),
            Content = new TextBlock { Text = caption, FontSize = 14, Margin = new Thickness(10, 0, 10, 0), TextWrapping = TextWrapping.NoWrap },
            MinWidth = width,
            Height = 34,
            Margin = new Thickness(0, 0, 10, 0),
        };
        AutomationProperties.SetAutomationId(button, automationId);
        button.Click += click;
        return button;
    }
}
