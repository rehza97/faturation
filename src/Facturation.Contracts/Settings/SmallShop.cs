using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.Contracts.Settings;

/// <summary>
/// The kind of shop: a small one that sells to people passing by, or one that works with delivery notes and invoices. The choice only fills in
/// other settings, which stay free to change one by one afterwards (docs/adr/0028-small-shop.md).
/// </summary>
public static class SmallShop
{
    /// <summary>The name of the setting that keeps the choice.</summary>
    public const string Setting = "SmallShop";

    /// <summary>What a small shop starts with: prices that hold the VAT, a ticket only for the client who asks,
    /// straight to the printer, no delivery note, and no photo needed to take goods back or correct the stock.</summary>
    public static readonly IReadOnlyDictionary<string, string> Values = new Dictionary<string, string>
    {
        [Setting] = "1",
        ["NotePrice"] = "2",
        ["PrintTicket"] = "0",
        ["TicketPreview"] = "0",
        ["NoteAfterSale"] = "0",
        [PhotoRules.Setting] = "0",
    };

    /// <summary>The same settings for the other kind of shop: their first values.</summary>
    public static IReadOnlyDictionary<string, string> UsualValues => Values.Keys.ToDictionary(n => n, n => SettingsCatalog.Find(n).Default);
}
