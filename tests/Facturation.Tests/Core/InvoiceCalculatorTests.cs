using System;
using System.Linq;
using Facturation.Core.Domain.Billing;
using Xunit;

namespace Facturation.Tests.Core;

public class InvoiceCalculatorTests
{
    private static InvoiceLineInput Line(long qtyScaled, long priceMinor, long rateScaled = 1900) =>
        new() { ItemId = Guid.NewGuid(), QuantityScaled = qtyScaled, UnitPriceMinor = priceMinor, TaxRateScaled = rateScaled };

    private static InvoiceTotals Calc(params InvoiceLineInput[] lines)
    {
        var totals = InvoiceCalculator.Calculate(lines, out var error);
        Assert.Null(error);
        return totals;
    }

    private static string Error(params InvoiceLineInput[] lines)
    {
        Assert.Null(InvoiceCalculator.Calculate(lines, out var error));
        return error;
    }

    [Fact]
    public void One_unit_at_a_tax_inclusive_price_extracts_the_tax_from_the_price()
    {
        var totals = Calc(Line(1000, 10_000)); // 100,00 DA TTC at 19 %

        Assert.Equal(10_000, totals.TotalMinor);
        Assert.Equal(1_597, totals.TaxMinor); // 10000 x 1900 / 11900 = 1596,64 -> 1597
        Assert.Equal(8_403, totals.SubtotalMinor);
    }

    [Theory]
    [InlineData(1000, 10_000, 1900, 10_000, 1_597)]
    [InlineData(1000, 10_000, 900, 10_000, 826)] // 10000 x 900 / 10900 = 825,69
    [InlineData(1000, 10_000, 0, 10_000, 0)]
    [InlineData(2500, 12_050, 1900, 30_125, 4_810)] // 2,5 x 120,50 = 301,25 ; tax 30125 x 1900 / 11900 = 4810,0
    [InlineData(125, 1_000, 1900, 125, 20)] // 0,125 x 10,00 = 1,25 ; tax 125 x 1900 / 11900 = 19,96
    [InlineData(1, 1_000, 0, 1, 0)] // 0,001 x 10,00 = 0,01
    [InlineData(1, 500, 0, 1, 0)] // 0,001 x 5,00 = 0,005 -> half rounds up to 0,01
    [InlineData(2625, 1_000, 1900, 2_625, 419)] // E14: 2,625 x 10,00 = 26,25 ; tax 2625 x 1900 / 11900 = 419,12
    public void Each_line_is_rounded_half_up_to_the_centime(long qty, long price, long rate, long expectedTotal, long expectedTax)
    {
        var totals = Calc(Line(qty, price, rate));
        Assert.Equal(expectedTotal, totals.TotalMinor);
        Assert.Equal(expectedTax, totals.TaxMinor);
    }

    [Fact]
    public void The_invoice_total_and_tax_are_the_sums_of_the_rounded_lines_so_the_printed_lines_add_up()
    {
        // Three lines of 0,333 x 10,00: each rounds to 3,33 (333 centimes); the total is 9,99, not the exact 9,99 of a rounded sum.
        var totals = Calc(Line(333, 1_000, 900), Line(333, 1_000, 900), Line(333, 1_000, 900));

        Assert.Equal(new long[] { 333, 333, 333 }, totals.Lines.Select(l => l.TotalMinor).ToArray());
        Assert.Equal(999, totals.TotalMinor);
        Assert.Equal(totals.Lines.Sum(l => l.TaxMinor), totals.TaxMinor);
        Assert.Equal(totals.TotalMinor, totals.Lines.Sum(l => l.TotalMinor));
    }

