using System.Windows;
using System.Windows.Controls;

namespace Facturation.App.Views.Shared;

/// <summary>
/// A small caption above a column of radio buttons (for example "Annulés": Non / Oui / Tous), as used on every list window.
/// Layout only: it remembers the choice but filters nothing.
/// </summary>
public sealed class FilterGroup : StackPanel
{
    private static int _counter;
    private readonly string _group = "filter" + (++_counter);
    private string _options = string.Empty;
    private int _selected;

    /// <summary>The text above the buttons.</summary>
    public string Caption { get; set; }

    /// <summary>The choices, separated by "|", for example "Non|Oui|Tous".</summary>
    public string Options
    {
        get => _options;
        set
        {
            _options = value ?? string.Empty;
            Rebuild();
        }
    }

    /// <summary>The number of the choice that is ticked at the start (0 is the first).</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Rebuild();
        }
    }

    private void Rebuild()
    {
        Children.Clear();
        if (!string.IsNullOrEmpty(Caption))
        {
            Children.Add(new TextBlock { Text = Caption, Style = (Style)Application.Current.FindResource("FilterCaption") });
        }

        var index = 0;
        foreach (var option in _options.Split('|'))
        {
            Children.Add(new RadioButton
            {
                Content = new TextBlock { Text = option, FontSize = 13 },
                GroupName = _group,
                IsChecked = index == _selected,
                Style = (Style)Application.Current.FindResource("FilterRadio"),
            });
            index++;
        }
    }

    /// <inheritdoc />
    protected override void OnInitialized(System.EventArgs e)
    {
        base.OnInitialized(e);
        Rebuild();
    }
}
