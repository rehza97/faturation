using System;

namespace Facturation.Core.Domain.Stock;

/// <summary>The kinds of stock movement. Later features add sale, return and stocktake kinds to the same ledger.</summary>
public enum StockMovementKind
{
    /// <summary>Goods arrived (a delivery). Always a positive quantity.</summary>
    Receipt,

    /// <summary>A correction by a manager. Signed, never zero, always with a reason.</summary>
    Adjustment,

    /// <summary>Goods handed over in a sale. Always a negative quantity, linked to the invoice.</summary>
    Sale,

    /// <summary>The quantity an article starts with.</summary>
    Opening,

    /// <summary>Goods a client brought back, or goods sent back to a supplier. Signed.</summary>
    Return,

    /// <summary>The opposite of an earlier movement, when its document is cancelled. Signed.</summary>
    Cancellation,
}

/// <summary>
/// The rules for moving stock. Quantities are whole numbers scaled by 1000 (2,5 kg is 2500), so adding is exact and there is no rounding (test E14).
/// All arithmetic is checked: a result too large is refused, never wrapped around (test E15).
/// </summary>
public static class StockRules
{
    /// <summary>The quantity is zero, or larger than one movement may carry.</summary>
    public const string InvalidQuantity = "invalid_quantity";

    /// <summary>A correction was sent without a reason.</summary>
    public const string ReasonRequired = "reason_required";

    /// <summary>The resulting stock would be absurdly large.</summary>
    public const string QuantityOverflow = "quantity_overflow";

    /// <summary>The movement would take stock below zero and the shop does not allow that.</summary>
    public const string StockWouldGoNegative = "stock_would_go_negative";

    /// <summary>The product is a service: it has no stock.</summary>
    public const string ItemNotTracked = "item_not_tracked";

    /// <summary>The scale: 1000 means three decimals.</summary>
    public const long Scale = 1000;

    /// <summary>The largest quantity one movement may carry: 1 000 000 units.</summary>
    public const long MaxMovementScaled = 1_000_000 * Scale;

    /// <summary>The largest stock a product may hold, in either direction: 1 000 000 000 units.</summary>
    public const long MaxBalanceScaled = 1_000_000_000 * Scale;

    /// <summary>The longest reason text.</summary>
    public const int MaxReasonLength = 200;

    /// <summary>Checks a delivery: the quantity must be positive.</summary>
    public static string CheckReceipt(long quantityScaled)
    {
        return quantityScaled <= 0 || quantityScaled > MaxMovementScaled ? InvalidQuantity : null;
    }

    /// <summary>Checks a correction: signed and never zero, within the movement limit, with a reason.</summary>
    public static string CheckAdjustment(long signedQuantityScaled, string reason)
    {
        if (signedQuantityScaled == 0 || signedQuantityScaled > MaxMovementScaled || signedQuantityScaled < -MaxMovementScaled)
        {
            return InvalidQuantity;
        }

        return string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxReasonLength ? ReasonRequired : null;
    }

    /// <summary>
    /// Works out the stock after a movement. Returns an error code and no new balance when the result is too large or (if the policy says so)
    /// below zero.
    /// </summary>
    public static string Apply(long balanceScaled, long signedQuantityScaled, StockSettings settings, out long newBalance)
    {
        newBalance = balanceScaled;
        long result;
        try
        {
            result = checked(balanceScaled + signedQuantityScaled);
        }
        catch (OverflowException)
        {
            return QuantityOverflow;
        }

        if (result > MaxBalanceScaled || result < -MaxBalanceScaled)
        {
            return QuantityOverflow;
        }

        if (result < 0 && !settings.AllowNegativeStock)
        {
            return StockWouldGoNegative;
        }

        newBalance = result;
        return null;
    }
}