    [Fact]
    public void E14_mixed_tax_rates_keep_each_lines_own_rate()
    {
        var totals = Calc(Line(1000, 11_900, 1900), Line(1000, 10_900, 900), Line(1000, 5_000, 0));

        Assert.Equal(1_900, totals.Lines[0].TaxMinor);
        Assert.Equal(900, totals.Lines[1].TaxMinor);
        Assert.Equal(0, totals.Lines[2].TaxMinor);
        Assert.Equal(27_800, totals.TotalMinor);
        Assert.Equal(2_800, totals.TaxMinor);
        Assert.Equal(25_000, totals.SubtotalMinor);
    }

    [Fact]
    public void A_free_product_is_allowed_and_gives_a_zero_total()
    {
        var totals = Calc(Line(1000, 0));
        Assert.Equal(0, totals.TotalMinor);
        Assert.Equal(0, totals.TaxMinor);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(InvoiceRules.MaxQuantityScaled + 1)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void E13_a_zero_negative_or_huge_quantity_is_refused(long quantity)
    {
        Assert.Equal(InvoiceRules.InvalidQuantity, Error(Line(quantity, 1000)));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(InvoiceRules.MaxUnitPriceMinor + 1)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void A_negative_or_huge_price_is_refused(long price)
    {
        Assert.Equal(InvoiceRules.InvalidPrice, Error(Line(1000, price)));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(10_001L)]
    public void A_tax_rate_outside_0_to_100_percent_is_refused(long rate)
    {
        Assert.Equal(InvoiceRules.InvalidTaxRate, Error(Line(1000, 1000, rate)));
    }

    [Fact]
    public void No_lines_too_many_lines_or_an_empty_product_id_are_refused()
    {
        Assert.Equal(InvoiceRules.InvalidLines, Error());
        Assert.Equal(InvoiceRules.InvalidLines, InvoiceRules.CheckLines(null));
        Assert.Equal(InvoiceRules.InvalidLines, Error(Enumerable.Range(0, 201).Select(_ => Line(1000, 100)).ToArray()));
        Assert.Equal(InvoiceRules.InvalidLines, Error(new InvoiceLineInput { ItemId = Guid.Empty, QuantityScaled = 1000, UnitPriceMinor = 100 }));
        Assert.NotNull(InvoiceCalculator.Calculate(Enumerable.Range(0, 200).Select(_ => Line(1000, 100)).ToArray(), out _));
    }

    [Fact]
    public void E15_one_line_above_the_amount_limit_is_refused_not_wrapped()
    {
        // 1 000 000 units x 1 000 000 000,00 DA = far above the limit.
        Assert.Equal(InvoiceRules.TotalOverflow, Error(Line(InvoiceRules.MaxQuantityScaled, InvoiceRules.MaxUnitPriceMinor)));
        // Exactly the limit is fine: 1 unit at the maximum price.
        Assert.Equal(InvoiceRules.MaxAmountMinor, Calc(Line(1000, InvoiceRules.MaxUnitPriceMinor)).TotalMinor);
    }

    [Fact]
    public void E15_many_lines_that_together_pass_the_limit_are_refused()
    {
        var lines = new[] { Line(1000, InvoiceRules.MaxUnitPriceMinor), Line(1000, 1) };
        Assert.Equal(InvoiceRules.TotalOverflow, Error(lines));
    }

    [Fact]
    public void The_rounded_tax_never_exceeds_the_line_total_and_the_sum_check_holds_over_many_random_lines()
    {
        var rnd = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var lines = Enumerable.Range(0, rnd.Next(1, 8)).Select(_ => Line(rnd.Next(1, 50_000), rnd.Next(0, 5_000_000), new[] { 0L, 550L, 900L, 1900L, 2500L }[rnd.Next(5)])).ToArray();
            var totals = Calc(lines);

            Assert.Equal(totals.Lines.Sum(l => l.TotalMinor), totals.TotalMinor);
            Assert.Equal(totals.Lines.Sum(l => l.TaxMinor), totals.TaxMinor);
            Assert.All(totals.Lines, l => Assert.True(l.TaxMinor >= 0 && l.TaxMinor <= l.TotalMinor));
        }
    }

    [Fact]
    public void Calculating_twice_gives_the_same_answer()
    {
        var lines = new[] { Line(2625, 1_999, 900), Line(333, 7_777, 1900) };
        var a = Calc(lines);
        var b = Calc(lines);
        Assert.Equal(a.TotalMinor, b.TotalMinor);
        Assert.Equal(a.TaxMinor, b.TaxMinor);
    }
}

public class InvoiceRulesTests
{
    private static PaymentInput Pay(PaymentMethod method, long amount) => new() { Method = method, AmountMinor = amount };

