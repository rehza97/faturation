using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Views.Replica.Forms;
using Facturation.Contracts.Settings;

namespace Facturation.App.Views.Replica.Screens;

/// <summary>
/// The settings, on seven tabs. Each tab is a list of names of <see cref="SettingsCatalog"/>; the caption is the text "Set.Name" and the options
/// of a choice "Set.Name.Options" (yes/no when there is none). A name that starts with "#" is a title. What is saved but changes nothing yet
/// stands under the title that says so.
/// </summary>
internal sealed class SettingsScreen : UserControl
{
    private const string NotApplied = "#NotApplied";

    /// <summary>The tabs: the key of the title, then the names in order.</summary>
    internal static readonly IReadOnlyList<KeyValuePair<string, string[]>> Tabs = new[]
    {
        Tab("Label.MonEtablissement", SmallShop.Setting, "ShopName", "ShopCity", "ShopAddress", "ShopActivity", "ShopAccount", "ShopRegister", "ShopTaxNumber", "ShopTaxArticle", "ShopStatistics", "ShopLogo",
            NotApplied, "Language"),
        Tab("Label.Classements", "ClassCount", "ClassName1", "ClassName2", "ClassName3"),
        Tab("Label.Accessoires", "#Scale", "ScaleKey", "ScaleArticleDigits", "ScaleWeightDigits", "#Ticket", "TicketPrinter", "PrintTicket", "TicketPreview", "TicketTaxNumbers", "TicketBarcode", "TicketMessage", "#Backup", "BackupDrive", SettingsCatalog.OnlineBackup,
            NotApplied, "Scanner", "Keyboard", "Display", "ScaleDirect", "LabelPrinter", "DrawerOnPrinter", "DrawerPort"),
        Tab("Label.SystemeMonetaire", "Decimals", "Symbol", "GiveChange", "WeightedCost", "PurchaseShows", "ProfitBasis", "GlobalSale", "GlobalSaleRate", "Credit", "CreditLimitBlock", "BankBlock",
            NotApplied, "EuroPurchase", "EuroRate"),
        Tab("Label.Facturation", "#Taxes", "Vat", "CashInvoiceMax", "StampRate1", "StampLimit1", "StampRate2", "StampLimit2", "StampRate3", "StampMin", "StampMax",
            "#Numbers", "Numbering", "LockInvoiced", "LastInvoice", "LastNote", "LastQuote", "LastSupplierOrder", "LastReturn", "LastCredit",
            "#Documents", "NoteTitle", "NotePrice", "NoteAfterSale", "PaperSize", "PreviewAfter", "NoteQuantities", "NoteTechnical", "RemovalNote", "PrintDebts", "NoteTaxDetails", "WithHeader", "WithNoteNumber",
            NotApplied, "Tap", "TapBase", "ResetNotes", "LastClientOrder", "NoteBulletin", "Cartons", "ExtraTax", "InvoiceControl", "NoteDiscounted", "Regime",
            "ModelNote", "ModelKit", "ModelInvoice", "ModelQuote", "ModelRemoval", "ModelPayment", "Articles2D"),
        Tab("Label.Stocks", "BlockStock", "GlobalAlert", "DefaultAlert", "ProofPhotos", NotApplied, "Pictures", "Expiry"),
        Tab("Label.Preferences", "SortSale", "QuantityMode", "BeepUnknown", "BeepTwice", "CheckUnits", "AlertNoProfit", "KeepClient", "QuickCash", "ShowTtc", "TicketCopies", "TicketVat", "TicketStamp",
            "ShowSeller", "VoucherBalance",
            NotApplied, "FixedFavourites", "OpeningHour", "TimeZone", "ScalePrice", "Serials", "CheckOrdered", "LabelSale"),
    };

    private readonly List<FormPanel> _forms = new();
    private readonly TabControl _tabs = new() { Margin = new Thickness(16, 10, 16, 6) };
    private readonly Button _save;

