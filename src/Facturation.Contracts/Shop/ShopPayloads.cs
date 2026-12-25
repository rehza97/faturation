using System.Collections.Generic;

namespace Facturation.Contracts.Shop;

/// <summary>The content of <c>SaveArticles</c>: new articles (no identifier) and changed ones, all or none.</summary>
public sealed class SaveArticlesPayload
{
    /// <summary>The articles as they should be. The stock on hand is only read for a new one.</summary>
    public List<ArticleRow> Items { get; set; } = new();
}

/// <summary>The content of <c>SaveParties</c>: new clients or suppliers (no identifier) and changed ones, all or none.</summary>
public sealed class SavePartiesPayload
{
    /// <summary>The clients or suppliers as they should be. The balance of today follows the opening balance by itself.</summary>
    public List<PartyRow> Items { get; set; } = new();

    /// <summary>True to replace the credit code by the secret sent with the command (no secret removes it). Only with one client.</summary>
    public bool HasNewCreditCode { get; set; }
}

/// <summary>The content of a command that is about one row.</summary>
public sealed class RowPayload
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }
}

/// <summary>The content of a command that is about several rows.</summary>
public sealed class RowsPayload
{
    /// <summary>The identifiers.</summary>
    public List<string> Ids { get; set; } = new();
}

/// <summary>
/// The content of <c>RecordDocument</c>. The service gives the number (except for a purchase, where the person types it) and refuses amounts it does not find itself.
/// </summary>
public sealed class RecordDocumentPayload
{
    /// <summary>The document with its lines. An identifier is only accepted for an order, a quote or a purchase that is being changed.</summary>
    public DocumentRow Document { get; set; }

    /// <summary>True to make out the invoice at once (a sale), or the credit note (a return of goods that are on an invoice).</summary>
    public bool WantsInvoice { get; set; }

    /// <summary>The photos of the goods of a client's return, sent before with <c>AddPhoto</c>.</summary>
    public List<string> PhotoIds { get; set; } = new();
}

/// <summary>The content of <c>AddPhoto</c>: one picture, which waits for the return or the count that names it.</summary>
public sealed class AddPhotoPayload
{
    /// <summary>The article on it.</summary>
    public string ArticleId { get; set; }

    /// <summary>The JPEG picture as base64 text.</summary>
    public string Jpeg { get; set; }
}

/// <summary>The body of <c>GetPhoto</c>.</summary>
public sealed class GetPhotoQuery
{
    /// <summary>The photo.</summary>
    public string Id { get; set; }
}

/// <summary>The answer to <c>GetPhoto</c>.</summary>
public sealed class PhotoContent
{
    /// <summary>The JPEG picture as base64 text.</summary>
    public string Jpeg { get; set; }
}

/// <summary>The content of <c>EditDocument</c>: what can change on a sale or a purchase without touching an amount.</summary>
public sealed class EditDocumentPayload
{
    /// <summary>The document.</summary>
    public string Id { get; set; }

    /// <summary>How it was paid.</summary>
    public int Mode { get; set; }

    /// <summary>The day the unpaid part is due, or null.</summary>
    public string DueDate { get; set; }

    /// <summary>Who delivers.</summary>
    public string Carrier { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>The supplier's invoice number (purchase only), or null.</summary>
    public string InvoiceNumber { get; set; }
}

/// <summary>The content of <c>RecordPayment</c>: a later payment by a client or to a supplier.</summary>
public sealed class RecordPaymentPayload
{
    /// <summary>The client or supplier.</summary>
    public string PartyId { get; set; }

    /// <summary>The amount in centimes, always above zero.</summary>
    public long AmountMinor { get; set; }

    /// <summary>How it was paid.</summary>
    public int Mode { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>The shop's bank account, or null.</summary>
    public string AccountId { get; set; }

    /// <summary>The number of the cheque, transfer or slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The client's bank.</summary>
    public string PartyBank { get; set; } = string.Empty;

    /// <summary>The notes or purchases it pays, with the part of each (only the document and the amount are read); empty for the account as a whole.</summary>
    public List<PaymentShareRow> Shares { get; set; } = new();

    /// <summary>The payment this one takes the place of, or null.</summary>
    public string ReplacesId { get; set; }
}

/// <summary>The content of <c>MoveSafe</c>: money put in the safe or taken out by hand.</summary>
public sealed class MoveSafePayload
{
    /// <summary>The amount in centimes, below zero when taken out.</summary>
    public long AmountMinor { get; set; }

