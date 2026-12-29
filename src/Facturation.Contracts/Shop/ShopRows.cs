using System.Collections.Generic;

namespace Facturation.Contracts.Shop;

// Every amount is in centimes ("Minor"), every quantity is times 1000 ("Scaled"), every rate is in hundredths of a percent.
// A moment is local time written "yyyy-MM-ddTHH:mm:ss.fff", so texts sort in time order. An identifier is a GUID as text.

/// <summary>What every row of the shop has.</summary>
public abstract class ShopRow
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>The number of the last change that touched this row. It only grows, so a screen can ask for "everything after".</summary>
    public long ChangeNo { get; set; }
}

/// <summary>An article, a service, a production or a kit.</summary>
public sealed class ArticleRow : ShopRow
{
    /// <summary>The name.</summary>
    public string Label { get; set; }

    /// <summary>The reference, or null.</summary>
    public string Sku { get; set; }

    /// <summary>The barcode, or null.</summary>
    public string Barcode { get; set; }

    /// <summary>The first class.</summary>
    public string Family { get; set; } = string.Empty;

    /// <summary>The second class.</summary>
    public string Class2 { get; set; } = string.Empty;

    /// <summary>The third class.</summary>
    public string Class3 { get; set; } = string.Empty;

    /// <summary>The technical notes.</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>0 article, 1 service, 2 production, 3 kit.</summary>
    public int Kind { get; set; }

    /// <summary>False for a service, which has no stock. The service works it out from the kind.</summary>
    public bool StockTracked { get; set; } = true;

    /// <summary>The unit it is sold in.</summary>
    public string Unit { get; set; } = "U";

    /// <summary>The place on the shelves.</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>True for a tile on the touch screen.</summary>
    public bool IsFavourite { get; set; }

    /// <summary>The sale price before tax.</summary>
    public long PriceMinor { get; set; }

    /// <summary>The VAT rate.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>The discount of the price list, in hundredths of a percent.</summary>
    public long DiscountScaled { get; set; }

    /// <summary>The average purchase price.</summary>
    public long CostMinor { get; set; }

    /// <summary>The last purchase price.</summary>
    public long LastCostMinor { get; set; }

    /// <summary>The quantity under which the article is flagged.</summary>
    public long AlertLevelScaled { get; set; }

    /// <summary>The quantity before the first operation.</summary>
    public long OpeningStockScaled { get; set; }

    /// <summary>The quantity on hand, worked out from the stock ledger. For a new article: the quantity to start with.</summary>
    public long StockScaled { get; set; }

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>A client or a supplier.</summary>
public sealed class PartyRow : ShopRow
{
    /// <summary>True for a supplier.</summary>
    public bool IsSupplier { get; set; }

    /// <summary>The code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The activity.</summary>
    public string Activity { get; set; } = string.Empty;

    /// <summary>The price group.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>The address.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The town.</summary>
    public string City { get; set; } = string.Empty;

    /// <summary>The phone number.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>The mobile number.</summary>
    public string Mobile { get; set; } = string.Empty;

    /// <summary>The e-mail address.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The fax number.</summary>
    public string Fax { get; set; } = string.Empty;

    /// <summary>The bank.</summary>
    public string Bank { get; set; } = string.Empty;

    /// <summary>The bank's international code (SWIFT).</summary>
    public string Swift { get; set; } = string.Empty;

    /// <summary>When the sheet was made, or null for one older than this field. The service writes it.</summary>
    public string RegisteredOn { get; set; }

    /// <summary>The trade register number (RC).</summary>
    public string TradeRegister { get; set; } = string.Empty;

    /// <summary>The tax number (NIF).</summary>
    public string TaxNumber { get; set; } = string.Empty;

    /// <summary>The tax article (AI).</summary>
    public string TaxArticle { get; set; } = string.Empty;

    /// <summary>The statistics number (NIS).</summary>
    public string StatisticsNumber { get; set; } = string.Empty;

    /// <summary>True for the flat-rate tax regime.</summary>
    public bool IsFlatRate { get; set; } = true;

