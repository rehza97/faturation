using System;

namespace Facturation.App.Views.Replica;

/// <summary>Money that came in (above zero) or went out (below zero).</summary>
internal sealed class MoneyEntry
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>Who recorded it.</summary>
    public string User { get; set; } = ShopBook.User;

    /// <summary>When.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>What it was for.</summary>
    public MoneyKind Kind { get; set; }

    /// <summary>How it was paid.</summary>
    public string Mode { get; set; } = "Espèce";

    /// <summary>The client or supplier, or null.</summary>
    public ShopParty Party { get; set; }

    /// <summary>The name shown: the party's, or who received an expense.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The amount, below zero for money that went out.</summary>
    public decimal Amount { get; set; }

    /// <summary>The voucher number, for a later payment.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>The client's bank, for a cheque or a transfer.</summary>
    public string PartyBank { get; set; } = string.Empty;

    /// <summary>The number of the cheque, transfer or slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>True once cancelled. Such an entry is in no list.</summary>
    public bool Cancelled { get; set; }

    /// <summary>The balance just before, for a later payment.</summary>
    public decimal BalanceBefore { get; set; }

    /// <summary>The sale, purchase, return or expense this money belongs to, or null.</summary>
    public object Source { get; set; }
}

/// <summary>Why money moved.</summary>
internal enum MoneyKind
{
    /// <summary>Paid at once on a sale.</summary>
    Sale,

    /// <summary>Paid later by a client.</summary>
    ClientPayment,

    /// <summary>Given back by a supplier.</summary>
    SupplierRefund,

    /// <summary>Paid to a supplier, at once or later.</summary>
    SupplierPayment,

    /// <summary>A general expense.</summary>
    Expense,

    /// <summary>Given back to a client.</summary>
    ClientRefund,

    /// <summary>Put in the safe by hand.</summary>
    SafeIn,

    /// <summary>Taken from the safe by hand.</summary>
    SafeOut,

    /// <summary>Missing or too much when a till was counted.</summary>
    TillGap,
}

/// <summary>A general expense: rent, transport, salary...</summary>
internal sealed class ExpenseRecord
{
    /// <summary>The identifier; null until it is saved.</summary>
    public string Id { get; set; }

    /// <summary>Who recorded it.</summary>
    public string User { get; set; } = ShopBook.User;

    /// <summary>The number.</summary>
    public long Number { get; set; }

    /// <summary>When.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>The type.</summary>
    public string Type { get; set; }

    /// <summary>Who received the money.</summary>
    public string Recipient { get; set; }

    /// <summary>The amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>How it was paid.</summary>
    public string Mode { get; set; }

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;
}

/// <summary>One line of the bank book.</summary>
internal sealed class BankRecord
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>The number.</summary>
    public long Number { get; set; }

    /// <summary>When.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>The bank account.</summary>
    public BankAccount Account { get; set; }

    /// <summary>How it was paid.</summary>
    public string Mode { get; set; }

    /// <summary>The number of the cheque, transfer or deposit slip.</summary>
    public string PieceNumber { get; set; } = string.Empty;

    /// <summary>The money entry it comes from, or null when it was typed in the bank book.</summary>
    public object Source { get; set; }

    /// <summary>The client, supplier or other person.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The amount, below zero for a withdrawal.</summary>
    public decimal Amount { get; set; }
}

/// <summary>A bank account of the shop.</summary>
internal sealed class BankAccount
{
    /// <summary>The identifier; null until it is saved.</summary>
    public string Id { get; set; }

    /// <summary>The bank.</summary>
    public string Bank { get; set; }

    /// <summary>The account number.</summary>
    public string Number { get; set; }

    /// <summary>The bank's address.</summary>
    public string Address { get; set; } = string.Empty;

    /// <inheritdoc />
    public override string ToString() => Bank + "  " + Number;
}

/// <summary>A stock count that differed from the quantity on hand.</summary>
internal sealed class StockAdjustment
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>Who recorded it.</summary>
    public string User { get; set; } = ShopBook.User;

    /// <summary>When.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>The article.</summary>
    public ShopArticle Article { get; set; }

    /// <summary>The quantity before.</summary>
    public decimal Before { get; set; }

    /// <summary>The quantity counted.</summary>
    public decimal After { get; set; }

    /// <summary>The purchase price then.</summary>
    public decimal Cost { get; set; }

    /// <summary>Why, when something is missing.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>The difference.</summary>
    public decimal Difference => After - Before;
}

/// <summary>One entry or exit of goods, whatever caused it.</summary>
internal sealed class StockMovement
{
    /// <summary>Who recorded it.</summary>
    public string User { get; set; }

    /// <summary>When.</summary>
    public DateTime Date { get; set; }

    /// <summary>The article.</summary>
    public ShopArticle Article { get; set; }

    /// <summary>The document number.</summary>
    public string Number { get; set; }

    /// <summary>The client or supplier.</summary>
    public string Name { get; set; }

    /// <summary>The quantity, below zero for an exit.</summary>
    public decimal Quantity { get; set; }

    /// <summary>The purchase price of one unit.</summary>
    public decimal Cost { get; set; }

    /// <summary>The sale price of one unit.</summary>
    public decimal Price { get; set; }
}

/// <summary>One line of the activity log.</summary>
internal sealed class ActivityRecord
{
    /// <summary>Who recorded it.</summary>
    public string User { get; set; } = ShopBook.User;

    /// <summary>When.</summary>
    public DateTime Date { get; set; } = DateTime.Now;

    /// <summary>The part of the program.</summary>
    public string Theme { get; set; }

    /// <summary>What was done.</summary>
    public string What { get; set; }
}

/// <summary>One line of a client's or supplier's account.</summary>
internal sealed class AccountLine
{
    /// <summary>Who recorded it.</summary>
    public string User => Source is TradeDocument document ? document.User : (Source as MoneyEntry)?.User;

    /// <summary>When.</summary>
    public DateTime Date { get; set; }

    /// <summary>Whose account.</summary>
    public ShopParty Party { get; set; }

    /// <summary>What it is.</summary>
    public string What { get; set; }

    /// <summary>The document or voucher number.</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>How it was paid.</summary>
    public string Mode { get; set; } = string.Empty;

    /// <summary>What was bought.</summary>
    public decimal Charge { get; set; }

    /// <summary>What was paid or taken back.</summary>
    public decimal Payment { get; set; }

    /// <summary>The balance after this line.</summary>
    public decimal Balance { get; set; }

    /// <summary>The document or payment behind the line, or null.</summary>
    public object Source { get; set; }
}