    /// <summary>Creates the screen.</summary>
    public SettingsScreen()
    {
        foreach (var tab in Tabs)
        {
            AddTab(Texts.Get(tab.Key), tab.Value.Select(BuildField).ToList());
        }

        var mayChange = SettingsStore.Current?.MayChange != false;
        _save = FormButtons.Create(Texts.Get("Label.Enregistrer"), "Settings.Save", OnSave, 120);
        _save.IsEnabled = mayChange;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 8, 12),
            Children =
            {
                new TextBlock { Text = mayChange ? string.Empty : Texts.Get("Settings.OwnerOnly"), FontSize = 13, Foreground = Brushes.Firebrick, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) },
                _save,
                FormButtons.Create(Texts.Get("Label.Annuler"), "Settings.Cancel", (_, _) => Window.GetWindow(this)?.Close()),
            },
        };
        var title = new TextBlock { Text = Texts.Get("Label.Parametres"), FontSize = 34, Margin = new Thickness(18, 6, 0, 0) };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Background = Brushes.White, Children = { title, buttons, _tabs } };
    }

    private static KeyValuePair<string, string[]> Tab(string title, params string[] names) => new(title, names);

    private static FormField BuildField(string name)
    {
        if (name.StartsWith("#", System.StringComparison.Ordinal))
        {
            return FormField.Heading(Texts.Get("Set." + name.Substring(1)));
        }

        var (caption, value) = (Texts.Get("Set." + name), ShopSettings.Text(name));
        return SettingsCatalog.Find(name).Kind switch
        {
            SettingKind.Choice => FormField.Radio(name, caption, OptionsOf(name), (int)ShopSettings.Number(name)),
            SettingKind.Number => FormField.NumberAsTyped(name, caption, value),
            _ => name switch
            {
                "ShopAddress" or "TicketMessage" => FormField.Notes(name, caption, value),
                "ShopLogo" => FormField.Picture(name, caption, value),
                "ShopAccount" => FormField.OpenChoice(name, caption, ShopBook.Accounts.Select(a => a.ToString()).ToList(), value),
                "TicketPrinter" or "LabelPrinter" => FormField.OpenChoice(name, caption, Printers(), value),
                "DrawerPort" => FormField.OpenChoice(name, caption, new[] { "COM1", "COM2", "COM3", "COM4", "LPT1", "USB" }, value),
                "BackupDrive" => FormField.OpenChoice(name, caption, System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Removable).Select(d => d.Name.Substring(0, 2)).ToList(), value),
                _ => FormField.Text(name, caption, value),
            },
        };
    }

    /// <summary>The options of a choice, or "Non|Oui".</summary>
    internal static string OptionsOf(string name)
    {
        var options = Texts.Get("Set." + name + ".Options");
        return options.StartsWith("[", System.StringComparison.Ordinal) ? Texts.Get("Label.NonOui") : options;
    }

    /// <summary>The names of the printers of this PC; none when Windows cannot say.</summary>
    private static IReadOnlyList<string> Printers()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }).Select(q => q.FullName).ToList();
        }
        catch (PrintSystemException)
        {
            return new List<string>();
        }
    }

    private void AddTab(string caption, IReadOnlyList<FormField> fields)
    {
        var form = new FormPanel(fields, 2) { Margin = new Thickness(16, 14, 4, 4) };
        _forms.Add(form);
        var tab = new TabItem { Header = new TextBlock { Text = caption, FontSize = 13, Margin = new Thickness(6, 2, 6, 2) }, Content = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        AutomationProperties.SetAutomationId(tab, "Settings.Tab" + _tabs.Items.Count);
        _tabs.Items.Add(tab);
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var values = new Dictionary<string, string>();
        for (var i = 0; i < _forms.Count; i++)
        {
            foreach (var typed in _forms[i].Values.All)
            {
                var setting = SettingsCatalog.Find(typed.Key);
                var value = ShopSettings.Clean(setting, typed.Value);
                if (!setting.Accepts(value))
                {
                    _tabs.SelectedIndex = i;
                    ScreenCatalog.Notify(Window.GetWindow(this), Texts.Format("Settings.BadValue", Texts.Get("Set." + typed.Key)));
                    return;
                }

                values[typed.Key] = value;
            }
        }

        FollowKindOfShop(values);
        _save.IsEnabled = false;
        var problem = await SaveAsync(values);
        _save.IsEnabled = true;
        if (problem != null)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), problem);
            return;
        }

        if (ShopStore.Current != null)
        {
            await ShopStore.Current.RefreshAsync(); // the activity log shows the change
        }

        Window.GetWindow(this)?.Close();
    }

    /// <summary>When the kind of shop was changed, the settings that go with it change too.</summary>
    internal static void FollowKindOfShop(IDictionary<string, string> values)
    {
        if (!values.TryGetValue(SmallShop.Setting, out var chosen) || chosen == ShopSettings.Text(SmallShop.Setting))
        {
            return;
        }

        foreach (var value in chosen == "1" ? SmallShop.Values : SmallShop.UsualValues)
        {
            values[value.Key] = value.Value;
        }
    }

    private static async System.Threading.Tasks.Task<string> SaveAsync(IReadOnlyDictionary<string, string> values)
    {
        if (SettingsStore.Current == null)
        {
            return Texts.Get("Settings.NotLoaded");
        }

        return await SettingsStore.Current.SaveAsync(values);
    }
}
