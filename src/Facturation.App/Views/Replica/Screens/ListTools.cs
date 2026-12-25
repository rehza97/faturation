using System.Windows;
using Facturation.App.Views.Replica.Lists;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>What the list screens have in common: the pictures of the buttons, the colours, and how a list is opened.</summary>
internal static class ListTools
{
    /// <summary>The picture of "add".</summary>
    internal const string AddGlyph = "\uE710";

    /// <summary>The picture of "remove".</summary>
    internal const string RemoveGlyph = "\uE738";

    /// <summary>The picture of "change".</summary>
    internal const string EditGlyph = "\uE70F";

    /// <summary>The picture of "look inside".</summary>
    internal const string DetailsGlyph = "\uE721";

    /// <summary>The picture of "document".</summary>
    internal const string DocumentGlyph = "\uE8A5";

    /// <summary>The picture of "money".</summary>
    internal const string MoneyGlyph = "\uE8C7";

    /// <summary>The picture of "go back".</summary>
    internal const string BackGlyph = "\uE7A7";

    /// <summary>The picture of "history".</summary>
    internal const string HistoryGlyph = "\uE81C";

    /// <summary>The usual blue.</summary>
    internal const string Blue = "#1479F0";

    /// <summary>The red of debts, cancelled lines and warnings.</summary>
    internal const string Red = "#D00000";

    /// <summary>The green of profits.</summary>
    internal const string Green = "#0E8A3A";

    /// <summary>The dark blue of the main figures.</summary>
    internal const string Navy = "#0000A0";

    /// <summary>The grey band of the history windows.</summary>
    internal const string GreyBand = "#BFBFBF";

    /// <summary>Red below zero, the usual colour otherwise.</summary>
    internal static string SignInk(decimal amount) => amount < 0 ? Red : null;

    /// <summary>Opens a window with one list, or several as tabs.</summary>
    internal static void Open(Window owner, params RecordListDefinition[] lists) => ScreenCatalog.Show(new RecordListScreen(lists), owner, 1180, 700);

    /// <summary>Opens a list to choose one record; gives null when nothing was chosen.</summary>
    internal static T Pick<T>(Window owner, RecordListDefinition list)
        where T : class => ScreenCatalog.Show(new RecordListScreen(new[] { list }, true), owner, 1060, 640).Picked as T;
}
