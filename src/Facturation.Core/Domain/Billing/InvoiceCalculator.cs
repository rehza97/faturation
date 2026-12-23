using System;
using System.Collections.Generic;

namespace Facturation.Core.Domain.Billing;

/// <summary>The amounts of one invoice line, worked out by the service (the screen only shows them).</summary>
public sealed class CalculatedLine
{
    /// <summary>What the customer pays for this line, tax included, in centimes.</summary>
    public long TotalMinor { get; set; }

    /// <summary>The tax contained in <see cref="TotalMinor"/>, in centimes.</summary>
    public long TaxMinor { get; set; }
}

/// <summary>The amounts of a whole invoice.</summary>
public sealed class InvoiceTotals
{
    /// <summary>One entry per requested line, in the same order.</summary>
    public List<CalculatedLine> Lines { get; set; } = new();

    /// <summary>What the customer pays, tax included: the sum of the line totals.</summary>
    public long TotalMinor { get; set; }

    /// <summary>The tax contained in the total: the sum of the line taxes.</summary>
    public long TaxMinor { get; set; }

    /// <summary>The total before tax: <see cref="TotalMinor"/> minus <see cref="TaxMinor"/>.</summary>
    public long SubtotalMinor => TotalMinor - TaxMinor;
}

/// <summary>
/// Exact invoice arithmetic (tests E13 E14 E15). Prices include tax (TTC). For each line:
/// <c>total = round_half_up(quantity x price)</c> and <c>tax = round_half_up(total x rate / (100 % + rate))</c>; the invoice total and tax are the sums of the
/// rounded lines, so what is printed always adds up. Uses <see cref="decimal"/> (28 digits, exact for these sizes), never floating point,
/// and refuses anything over the limits instead of wrapping around. The rounding rule is still to be confirmed with the accountant.
/// </summary>
public static class InvoiceCalculator
{
    /// <summary>
    /// Works out every line and the totals. Returns null and sets <paramref name="error"/> when a rule is broken
    /// (bad lines first, then <see cref="InvoiceRules.TotalOverflow"/> when a line or the invoice is above the amount limit).
    /// </summary>
    public static InvoiceTotals Calculate(IReadOnlyList<InvoiceLineInput> lines, out string error)
    {
        error = InvoiceRules.CheckLines(lines);
        if (error != null)
        {
            return null;
        }

        var totals = new InvoiceTotals();
        decimal total = 0;
        decimal tax = 0;
        foreach (var line in lines)
        {
            var lineTotal = RoundHalfUp((decimal)line.QuantityScaled * line.UnitPriceMinor / InvoiceRules.QuantityScale);
            if (lineTotal > InvoiceRules.MaxAmountMinor)
            {
                error = InvoiceRules.TotalOverflow;
                return null;
            }

            var lineTax = RoundHalfUp(lineTotal * line.TaxRateScaled / (10_000m + line.TaxRateScaled));
            totals.Lines.Add(new CalculatedLine { TotalMinor = (long)lineTotal, TaxMinor = (long)lineTax });
            total += lineTotal;
            tax += lineTax;
            if (total > InvoiceRules.MaxAmountMinor)
            {
                error = InvoiceRules.TotalOverflow;
                return null;
            }
        }

        totals.TotalMinor = (long)total;
        totals.TaxMinor = (long)tax;
        return totals;
    }

    private static decimal RoundHalfUp(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
