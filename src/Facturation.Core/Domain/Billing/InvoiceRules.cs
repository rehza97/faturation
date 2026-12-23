using System;
using System.Collections.Generic;
using System.Globalization;

namespace Facturation.Core.Domain.Billing;

/// <summary>How a payment was made. Cash is the only one that touches the drawer.</summary>
public enum PaymentMethod
{
    /// <summary>Banknotes and coins. Posts a movement in the open drawer session.</summary>
    Cash,

    /// <summary>Bank card.</summary>
    Card,

    /// <summary>Bank transfer or cheque.</summary>
    Bank,
}

/// <summary>One line the screen wants to sell: which product, how much, and the price the screen showed.</summary>
public sealed class InvoiceLineInput
{
    /// <summary>The product.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The quantity times 1000 (2,5 is 2500).</summary>
    public long QuantityScaled { get; set; }

    /// <summary>The tax-inclusive unit price in centimes.</summary>
    public long UnitPriceMinor { get; set; }

    /// <summary>The tax rate times 100 (19 % is 1900).</summary>
    public long TaxRateScaled { get; set; }
}

/// <summary>One payment the person took: a method and an amount in centimes.</summary>
public sealed class PaymentInput
{
    /// <summary>The method.</summary>
    public PaymentMethod Method { get; set; }

    /// <summary>The amount in centimes, more than zero.</summary>
    public long AmountMinor { get; set; }
}

/// <summary>
/// The rules every invoice must obey before anything is written: how many lines, how big, what may be paid and by whom.
/// Pure functions with no database, so the service and the tests use exactly the same checks.
/// Prices include tax (TTC); quantities are times 1000; tax rates are times 100.
/// </summary>
public static class InvoiceRules
{
    /// <summary>No lines, too many lines, or a line with a bad product.</summary>
    public const string InvalidLines = "invalid_lines";

    /// <summary>A quantity is zero, negative or above the limit (test E13).</summary>
    public const string InvalidQuantity = "invalid_quantity";

    /// <summary>A price is negative or above the limit.</summary>
    public const string InvalidPrice = "invalid_price";

    /// <summary>A tax rate is negative or above 100 %.</summary>
    public const string InvalidTaxRate = "invalid_tax_rate";

    /// <summary>A line or the whole invoice is above the amount limit (test E15).</summary>
    public const string TotalOverflow = "total_overflow";

    /// <summary>A payment has an unknown method or an amount that is not above zero.</summary>
    public const string PaymentInvalid = "payment_invalid";

    /// <summary>The payments add up to more than the invoice total (change and credit are not built yet).</summary>
    public const string Overpaid = "overpaid";

    /// <summary>The invoice is not fully paid and no customer is named (test E23).</summary>
    public const string UnpaidNeedsCustomer = "unpaid_needs_customer";

    /// <summary>Most lines on one invoice.</summary>
    public const int MaxLines = 200;

    /// <summary>Most payments on one invoice.</summary>
    public const int MaxPayments = 10;

    /// <summary>The scale of quantities: 1000 means three decimals.</summary>
    public const long QuantityScale = 1000;

    /// <summary>Largest quantity on one line: 1 000 000 units.</summary>
    public const long MaxQuantityScaled = 1_000_000 * QuantityScale;

    /// <summary>Largest unit price, the same limit as the catalogue: 1 000 000 000,00 DA in centimes.</summary>
    public const long MaxUnitPriceMinor = 100_000_000_000;

    /// <summary>Largest amount for one line, one payment or a whole invoice: 1 000 000 000,00 DA in centimes (far below the point where sums could overflow).</summary>
    public const long MaxAmountMinor = 100_000_000_000;

    /// <summary>Highest tax rate: 100 % times 100.</summary>
    public const long MaxTaxRateScaled = 10_000;

    /// <summary>Returns the first problem with the requested lines, or null. Does not look at amounts (see <see cref="InvoiceCalculator"/>).</summary>
    public static string CheckLines(IReadOnlyList<InvoiceLineInput> lines)
    {
        if (lines == null || lines.Count == 0 || lines.Count > MaxLines)
        {
            return InvalidLines;
        }

        foreach (var line in lines)
        {
            if (line == null || line.ItemId == Guid.Empty)
            {
                return InvalidLines;
            }

            if (line.QuantityScaled <= 0 || line.QuantityScaled > MaxQuantityScaled)
            {
                return InvalidQuantity;
            }

            if (line.UnitPriceMinor < 0 || line.UnitPriceMinor > MaxUnitPriceMinor)
            {
                return InvalidPrice;
            }

            if (line.TaxRateScaled < 0 || line.TaxRateScaled > MaxTaxRateScaled)
            {
                return InvalidTaxRate;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the first problem with the payments of an invoice of <paramref name="totalMinor"/>, or null.
    /// An invoice that is not fully paid needs a named customer (E23); paying more than the total is refused.
    /// </summary>
    public static string CheckPayments(long totalMinor, IReadOnlyList<PaymentInput> payments, bool hasCustomer, out long paidMinor)
    {
        paidMinor = 0;
        payments ??= new List<PaymentInput>();
        if (payments.Count > MaxPayments)
        {
            return PaymentInvalid;
        }

        foreach (var payment in payments)
        {
            if (payment == null || !Enum.IsDefined(typeof(PaymentMethod), payment.Method) || payment.AmountMinor <= 0 || payment.AmountMinor > MaxAmountMinor)
            {
                return PaymentInvalid;
            }

            paidMinor += payment.AmountMinor; // at most 10 payments of at most 1e11: cannot overflow
        }

        if (paidMinor > totalMinor)
        {
            return Overpaid;
        }

        return paidMinor < totalMinor && !hasCustomer ? UnpaidNeedsCustomer : null;
    }

    /// <summary>Writes an invoice number the way it is printed: the year, a dash and the number with at least 6 digits, for example <c>2026-000123</c>.</summary>
    public static string FormatNumber(int year, long number) =>
        year.ToString("D4", CultureInfo.InvariantCulture) + "-" + number.ToString("D6", CultureInfo.InvariantCulture);
}
