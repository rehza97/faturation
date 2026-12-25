using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Lists;
using Facturation.App.Views.Replica.Screens;

namespace Facturation.App.Views.Replica;

/// <summary>Opens the screens that hold no real data yet, each in its own modal window: by menu key, or directly when the caller waits for an answer.</summary>
public static class ScreenCatalog
{
    /// <summary>The menu lines that start with a question or a file instead of a screen.</summary>
    private static readonly Dictionary<string, Action<Window>> Actions = new()
    {
        ["SupplierReturns"] = PurchaseLists.OpenReturns,
        ["ExcelImport"] = SpreadsheetTransfer.Import,
        ["ExcelExport"] = SpreadsheetTransfer.Export,
        ["Documentation"] = HelpScreens.ShowGuide,
        ["About"] = HelpScreens.ShowAbout,
    };

    /// <summary>Opens the screen named <paramref name="key"/> over <paramref name="owner"/> and waits until it is closed.</summary>
    /// <param name="key">The screen's key (see <c>NavEntry.ScreenKey</c>).</param>
    /// <param name="owner">The window to open over; it stays locked meanwhile.</param>
    public static void Open(string key, Window owner)
    {
        if (Actions.TryGetValue(key, out var run))
        {
            run(owner);
            return;
        }

        if (key == "NewSale" && Access.SaleRefusal != null)
        {
            Notify(owner, Access.SaleRefusal); // better before the basket is filled than after
            return;
        }

        var (screen, width, height, maximized) = Create(key);
        var borderless = key == "PriceDisplay";
        if (screen == null)
        {
            return;
        }

        new ScreenWindow(screen, width, height, owner, maximized, borderless).ShowDialog();
    }

    /// <summary>Opens a screen that gives something back, waits until it is closed, and returns it so the caller can read the result.</summary>
    /// <param name="screen">The screen to show.</param>
    /// <param name="owner">The window to open over; it stays locked meanwhile.</param>
    /// <param name="width">The window width.</param>
    /// <param name="height">The window height.</param>
    /// <param name="maximized">True to fill the display.</param>
    public static T Show<T>(T screen, Window owner, double width, double height, bool maximized = false)
        where T : UserControl
    {
        new ScreenWindow(screen, width, height, owner, maximized).ShowDialog();
        return screen;
    }

    /// <summary>Asks a yes/no question over <paramref name="owner"/>.</summary>
    /// <param name="owner">The window to open over.</param>
    /// <param name="message">The question.</param>
    /// <param name="yesIsDefault">True when Enter means yes.</param>
    /// <param name="warning">True for the yellow warning sign.</param>
    /// <returns>True only when "Oui" was chosen.</returns>
    public static bool Ask(Window owner, string message, bool yesIsDefault = true, bool warning = false) =>
        Show(new QuestionDialog(message, yesIsDefault, warning), owner, 400, 200).Answer;

    /// <summary>Shows a notice with an OK button over <paramref name="owner"/>.</summary>
    /// <param name="owner">The window to open over.</param>
    /// <param name="message">The text to show.</param>
    public static void Notify(Window owner, string message) => Show(new NoticeDialog(message), owner, 380, 190);

    private static (UserControl Screen, double Width, double Height, bool Maximized) Create(string key) => key switch
    {
        "SalesHistory" => (new RecordListScreen(SalesLists.History()), 1280, 760, true),
        "SoldItems" => ListOf(SoldLists.All()),
        "PurchaseHistory" => ListOf(PurchaseLists.History()),
        "StockGlobal" => ListOf(StockLists.Global()),
        "StockMovements" => ListOf(StockLists.Movements()),
        "StockCount" => ListOf(StockLists.Count()),
        "Articles" => ListOf(ArticleLists.Dictionary()),
        "PriceList" => ListOf(ArticleLists.Prices()),
        "Suppliers" => ListOf(PartyLists.Suppliers()),
        "Clients" => ListOf(PartyLists.Clients()),
        "Payments" => ListOf(AccountLists.All()),
        "Till" => ListOf(TillLists.All()),
        "Expenses" => ListOf(MoneyLists.Expenses()),
        "Bank" => ListOf(MoneyLists.Bank()),
        "Orders" => ListOf(IntentLists.For(TradeKind.Order)),
        "Quotes" => ListOf(IntentLists.For(TradeKind.Quote)),
        "ActivityLog" => ListOf(HelpScreens.ActivityLog()),
        "Rights" => (new RightsScreen(), 620, 720, false),
        "Settings" => (new SettingsScreen(), 900, 680, false),
        "NewSale" => (new NewSaleScreen(), 1280, 800, true),
        "NewPurchase" => (new NewPurchaseDialog(), 592, 440, false),
        "Twins" => (new TwinsDialog(), 420, 360, false),
        "PriceDisplay" => (new PriceDisplayScreen(), 1280, 800, true),
        "ReturnChoice" => (new ReturnChoiceDialog(), 358, 250, false),
        "ReturnSale" => (new NewSaleScreen(true), 1280, 800, true),
        _ => (null, 0, 0, false),
    };

    private static (UserControl Screen, double Width, double Height, bool Maximized) ListOf(params RecordListDefinition[] lists) => (new RecordListScreen(lists), 1180, 700, false);
}
