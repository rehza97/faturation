using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.Contracts.Security;

/// <summary>One thing a person may or may not do.</summary>
public sealed class RightInfo
{
    /// <summary>Creates the description.</summary>
    /// <param name="key">Its name.</param>
    /// <param name="group">The group it is listed under.</param>
    /// <param name="isForCashiers">True when a cashier has it at first; a manager has every right at first except those kept for the owner.</param>
    /// <param name="needs">Another right without which this one means nothing, or null.</param>
    /// <param name="isForOwner">True when only the owner has it at first.</param>
    public RightInfo(string key, string group, bool isForCashiers = false, string needs = null, bool isForOwner = false)
    {
        Key = key;
        Group = group;
        IsForCashiers = isForCashiers;
        Needs = needs;
        IsForOwner = isForOwner;
    }

    /// <summary>Its name.</summary>
    public string Key { get; }

    /// <summary>The group it is listed under.</summary>
    public string Group { get; }

    /// <summary>True when a cashier has it at first.</summary>
    public bool IsForCashiers { get; }

    /// <summary>True when only the owner has it at first.</summary>
    public bool IsForOwner { get; }

    /// <summary>Another right without which this one means nothing, or null.</summary>
    public string Needs { get; }
}

/// <summary>
/// Every right, with what each role has at first. The service decides with this list and the screens hide what is not allowed with the same one.
/// Users, rights, settings, restoring a backup and the recovery code always stay with the owner and are not listed.
/// </summary>
public static class RightsCatalog
{
    /// <summary>Record a sale.</summary>
    public const string Sell = "Sell";

    /// <summary>Sell under the list price or with a discount.</summary>
    public const string Discount = "Discount";

    /// <summary>See the earlier sales.</summary>
    public const string SalesHistory = "SalesHistory";

    /// <summary>Make out an invoice.</summary>
    public const string MakeInvoice = "MakeInvoice";

    /// <summary>Correct or cancel a sale, an invoice or a quote.</summary>
    public const string EditSales = "EditSales";

    /// <summary>Take goods back from a client.</summary>
    public const string CustomerReturns = "CustomerReturns";

    /// <summary>Record or change a purchase.</summary>
    public const string Buy = "Buy";

    /// <summary>See the earlier purchases.</summary>
    public const string PurchaseHistory = "PurchaseHistory";

    /// <summary>Cancel a purchase.</summary>
    public const string CancelPurchases = "CancelPurchases";

    /// <summary>Send goods back to a supplier.</summary>
    public const string SupplierReturns = "SupplierReturns";

    /// <summary>See the stock.</summary>
    public const string Stock = "Stock";

    /// <summary>See what came in and went out.</summary>
    public const string StockMovements = "StockMovements";

    /// <summary>Count the stock and correct a quantity.</summary>
    public const string StockCount = "StockCount";

    /// <summary>See the articles.</summary>
    public const string Articles = "Articles";

    /// <summary>Add, change and remove articles.</summary>
    public const string EditArticles = "EditArticles";

    /// <summary>See the price list.</summary>
    public const string PriceList = "PriceList";

    /// <summary>See and change the suppliers.</summary>
    public const string Suppliers = "Suppliers";

    /// <summary>See, add and change clients.</summary>
    public const string Clients = "Clients";

    /// <summary>Set the credit limit, the credit code and the opening balance of a client, or remove a client.</summary>
    public const string ClientTerms = "ClientTerms";

    /// <summary>Record the payment of a debt.</summary>
    public const string Payments = "Payments";

    /// <summary>Correct or cancel a payment.</summary>
    public const string EditPayments = "EditPayments";

    /// <summary>See the till, count and close it.</summary>
    public const string Till = "Till";

    /// <summary>Move money to and from the safe, set the opening float, open a closed till again.</summary>
    public const string ManageTill = "ManageTill";

    /// <summary>Record general expenses.</summary>
    public const string Expenses = "Expenses";

    /// <summary>Record orders to suppliers.</summary>
    public const string Orders = "Orders";

    /// <summary>Record quotes.</summary>
    public const string Quotes = "Quotes";

    /// <summary>See and change the bank book.</summary>
    public const string Bank = "Bank";

    /// <summary>Read who did what.</summary>
    public const string ActivityLog = "ActivityLog";

    /// <summary>Read and write Excel files.</summary>
    public const string Excel = "Excel";

    /// <summary>Make a backup.</summary>
    public const string Backup = "Backup";

    /// <summary>See purchase prices, costs and profits.</summary>
    public const string SeeCosts = "SeeCosts";

    /// <summary>See the figures of each day on one page.</summary>
    public const string Overview = "Overview";

    /// <summary>Before the name of a family that a person may not sell.</summary>
    public const string RefusedFamily = "NoFamily:";

