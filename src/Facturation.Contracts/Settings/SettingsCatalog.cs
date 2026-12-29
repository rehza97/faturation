using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.Contracts.Settings;

/// <summary>
/// Every setting of the shop, in the order of the settings screen. A name that is not here cannot be saved.
/// The tax figures are first proposals, not verified tax law (docs/BACKLOG.md, 6a and 6b).
/// </summary>
public static class SettingsCatalog
{
    /// <summary>The longest logo accepted, as base64 text. It keeps the whole set far below the size limit of one message.</summary>
    public const int LongestLogo = 400_000;

    /// <summary>Sends the locked backup of the day to the server.</summary>
    public const string OnlineBackup = "OnlineBackup";

    /// <summary>Every setting.</summary>
    public static readonly IReadOnlyList<SettingDefinition> All = new[]
    {
        // The shop.
        SettingDefinition.Choice("Language"),
        SettingDefinition.Choice(SmallShop.Setting),
        SettingDefinition.Text("ShopName", "MON MAGASIN", required: true),
        SettingDefinition.Text("ShopCity"),
        SettingDefinition.Text("ShopAddress", longest: 1000),
        SettingDefinition.Text("ShopActivity"),
        SettingDefinition.Text("ShopRegister"),
        SettingDefinition.Text("ShopTaxNumber"),
        SettingDefinition.Text("ShopTaxArticle"),
        SettingDefinition.Text("ShopStatistics"),
        SettingDefinition.Text("ShopAccount"),
        SettingDefinition.Text("ShopLogo", longest: LongestLogo),

        // How articles are classed.
        SettingDefinition.Choice("ClassCount", options: 3),
        SettingDefinition.Text("ClassName1", "Famille", 40, required: true),
        SettingDefinition.Text("ClassName2", "Marque", 40, required: true),
        SettingDefinition.Text("ClassName3", "Modèle", 40, required: true),

        // Devices.
        SettingDefinition.Choice("Scanner"),
        SettingDefinition.Choice("Keyboard"),
        SettingDefinition.Choice("Display"),
        SettingDefinition.Text("ScaleKey", string.Empty, 5),
        SettingDefinition.Whole("ScaleArticleDigits", "5", 1, 10),
        SettingDefinition.Whole("ScaleWeightDigits", "5", 1, 10),
        SettingDefinition.Choice("ScaleDirect"),
        SettingDefinition.Text("TicketPrinter"),
        SettingDefinition.Text("LabelPrinter"),
        SettingDefinition.Choice("PrintTicket"),
        SettingDefinition.Choice("TicketPreview", 1),
        SettingDefinition.Text("BackupDrive", string.Empty, 3),
        SettingDefinition.Choice(OnlineBackup, 1),
        SettingDefinition.Choice("DrawerOnPrinter"),
        SettingDefinition.Text("DrawerPort", "COM1", 10),

        // Money.
        SettingDefinition.Whole("Decimals", "2", 0, 3),
        SettingDefinition.Text("Symbol", "DA", 8, required: true),
        SettingDefinition.Choice("GiveChange", 1),
        SettingDefinition.Choice("WeightedCost", 1),
        SettingDefinition.Choice("PurchaseShows"),
        SettingDefinition.Choice("ProfitBasis"),
        SettingDefinition.Choice("EuroPurchase"),
        SettingDefinition.Number("EuroRate", "0"),
        SettingDefinition.Choice("GlobalSale"),
        SettingDefinition.Number("GlobalSaleRate", "0", 0, 100),
        SettingDefinition.Choice("Credit", 1, 3),
        SettingDefinition.Choice("CreditLimitBlock"),
        SettingDefinition.Choice("BankBlock"),

        // Invoicing.
        SettingDefinition.Number("Vat", "19", 0, 100),
        SettingDefinition.Number("StampRate1", "1", 0, 100),
        SettingDefinition.Number("StampLimit1", "30000"),
        SettingDefinition.Number("StampRate2", "1.5", 0, 100),
        SettingDefinition.Number("StampLimit2", "100000"),
        SettingDefinition.Number("StampRate3", "2", 0, 100),
        SettingDefinition.Number("StampMin", "5"),
        SettingDefinition.Number("StampMax", string.Empty, mayBeEmpty: true),
        SettingDefinition.Number("CashInvoiceMax", "1000000", mayBeEmpty: true),
        SettingDefinition.Number("Tap", "2", 0, 100),
        SettingDefinition.Number("TapBase", "100", 0, 100),
        SettingDefinition.Choice("Numbering", 1),
        SettingDefinition.Choice("ResetNotes"),
        SettingDefinition.Whole("LastInvoice", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastNote", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastQuote", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastCredit", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastClientOrder", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastSupplierOrder", "0", 0, 9_999_999),
        SettingDefinition.Whole("LastReturn", "0", 0, 9_999_999),
        SettingDefinition.Text("NoteTitle", "Bon de livraison", 60, required: true),
        SettingDefinition.Choice("LockInvoiced", 1),
        SettingDefinition.Choice("NotePrice", options: 3),
        SettingDefinition.Choice("NoteAfterSale", 1),
        SettingDefinition.Choice("PaperSize"),
        SettingDefinition.Choice("NoteQuantities"),
        SettingDefinition.Choice("NoteTechnical"),
        SettingDefinition.Choice("RemovalNote"),
        SettingDefinition.Choice("NoteBulletin"),
        SettingDefinition.Choice("PrintDebts", 1),
        SettingDefinition.Choice("Cartons"),
        SettingDefinition.Choice("NoteTaxDetails"),
        SettingDefinition.Choice("ExtraTax", options: 3),
        SettingDefinition.Choice("InvoiceControl", 1),
        SettingDefinition.Choice("WithHeader", 1),
        SettingDefinition.Choice("NoteDiscounted"),
        SettingDefinition.Choice("WithNoteNumber", 1),
        SettingDefinition.Choice("Regime"),
        SettingDefinition.Choice("PreviewAfter", 1),
        SettingDefinition.Choice("ModelNote"),
        SettingDefinition.Choice("ModelKit"),
        SettingDefinition.Choice("ModelInvoice"),
        SettingDefinition.Choice("ModelQuote"),
        SettingDefinition.Choice("ModelRemoval"),
        SettingDefinition.Choice("ModelPayment"),
        SettingDefinition.Choice("Articles2D"),

        // Stock.
        SettingDefinition.Choice("BlockStock"),
        SettingDefinition.Choice("GlobalAlert", options: 3),
        SettingDefinition.Number("DefaultAlert", "0"),
        SettingDefinition.Choice("Pictures", 1),
        SettingDefinition.Choice("ProofPhotos", 1),
        SettingDefinition.Choice("Expiry"),

        // At the sale.
        SettingDefinition.Choice("SortSale", options: 4),
        SettingDefinition.Choice("FixedFavourites"),
        SettingDefinition.Choice("BeepUnknown"),
        SettingDefinition.Choice("BeepTwice"),
        SettingDefinition.Choice("CheckUnits"),
        SettingDefinition.Choice("AlertNoProfit"),
        SettingDefinition.Choice("QuantityMode", 1),
        SettingDefinition.Text("OpeningHour", "06:00", 5, required: true),
        SettingDefinition.Whole("TimeZone", "1", 0, 14),
        SettingDefinition.Choice("TicketCopies"),
        SettingDefinition.Choice("TicketVat"),
        SettingDefinition.Choice("TicketStamp"),
        SettingDefinition.Choice("TicketTaxNumbers", 1),
        SettingDefinition.Choice("TicketBarcode", 1),
        SettingDefinition.Text("TicketMessage", "Merci de votre visite !", 300),
        SettingDefinition.Choice("ShowSeller"),
        SettingDefinition.Choice("ShowTtc"),
        SettingDefinition.Choice("VoucherBalance", 1),
        SettingDefinition.Choice("ScalePrice"),
        SettingDefinition.Choice("Serials"),
        SettingDefinition.Choice("KeepClient"),
        SettingDefinition.Choice("QuickCash", 1),
        SettingDefinition.Choice("CheckOrdered"),
        SettingDefinition.Choice("LabelSale"),
    };

    private static readonly Dictionary<string, SettingDefinition> ByName = All.ToDictionary(d => d.Name, StringComparer.Ordinal);

    /// <summary>The setting with this name, or null.</summary>
    public static SettingDefinition Find(string name) => name != null && ByName.TryGetValue(name, out var found) ? found : null;
}