    [Fact]
    public void A_fully_paid_sale_is_fine_with_or_without_a_customer_and_split_payments_add_up()
    {
        Assert.Null(InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 10_000) }, false, out var paid));
        Assert.Equal(10_000, paid);
        Assert.Null(InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 4_000), Pay(PaymentMethod.Card, 6_000) }, false, out paid));
        Assert.Equal(10_000, paid);
        Assert.Null(InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Bank, 10_000) }, true, out _));
    }

    [Fact]
    public void E23_an_anonymous_sale_that_is_not_fully_paid_is_refused_but_a_named_customer_may_owe()
    {
        Assert.Equal(InvoiceRules.UnpaidNeedsCustomer, InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 4_000) }, false, out _));
        Assert.Equal(InvoiceRules.UnpaidNeedsCustomer, InvoiceRules.CheckPayments(10_000, new PaymentInput[0], false, out _));
        Assert.Equal(InvoiceRules.UnpaidNeedsCustomer, InvoiceRules.CheckPayments(10_000, null, false, out _));
        Assert.Null(InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 4_000) }, true, out var paid));
        Assert.Equal(4_000, paid);
        Assert.Null(InvoiceRules.CheckPayments(10_000, null, true, out paid));
        Assert.Equal(0, paid);
    }

    [Fact]
    public void A_zero_total_invoice_needs_no_payment_even_without_a_customer()
    {
        Assert.Null(InvoiceRules.CheckPayments(0, null, false, out _));
    }

    [Fact]
    public void Paying_more_than_the_total_is_refused_for_now()
    {
        Assert.Equal(InvoiceRules.Overpaid, InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 10_001) }, true, out _));
        Assert.Equal(InvoiceRules.Overpaid, InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, 6_000), Pay(PaymentMethod.Card, 6_000) }, true, out _));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    [InlineData(InvoiceRules.MaxAmountMinor + 1)]
    public void A_payment_amount_must_be_above_zero_and_within_the_limit(long amount)
    {
        Assert.Equal(InvoiceRules.PaymentInvalid, InvoiceRules.CheckPayments(10_000, new[] { Pay(PaymentMethod.Cash, amount) }, true, out _));
    }

    [Fact]
    public void An_unknown_method_a_null_payment_or_too_many_payments_are_refused()
    {
        Assert.Equal(InvoiceRules.PaymentInvalid, InvoiceRules.CheckPayments(10_000, new[] { Pay((PaymentMethod)99, 100) }, true, out _));
        Assert.Equal(InvoiceRules.PaymentInvalid, InvoiceRules.CheckPayments(10_000, new PaymentInput[] { null }, true, out _));
        var eleven = Enumerable.Range(0, 11).Select(_ => Pay(PaymentMethod.Cash, 1)).ToArray();
        Assert.Equal(InvoiceRules.PaymentInvalid, InvoiceRules.CheckPayments(10_000, eleven, true, out _));
    }

    [Theory]
    [InlineData(2026, 1L, "2026-000001")]
    [InlineData(2026, 123L, "2026-000123")]
    [InlineData(2027, 999_999L, "2027-999999")]
    [InlineData(2027, 1_000_000L, "2027-1000000")]
    public void Numbers_print_with_the_year_and_at_least_six_digits(int year, long number, string expected)
    {
        Assert.Equal(expected, InvoiceRules.FormatNumber(year, number));
    }
}
