using Facturation.Core.Domain.Catalog;
using Facturation.Core.Domain.Stock;
using Xunit;

namespace Facturation.Tests.Core;

public class CatalogRulesTests
{
    [Fact]
    public void A_normal_product_is_valid_and_codes_are_optional()
    {
        Assert.Null(CatalogRules.Check("Lait 1L", "LAIT-1", "6130000000011", 12000, 1900));
        Assert.Null(CatalogRules.Check("Livraison", null, null, 0, 0));
        Assert.Null(CatalogRules.Check("Max", null, null, CatalogRules.MaxPriceMinor, CatalogRules.MaxTaxRateScaled));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\nlabel")]
    public void A_missing_or_control_character_label_is_refused(string label)
    {
        Assert.Equal(CatalogRules.InvalidLabel, CatalogRules.Check(label, null, null, 100, 0));
    }

    [Fact]
    public void Lengths_are_limited()
    {
        Assert.Equal(CatalogRules.InvalidLabel, CatalogRules.Check(new string('a', 121), null, null, 100, 0));
        Assert.Null(CatalogRules.Check(new string('a', 120), null, null, 100, 0));
        Assert.Equal(CatalogRules.InvalidSku, CatalogRules.Check("x", new string('a', 65), null, 100, 0));
        Assert.Equal(CatalogRules.InvalidBarcode, CatalogRules.Check("x", null, new string('1', 65), 100, 0));
        Assert.Equal(CatalogRules.InvalidSku, CatalogRules.Check("x", "  ", null, 100, 0)); // present but blank
    }

    [Theory]
    [InlineData(-1L, 0L)]
    [InlineData(CatalogRules.MaxPriceMinor + 1, 0L)]
    [InlineData(long.MaxValue, 0L)]
    public void Impossible_prices_are_refused_without_overflow(long price, long tax)
    {
        Assert.Equal(CatalogRules.InvalidPrice, CatalogRules.Check("x", null, null, price, tax));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(CatalogRules.MaxTaxRateScaled + 1)]
    public void Tax_rates_outside_zero_to_one_hundred_percent_are_refused(long tax)
    {
        Assert.Equal(CatalogRules.InvalidTaxRate, CatalogRules.Check("x", null, null, 100, tax));
    }
}

public class StockRulesTests
{
    private static readonly StockSettings Allow = new() { AllowNegativeStock = true };
    private static readonly StockSettings Forbid = new() { AllowNegativeStock = false };

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    [InlineData(StockRules.MaxMovementScaled + 1)]
    public void A_receipt_must_be_positive_and_within_the_limit(long quantity)
    {
        Assert.Equal(StockRules.InvalidQuantity, StockRules.CheckReceipt(quantity));
    }

    [Fact]
    public void A_valid_receipt_is_accepted()
    {
        Assert.Null(StockRules.CheckReceipt(1));
        Assert.Null(StockRules.CheckReceipt(StockRules.MaxMovementScaled));
    }

    [Fact]
    public void A_correction_needs_a_non_zero_quantity_and_a_reason()
    {
        Assert.Equal(StockRules.InvalidQuantity, StockRules.CheckAdjustment(0, "x"));
        Assert.Equal(StockRules.InvalidQuantity, StockRules.CheckAdjustment(StockRules.MaxMovementScaled + 1, "x"));
        Assert.Equal(StockRules.InvalidQuantity, StockRules.CheckAdjustment(long.MinValue, "x"));
        Assert.Equal(StockRules.ReasonRequired, StockRules.CheckAdjustment(-1000, null));
        Assert.Equal(StockRules.ReasonRequired, StockRules.CheckAdjustment(-1000, "   "));
        Assert.Equal(StockRules.ReasonRequired, StockRules.CheckAdjustment(-1000, new string('x', 201)));
        Assert.Null(StockRules.CheckAdjustment(-1000, "casse"));
        Assert.Null(StockRules.CheckAdjustment(1000, "trouvé"));
    }

    [Fact]
    public void E14_fractional_quantities_add_exactly()
    {
        Assert.Null(StockRules.Apply(2500, 125, Allow, out var balance)); // 2,5 + 0,125
        Assert.Equal(2625, balance);
    }

    [Fact]
    public void Going_below_zero_is_allowed_by_default_and_refused_when_the_policy_says_so()
    {
        Assert.Null(StockRules.Apply(3000, -5000, Allow, out var balance));
        Assert.Equal(-2000, balance);

        Assert.Equal(StockRules.StockWouldGoNegative, StockRules.Apply(3000, -5000, Forbid, out var unchanged));
        Assert.Equal(3000, unchanged);
        Assert.Null(StockRules.Apply(3000, -3000, Forbid, out var zero));
        Assert.Equal(0, zero);
    }

    [Fact]
    public void E15_overflow_is_refused_never_wrapped()
    {
        Assert.Equal(StockRules.QuantityOverflow, StockRules.Apply(long.MaxValue, 1, Allow, out _));
        Assert.Equal(StockRules.QuantityOverflow, StockRules.Apply(long.MinValue, -1, Allow, out _));
        Assert.Equal(StockRules.QuantityOverflow, StockRules.Apply(StockRules.MaxBalanceScaled, 1, Allow, out _));
        Assert.Equal(StockRules.QuantityOverflow, StockRules.Apply(-StockRules.MaxBalanceScaled, -1, Allow, out _));
        Assert.Null(StockRules.Apply(StockRules.MaxBalanceScaled - 5, 5, Allow, out var edge));
        Assert.Equal(StockRules.MaxBalanceScaled, edge);
    }

    [Fact]
    public void The_default_policy_matches_the_owners_decision()
    {
        Assert.True(StockSettings.Default.AllowNegativeStock);
    }
}