    /// <summary>The supplier who is the same person as this client, or null.</summary>
    public string PartnerId { get; set; }

    /// <summary>The highest debt allowed; zero for no limit.</summary>
    public long CreditLimitMinor { get; set; }

    /// <summary>True when a code is asked before giving credit. The code itself never leaves the service.</summary>
    public bool HasCreditCode { get; set; }

    /// <summary>The balance before the first operation.</summary>
    public long OpeningBalanceMinor { get; set; }

    /// <summary>The balance now. Client: above zero the shop owes the client. Supplier: above zero the shop owes the supplier.</summary>
    public long BalanceMinor { get; set; }

    /// <summary>The day the unpaid part is due, or null.</summary>
    public string DueDate { get; set; }

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>One line of a document, frozen as it was made.</summary>
public sealed class LineRow : ShopRow
{
    /// <summary>The document.</summary>
    public string DocumentId { get; set; }

    /// <summary>The place in the document, from 1.</summary>
    public long LineNo { get; set; }

    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>The name then.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The quantity, always above zero.</summary>
    public long QuantityScaled { get; set; }

    /// <summary>The sale price of one unit.</summary>
    public long PriceMinor { get; set; }

    /// <summary>The purchase price of one unit.</summary>
    public long CostMinor { get; set; }

    /// <summary>The VAT rate then.</summary>
    public long TaxRateScaled { get; set; }

    /// <summary>True when the goods left or entered the shop.</summary>
    public bool Delivered { get; set; } = true;
}

/// <summary>A sale, return, purchase, order or quote.</summary>
public sealed class DocumentRow : ShopRow
{
    /// <summary>"Sale", "CustomerReturn", "Purchase", "SupplierReturn", "Order" or "Quote".</summary>
    public string Kind { get; set; }

    /// <summary>The number.</summary>
    public string Number { get; set; }

