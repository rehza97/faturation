using Facturation.Contracts.Shop;
using Facturation.Data.Repositories;

namespace Facturation.Service.Shop;

/// <summary>The shop's tables. They hold no state of a request, so one of each is enough.</summary>
internal static class ShopTables
{
    internal static readonly ShopTable<ArticleRow> Articles = new("catalog_item", "article_view");
    internal static readonly ShopTable<PartyRow> Parties = new("party", "party_view");
    internal static readonly ShopTable<BankAccountRow> Accounts = new("bank_account");
    internal static readonly ShopTable<DocumentRow> Documents = new("trade_document");
    internal static readonly ShopTable<LineRow> Lines = new("trade_line");
    internal static readonly ShopTable<InvoiceRow> Invoices = new("sale_invoice");
    internal static readonly ShopTable<ExpenseRow> Expenses = new("expense");
    internal static readonly ShopTable<MoneyRow> Money = new("money_entry");
    internal static readonly ShopTable<BankLineRow> BankLines = new("bank_line");
    internal static readonly ShopTable<PaymentShareRow> Shares = new("payment_share");
    internal static readonly ShopTable<TillFloatRow> Floats = new("till_float");
    internal static readonly ShopTable<TillClosingRow> Closings = new("till_closing");
    internal static readonly ShopTable<CountRow> Counts = new("stock_count");
    internal static readonly ShopTable<PhotoRow> Photos = new("proof_photo");
    internal static readonly ShopTable<NameRow> Names = new("shop_name");
    internal static readonly ShopTable<ActivityRow> Activity = new("activity");
    internal static readonly ShopTable<PriceChangeRow> PriceChanges = new("price_change");
    internal static readonly ShopTable<PurchaseVersionRow> PurchaseVersions = new("purchase_version");
    internal static readonly ShopTable<PurchaseCostRow> PurchaseCosts = new("purchase_cost");
}
