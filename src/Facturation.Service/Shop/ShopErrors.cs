using System;

namespace Facturation.Service.Shop;

/// <summary>The reasons a shop command is refused. Each has a French sentence "Err.code" in the App.</summary>
public static class ShopErrors
{
    /// <summary>The row does not exist in this shop, or was removed.</summary>
    public const string NotFound = "not_found";

    /// <summary>A text is missing or too long, or a number is outside its limits.</summary>
    public const string InvalidField = "invalid_field";

    /// <summary>The reference, barcode, code, name or number is already used.</summary>
    public const string Taken = "already_used";

    /// <summary>The row has operations, so it cannot be removed.</summary>
    public const string InUse = "in_use";

    /// <summary>The document has no line, too many lines, or a line with a bad quantity or price.</summary>
    public const string InvalidLines = "invalid_lines";

    /// <summary>The amounts sent are not the ones the service works out.</summary>
    public const string AmountsDiffer = "amounts_differ";

    /// <summary>There is not enough stock and the settings forbid selling anyway.</summary>
    public const string NotEnoughStock = "not_enough_stock";

    /// <summary>An article sold by the piece has a fraction as quantity.</summary>
    public const string WholeUnits = "whole_units";

    /// <summary>The walk-in client must pay everything at once.</summary>
    public const string UnpaidNeedsClient = "unpaid_needs_customer";

    /// <summary>The settings forbid credit.</summary>
    public const string CreditRefused = "credit_refused";

    /// <summary>The debt would pass the client's limit.</summary>
    public const string CreditLimit = "credit_limit";

    /// <summary>The credit code is missing or wrong.</summary>
    public const string CreditCode = "credit_code_wrong";

    /// <summary>The client's tax numbers are not all filled in.</summary>
    public const string TaxNumbersMissing = "tax_numbers_missing";

    /// <summary>The invoice is too large to be paid in cash.</summary>
    public const string TooMuchCash = "too_much_cash";

    /// <summary>The document is already cancelled, invoiced or delivered.</summary>
    public const string AlreadyDone = "already_done";

    /// <summary>The note is on an invoice: the whole invoice must be cancelled.</summary>
    public const string Invoiced = "note_invoiced";

    /// <summary>Goods of the document came back, so it cannot be cancelled.</summary>
    public const string HasReturns = "has_returns";

    /// <summary>More would come back than was sold or received.</summary>
    public const string TooManyReturned = "too_many_returned";

    /// <summary>There is not enough cash in the till.</summary>
    public const string NotEnoughCash = "not_enough_cash";

    /// <summary>There is not enough money on the bank account and the settings forbid going below.</summary>
    public const string NotEnoughInBank = "not_enough_in_bank";

    /// <summary>The clock shows an earlier year than the last invoice.</summary>
    public const string ClockRollback = "clock_rollback";
}

/// <summary>Stops a shop command. Nothing it wrote is kept.</summary>
internal sealed class ShopRefusal : Exception
{
    /// <summary>Creates the refusal.</summary>
    /// <param name="code">One of <see cref="ShopErrors"/>.</param>
    public ShopRefusal(string code)
        : base(code)
    {
    }

    /// <summary>Refuses unless <paramref name="isTrue"/>.</summary>
    internal static void Unless(bool isTrue, string code)
    {
        if (!isTrue)
        {
            throw new ShopRefusal(code);
        }
    }
}
