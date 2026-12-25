using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica;

/// <summary>A teal question with one large button for each answer, and Annuler.</summary>
internal sealed class ChoiceDialog : UserControl
{
    private ChoiceDialog(string question, string[] answers)
    {
        var panel = new StackPanel { Margin = new Thickness(24, 14, 24, 16) };
        for (var i = 0; i < answers.Length; i++)
        {
            panel.Children.Add(Answer(answers[i], i));
        }

        panel.Children.Add(Answer(Texts.Get("Label.Annuler"), -1));
        var heading = new Border { Background = Lists.RecordCell.Brush("#008080"), Child = new TextBlock { Text = question, FontSize = 20, Foreground = Brushes.White, Margin = new Thickness(24, 8, 24, 10) } };
        AutomationProperties.SetAutomationId(heading.Child, "Choice.Text");
        Content = new StackPanel { Background = Brushes.White, Children = { heading, panel } };
    }

    /// <summary>The number of the answer, or -1 when nothing was chosen.</summary>
    public int Chosen { get; private set; } = -1;

    /// <summary>Asks and waits.</summary>
    /// <returns>The number of the answer, or -1.</returns>
    internal static int Ask(Window owner, string question, params string[] answers) =>
        ScreenCatalog.Show(new ChoiceDialog(question, answers), owner, 420, 150 + 46 * (answers.Length + 1)).Chosen;

    private Button Answer(string text, int number)
    {
        var button = FormButtons.Create(text, number < 0 ? "Choice.Cancel" : "Choice." + number, (_, _) =>
        {
            Chosen = number;
            Window.GetWindow(this)?.Close();
        });
        button.Margin = new Thickness(0, 0, 0, 8);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }
}