    /// <summary>The client or supplier; null for the walk-in client and for the opening stock.</summary>
    public string PartyId { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who recorded it.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The invoice number, or null.</summary>
    public string InvoiceNumber { get; set; }

    /// <summary>When the invoice was made out, or null.</summary>
    public string InvoiceDate { get; set; }

    /// <summary>What is taken off the lines.</summary>
    public long DiscountMinor { get; set; }

    /// <summary>The VAT.</summary>
    public long VatMinor { get; set; }

    /// <summary>True when the prices already hold the VAT.</summary>
    public bool IsTaxIncluded { get; set; }

    /// <summary>The stamp duty.</summary>
    public long StampMinor { get; set; }

    /// <summary>What was paid at once.</summary>
    public long PaidMinor { get; set; }

    /// <summary>How it was paid: the place in <see cref="PayModes"/>.</summary>
    public int Mode { get; set; }

    /// <summary>The client's bank.</summary>
    public string PartyBank { get; set; } = string.Empty;

    /// <summary>The number of the cheque, transfer or slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The shop's bank account, or null.</summary>
    public string AccountId { get; set; }

    /// <summary>The party's balance just before.</summary>
    public long BalanceBeforeMinor { get; set; }

    /// <summary>The day the unpaid part is due, or null.</summary>
    public string DueDate { get; set; }

    /// <summary>True for a return settled in money instead of on the account.</summary>
    public bool Refunded { get; set; }

    /// <summary>The old document a return comes from, or null.</summary>
    public string SourceNumber { get; set; }

    /// <summary>Who delivers.</summary>
    public string Carrier { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>True once cancelled.</summary>
    public bool Cancelled { get; set; }

    /// <summary>The lines.</summary>
    public List<LineRow> Lines { get; set; } = new();
}

/// <summary>A sales invoice or a credit note: what it said about both sides and its totals, frozen when it was made out.</summary>
public sealed class InvoiceRow : ShopRow
{
    /// <summary>"Invoice" or "CreditNote".</summary>
    public string Kind { get; set; } = "Invoice";

    /// <summary>The invoice a credit note corrects, or null.</summary>
    public string SourceNumber { get; set; }

    /// <summary>The number.</summary>
    public string Number { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>The client.</summary>
    public string PartyId { get; set; }

    /// <summary>The shop's name then.</summary>
    public string SellerName { get; set; } = string.Empty;

    /// <summary>The client's name then.</summary>
    public string BuyerName { get; set; } = string.Empty;

    /// <summary>The client's address then.</summary>
    public string BuyerAddress { get; set; } = string.Empty;

    /// <summary>The client's town then.</summary>
    public string BuyerCity { get; set; } = string.Empty;

    /// <summary>The client's RC then.</summary>
    public string BuyerTradeRegister { get; set; } = string.Empty;

    /// <summary>The client's NIF then.</summary>
    public string BuyerTaxNumber { get; set; } = string.Empty;

    /// <summary>The client's AI then.</summary>
    public string BuyerTaxArticle { get; set; } = string.Empty;

    /// <summary>The client's NIS then.</summary>
    public string BuyerStatisticsNumber { get; set; } = string.Empty;

    /// <summary>The total before tax.</summary>
    public long NetMinor { get; set; }

    /// <summary>The VAT.</summary>
    public long VatMinor { get; set; }

    /// <summary>The stamp duty.</summary>
    public long StampMinor { get; set; }

    /// <summary>The total with tax and stamp duty.</summary>
    public long TotalMinor { get; set; }

    /// <summary>True once cancelled; the number stays used.</summary>
    public bool Cancelled { get; set; }
}

/// <summary>Money that came in (above zero) or went out (below zero).</summary>
public sealed class MoneyRow : ShopRow
{
    /// <summary>"Sale", "ClientPayment", "SupplierRefund", "SupplierPayment", "Expense", "ClientRefund", "SafeIn", "SafeOut" or "TillGap".</summary>
    public string Kind { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who recorded it.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>How: the place in <see cref="PayModes"/>.</summary>
    public int Mode { get; set; }

    /// <summary>The client or supplier, or null.</summary>
    public string PartyId { get; set; }

    /// <summary>The name shown.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The amount.</summary>
    public long AmountMinor { get; set; }

    /// <summary>The voucher number of a later payment.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>The party's balance just before.</summary>
    public long BalanceBeforeMinor { get; set; }

    /// <summary>The document it belongs to, or null.</summary>
    public string DocumentId { get; set; }

    /// <summary>The client's bank, for a cheque or a transfer.</summary>
    public string PartyBank { get; set; } = string.Empty;

    /// <summary>The number of the cheque, transfer or slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The closing that found this difference, or null.</summary>
    public string ClosingId { get; set; }

    /// <summary>The expense it belongs to, or null.</summary>
    public string ExpenseId { get; set; }

    /// <summary>True once cancelled.</summary>
    public bool Cancelled { get; set; }
}

/// <summary>The part of a later payment that pays one note or purchase.</summary>
public sealed class PaymentShareRow : ShopRow
{
    /// <summary>The payment.</summary>
    public string MoneyId { get; set; }

    /// <summary>The note or purchase.</summary>
    public string DocumentId { get; set; }

    /// <summary>The part, always above zero.</summary>
    public long AmountMinor { get; set; }
}

/// <summary>The money a person starts a day with.</summary>
public sealed class TillFloatRow : ShopRow
{
    /// <summary>The day.</summary>
    public string Date { get; set; }

    /// <summary>Whose till.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The amount.</summary>
    public long AmountMinor { get; set; }

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>The count that closes the till of a person for a day.</summary>
public sealed class TillClosingRow : ShopRow
{
    /// <summary>The day.</summary>
    public string Date { get; set; }

    /// <summary>Whose till.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The money it started with.</summary>
    public long FloatMinor { get; set; }

    /// <summary>The cash taken less the cash given that day.</summary>
    public long CashMinor { get; set; }

    /// <summary>What was found.</summary>
    public long CountedMinor { get; set; }

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>Who counted.</summary>
    public string ClosedBy { get; set; } = string.Empty;

    /// <summary>When it was counted.</summary>
    public string ClosedAt { get; set; }

    /// <summary>True once opened again.</summary>
    public bool Cancelled { get; set; }
}

/// <summary>A general expense.</summary>
public sealed class ExpenseRow : ShopRow
{
    /// <summary>The number.</summary>
    public long Number { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who recorded it.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Who received the money.</summary>
    public string Recipient { get; set; } = string.Empty;

    /// <summary>The amount.</summary>
    public long AmountMinor { get; set; }

    /// <summary>How: the place in <see cref="PayModes"/>.</summary>
    public int Mode { get; set; }

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>A bank account of the shop.</summary>
public sealed class BankAccountRow : ShopRow
{
    /// <summary>The bank.</summary>
    public string Bank { get; set; } = string.Empty;

    /// <summary>The account number.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>The address of the bank.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>One line of the bank book.</summary>
public sealed class BankLineRow : ShopRow
{
    /// <summary>The number.</summary>
    public long Number { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>The account.</summary>
    public string AccountId { get; set; }

    /// <summary>How: the place in <see cref="PayModes"/>.</summary>
    public int Mode { get; set; }

    /// <summary>The number of the cheque, transfer or slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The client, supplier or other person.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The amount, below zero for a withdrawal.</summary>
    public long AmountMinor { get; set; }

    /// <summary>The money entry it comes from, or null when typed in the bank book.</summary>
    public string MoneyId { get; set; }

    /// <summary>The same on both lines of a move between two accounts; null on any other line.</summary>
    public string TransferId { get; set; }

    /// <summary>True once cancelled.</summary>
    public bool Cancelled { get; set; }
}

/// <summary>A photo of an article that came back or was damaged. The picture itself is asked for apart.</summary>
public sealed class PhotoRow : ShopRow
{
    /// <summary>When it was sent.</summary>
    public string Date { get; set; }

    /// <summary>Who sent it.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>The return it belongs to, or null.</summary>
    public string DocumentId { get; set; }

    /// <summary>The stock correction it belongs to, or null.</summary>
    public string CountId { get; set; }
}

/// <summary>A stock count that differed from the quantity on hand.</summary>
public sealed class CountRow : ShopRow
{
    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who counted.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The quantity before.</summary>
    public long BeforeScaled { get; set; }

    /// <summary>The quantity counted.</summary>
    public long AfterScaled { get; set; }

    /// <summary>The purchase price then.</summary>
    public long CostMinor { get; set; }

    /// <summary>Why something is missing.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;
}

/// <summary>A name of a short list: an article family or an expense type.</summary>
public sealed class NameRow : ShopRow
{
    /// <summary>"Family" or "ExpenseType".</summary>
    public string Kind { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>False once removed.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>The prices of an article before and after one change.</summary>
public sealed class PriceChangeRow : ShopRow
{
    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The number of the purchase that set the prices, or empty when they were typed on the article.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The sale price before the change.</summary>
    public long PriceBeforeMinor { get; set; }

    /// <summary>The sale price after it.</summary>
    public long PriceAfterMinor { get; set; }

    /// <summary>The discount before the change.</summary>
    public long DiscountBeforeScaled { get; set; }

    /// <summary>The discount after it.</summary>
    public long DiscountAfterScaled { get; set; }

    /// <summary>The VAT rate before the change.</summary>
    public long TaxRateBeforeScaled { get; set; }

    /// <summary>The VAT rate after it.</summary>
    public long TaxRateAfterScaled { get; set; }

    /// <summary>The average purchase price before the change.</summary>
    public long CostBeforeMinor { get; set; }

    /// <summary>The average purchase price after it.</summary>
    public long CostAfterMinor { get; set; }
}

/// <summary>One line of the activity log.</summary>
public sealed class ActivityRow : ShopRow
{
    /// <summary>When.</summary>
    public string Date { get; set; }

    /// <summary>Who.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>What kind of action, as a code the screens translate.</summary>
    public string Theme { get; set; } = string.Empty;

    /// <summary>The number or name it was about.</summary>
    public string What { get; set; } = string.Empty;
}