    /// <summary>The role of a tax inspector, who sees everything and changes nothing.</summary>
    public const string InspectorRole = "Inspector";

    private const string OwnerRole = "Owner";
    private const string CashierRole = "Cashier";

    /// <summary>
    /// What an inspector has: every right that shows something, and no right that only changes. Where a right does both, the service still
    /// refuses the change to this role.
    /// </summary>
    private static readonly HashSet<string> ForInspectors = new(StringComparer.Ordinal)
    {
        SalesHistory, PurchaseHistory, SupplierReturns, Stock, StockMovements, StockCount, Articles, PriceList, Suppliers, Clients, Payments, Till, Expenses, Orders, Quotes, Bank,
        ActivityLog, Excel, SeeCosts, Overview,
    };

    /// <summary>The rights, in the order they are listed.</summary>
    public static IReadOnlyList<RightInfo> All { get; } = new[]
    {
        new RightInfo(Sell, "Sales", true),
        new RightInfo(Discount, "Sales", true, Sell),
        new RightInfo(SalesHistory, "Sales", true),
        new RightInfo(MakeInvoice, "Sales", true),
        new RightInfo(EditSales, "Sales", needs: SalesHistory),
        new RightInfo(CustomerReturns, "Sales"),
        new RightInfo(Buy, "Purchases", needs: SeeCosts),
        new RightInfo(PurchaseHistory, "Purchases", needs: SeeCosts),
        new RightInfo(CancelPurchases, "Purchases", needs: PurchaseHistory),
        new RightInfo(SupplierReturns, "Purchases", needs: SeeCosts),
        new RightInfo(Stock, "Stock", true),
        new RightInfo(StockMovements, "Stock"),
        new RightInfo(StockCount, "Stock"),
        new RightInfo(Articles, "Records", true),
        new RightInfo(EditArticles, "Records", needs: Articles),
        new RightInfo(PriceList, "Records", true),
        new RightInfo(Suppliers, "Records", needs: SeeCosts),
        new RightInfo(Clients, "Records", true),
        new RightInfo(ClientTerms, "Records", needs: Clients),
        new RightInfo(Payments, "Records", true),
        new RightInfo(EditPayments, "Records", needs: Payments),
        new RightInfo(Till, "Records", true),
        new RightInfo(ManageTill, "Records", needs: Till),
        new RightInfo(Expenses, "Records"),
        new RightInfo(Orders, "Records", needs: SeeCosts),
        new RightInfo(Quotes, "Records", true),
        new RightInfo(Bank, "Records"),
        new RightInfo(Overview, "Tools", needs: SeeCosts),
        new RightInfo(ActivityLog, "Tools"),
        new RightInfo(Excel, "Tools", needs: SeeCosts),
        new RightInfo(Backup, "Tools", isForOwner: true),
        new RightInfo(SeeCosts, "Visible"),
    };

    /// <summary>True when the name is one of the rights, or a refused family.</summary>
    public static bool IsKnown(string key) =>
        key != null && (All.Any(r => r.Key == key) || (key.StartsWith(RefusedFamily, StringComparison.Ordinal) && key.Length > RefusedFamily.Length && key.Length <= 220));

    /// <summary>What a role has at first.</summary>
    /// <param name="role">The role as text.</param>
    /// <param name="key">The right.</param>
    public static bool IsGivenTo(string role, string key) =>
        role == OwnerRole ? !key.StartsWith(RefusedFamily, StringComparison.Ordinal)
        : role == InspectorRole ? ForInspectors.Contains(key)
        : All.FirstOrDefault(r => r.Key == key) is { } right && (role == CashierRole ? right.IsForCashiers : !right.IsForOwner);

    /// <summary>What a person has in the end: the rights of the role, then what the owner changed, less every right whose needed right is missing.</summary>
    /// <param name="role">The role as text.</param>
    /// <param name="changes">What the owner changed for this person; the rights of the owner and of an inspector are fixed.</param>
    public static HashSet<string> Of(string role, IReadOnlyDictionary<string, bool> changes = null)
    {
        var rights = new HashSet<string>(All.Where(r => IsGivenTo(role, r.Key)).Select(r => r.Key), StringComparer.Ordinal);
        if (role is OwnerRole or InspectorRole || changes == null)
        {
            return rights;
        }

        foreach (var change in changes.Where(c => IsKnown(c.Key)))
        {
            _ = change.Value ? rights.Add(change.Key) : rights.Remove(change.Key);
        }

        while (rights.RemoveWhere(key => All.FirstOrDefault(r => r.Key == key)?.Needs is { } needed && !rights.Contains(needed)) > 0)
        {
            // Removing one right can leave another without the one it needs.
        }

        return rights;
    }
}
