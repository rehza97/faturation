using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Facturation.App.Views.Replica;

/// <summary>The parts shared by the windows made in code.</summary>
internal static class WindowParts
{
    /// <summary>A page with a coloured title, its content, and its buttons at the bottom right.</summary>
    /// <param name="title">The title.</param>
    /// <param name="colour">The colour of the title band.</param>
    /// <param name="body">The content.</param>
    /// <param name="buttons">The buttons, left to right.</param>
    internal static DockPanel Page(string title, string colour, UIElement body, params Button[] buttons)
    {
        var name = new TextBlock { Text = title, FontSize = 30, Foreground = Brushes.White, Margin = new Thickness(20, 6, 0, 8) };
        AutomationProperties.SetAutomationId(name, "Form.Title");
        var heading = new Border { Background = Lists.RecordCell.Brush(colour), Child = name };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 14, 14) };
        foreach (var button in buttons)
        {
            row.Children.Add(button);
        }

        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(row, Dock.Bottom);
        return new DockPanel { Background = Brushes.White, Children = { heading, row, body } };
    }
}