    /// <summary>When, or null for now.</summary>
    public string Date { get; set; }

    /// <summary>The shop's bank account the money comes from or goes to, or null.</summary>
    public string AccountId { get; set; }

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;
}

/// <summary>The content of <c>MoveBank</c>: a deposit, a withdrawal or a move between two accounts.</summary>
public sealed class MoveBankPayload
{
    /// <summary>The account.</summary>
    public string AccountId { get; set; }

    /// <summary>The account that receives the money when moving between two accounts, or null.</summary>
    public string TargetId { get; set; }

    /// <summary>The amount in centimes, below zero for a withdrawal. Moving to another account is a withdrawal here.</summary>
    public long AmountMinor { get; set; }

    /// <summary>How.</summary>
    public int Mode { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>The client, supplier or other person.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>The content of <c>CountStock</c>: the quantities found on the shelves.</summary>
public sealed class CountStockPayload
{
    /// <summary>One entry per article. Only the article, the counted quantity, the reason and the remark are read.</summary>
    public List<CountRow> Items { get; set; } = new();

    /// <summary>The photos of damaged goods, sent before with <c>AddPhoto</c>.</summary>
    public List<string> PhotoIds { get; set; } = new();
}

/// <summary>The content of <c>SaveName</c>: adds a name to a short list, or renames it everywhere.</summary>
public sealed class SaveNamePayload
{
    /// <summary>"Family" or "ExpenseType".</summary>
    public string Kind { get; set; }

    /// <summary>The name to replace, or null to add one.</summary>
    public string OldName { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; }
}

/// <summary>Where a screen stopped reading one table.</summary>
public sealed class ShopCursor
{
    /// <summary>The change number of the last row read.</summary>
    public long ChangeNo { get; set; }

    /// <summary>The identifier of the last row read.</summary>
    public string Id { get; set; } = string.Empty;
}

/// <summary>The body of <c>GetShopChanges</c>: where the screen stopped in each table, by table name. A missing table starts at the beginning.</summary>
public sealed class ShopChangesQuery
{
    /// <summary>The places.</summary>
    public Dictionary<string, ShopCursor> Cursors { get; set; } = new();
}

/// <summary>The answer to <c>GetShopChanges</c>: what is new or changed, a part at a time.</summary>
public sealed class ShopChanges
{
    /// <summary>Articles.</summary>
    public List<ArticleRow> Articles { get; set; } = new();

    /// <summary>Clients and suppliers.</summary>
    public List<PartyRow> Parties { get; set; } = new();

    /// <summary>Bank accounts.</summary>
    public List<BankAccountRow> Accounts { get; set; } = new();

    /// <summary>Documents with their lines.</summary>
    public List<DocumentRow> Documents { get; set; } = new();

    /// <summary>Sales invoices.</summary>
    public List<InvoiceRow> Invoices { get; set; } = new();

    /// <summary>Expenses.</summary>
    public List<ExpenseRow> Expenses { get; set; } = new();

    /// <summary>Movements of money.</summary>
    public List<MoneyRow> Money { get; set; } = new();

    /// <summary>What later payments pay.</summary>
    public List<PaymentShareRow> Shares { get; set; } = new();

    /// <summary>The money each till starts with.</summary>
    public List<TillFloatRow> Floats { get; set; } = new();

    /// <summary>The closed tills.</summary>
    public List<TillClosingRow> Closings { get; set; } = new();

    /// <summary>The photos of returned and damaged goods, without the pictures.</summary>
    public List<PhotoRow> Photos { get; set; } = new();

    /// <summary>Lines of the bank book.</summary>
    public List<BankLineRow> BankLines { get; set; } = new();

    /// <summary>Stock counts.</summary>
    public List<CountRow> Counts { get; set; } = new();

    /// <summary>Families and expense types.</summary>
    public List<NameRow> Names { get; set; } = new();

    /// <summary>The activity log.</summary>
    public List<ActivityRow> Activity { get; set; } = new();

    /// <summary>The old and new prices of articles.</summary>
    public List<PriceChangeRow> Prices { get; set; } = new();

    /// <summary>Where to go on next time.</summary>
    public Dictionary<string, ShopCursor> Cursors { get; set; } = new();

    /// <summary>True when there is more to read now.</summary>
    public bool HasMore { get; set; }
}
