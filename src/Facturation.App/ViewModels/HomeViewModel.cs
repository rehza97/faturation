using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Facturation.App.Resources;

namespace Facturation.App.ViewModels;

/// <summary>
/// One line of the home menu. A line with a command opens a screen; a line without one is a feature that is planned but not built yet,
/// so it is shown greyed out (the owner wants every planned screen visible, feature by feature).
/// </summary>
public sealed class NavEntry
{
    /// <summary>Creates a line.</summary>
    /// <param name="textKey">The key of the French label.</param>
    /// <param name="automationId">The name UI tests use to find the line.</param>
    /// <param name="command">What the line does; null for a feature not built yet.</param>
    /// <param name="screenKey">Names a picture-only window (layout without logic) that the line opens in its own window; null for none.</param>
    /// <param name="right">The right without which the line is left out, or null.</param>
    public NavEntry(string textKey, string automationId, ICommand command, string screenKey = null, string right = null)
    {
        Right = right;
        Text = Texts.Get(textKey);
        AutomationId = automationId;
        Command = command;
        ScreenKey = screenKey;
    }

    /// <summary>The name of the layout-only window this line opens, or null.</summary>
    public string ScreenKey { get; }

    /// <summary>The right without which the line is left out, or null.</summary>
    public string Right { get; }

    /// <summary>The label.</summary>
    public string Text { get; }

    /// <summary>The name UI tests use.</summary>
    public string AutomationId { get; }

    /// <summary>What the line does, or null when the feature is not built yet.</summary>
    public ICommand Command { get; }

    /// <summary>True when the feature is built.</summary>
    public bool IsBuilt => Command != null || ScreenKey != null;

    /// <summary>The tip shown on a greyed line.</summary>
    public string Hint => IsBuilt ? null : Texts.Get("Menu.NotYet");
}

/// <summary>A titled block of lines on the home menu, with its own colour dot.</summary>
public sealed class NavGroup
{
    /// <summary>Creates a block.</summary>
    /// <param name="titleKey">The key of the block's French title.</param>
    /// <param name="colour">The dot's colour as a hex text such as "#3DA5F4".</param>
    /// <param name="entries">The lines.</param>
    public NavGroup(string titleKey, string colour, IReadOnlyList<NavEntry> entries)
    {
        Title = Texts.Get(titleKey);
        Colour = colour;
        Entries = entries;
    }

    /// <summary>The same block with only some of its lines.</summary>
    /// <param name="keep">Says which lines stay.</param>
    public NavGroup Only(Func<NavEntry, bool> keep) => new(this, Entries.Where(keep).ToList());

    private NavGroup(NavGroup whole, IReadOnlyList<NavEntry> entries)
    {
        Title = whole.Title;
        Colour = whole.Colour;
        Entries = entries;
    }

    /// <summary>The block's title.</summary>
    public string Title { get; }

    /// <summary>The dot's colour (hex text).</summary>
    public string Colour { get; }

    /// <summary>The lines.</summary>
    public IReadOnlyList<NavEntry> Entries { get; }
}

/// <summary>
/// The home screen after sign-in: a dark page with the menu as coloured blocks on the left (sales, purchases, stock, records, exit),
/// a small greeting and the date and time. Screens that are not built yet appear greyed.
/// </summary>
public sealed class HomeViewModel : ViewModelBase
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private readonly Func<DateTime> _now;
    private string _clockText;

    /// <summary>Creates the screen.</summary>
    /// <param name="username">The signed-in name.</param>
    /// <param name="role">The signed-in role.</param>
    /// <param name="groups">The menu blocks (the shell builds them, because it owns the commands).</param>
    /// <param name="now">Gives the current local time; tests pass a fixed one.</param>
    public HomeViewModel(string username, string role, IReadOnlyList<NavGroup> groups = null, Func<DateTime> now = null)
    {
        Welcome = Texts.Format("Home.Welcome", username);
        RoleLine = Texts.Format("Home.Role", RoleNames.For(role));
        Groups = groups ?? new List<NavGroup>();
        _now = now ?? (() => DateTime.Now);
        _clockText = ClockNow();
    }

    /// <summary>"Bonjour &lt;name&gt;".</summary>
    public string Welcome { get; }

    /// <summary>The person's role in words.</summary>
    public string RoleLine { get; }

    /// <summary>The menu blocks.</summary>
    public IReadOnlyList<NavGroup> Groups { get; }

    /// <summary>The day, date and time, for example "Mercredi 23/12/2026 11:30".</summary>
    public string ClockText
    {
        get => _clockText;
        private set => Set(ref _clockText, value);
    }

    /// <summary>Re-reads the clock. The view calls it once a minute.</summary>
    public void RefreshClock() => ClockText = ClockNow();

    private string ClockNow()
    {
        var text = _now().ToString("dddd dd/MM/yyyy HH:mm", French);
        return char.ToUpper(text[0], French) + text.Substring(1);
    }
}
