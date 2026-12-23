using Facturation.Platform.Formatting;
using Xunit;

namespace Facturation.Tests.Platform;

public class InputParserTests
{
    [Theory]
    [InlineData("1250", 125000L)]
    [InlineData("1 250,50", 125050L)]
    [InlineData("1\u00A0250,5", 125050L)]
    [InlineData("1\u202F250.50", 125050L)]
    [InlineData("0,05", 5L)]
    [InlineData(",5", 50L)]
    [InlineData("5,", 500L)]
    [InlineData("0", 0L)]
    [InlineData("  12,30  ", 1230L)]
    public void Money_is_read_digit_by_digit(string text, long expected)
    {
        Assert.True(InputParser.TryParseMoney(text, out var minor));
        Assert.Equal(expected, minor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("12a")]
    [InlineData("1,2,3")]
    [InlineData("12,345")]
    [InlineData("-5")]
    [InlineData(",")]
    [InlineData("1e5")]
    [InlineData("1 000 000 000 000 000")]
    [InlineData("99999999999999999999")]
    public void Anything_else_is_refused_and_gives_zero(string text)
    {
        Assert.False(InputParser.TryParseMoney(text, out var minor));
        Assert.Equal(0, minor);
    }

    [Theory]
    [InlineData("2,5", false, 2500L)]
    [InlineData("0,125", false, 125L)]
    [InlineData("10", false, 10000L)]
    [InlineData("-2,5", true, -2500L)]
    [InlineData("\u22122", true, -2000L)]
    [InlineData("3", true, 3000L)]
    public void Quantities_have_three_decimals_and_may_be_negative_only_when_allowed(string text, bool allowNegative, long expected)
    {
        Assert.True(InputParser.TryParseQuantity(text, allowNegative, out var scaled));
        Assert.Equal(expected, scaled);
    }

    [Fact]
    public void A_negative_quantity_is_refused_when_not_allowed_and_four_decimals_never()
    {
        Assert.False(InputParser.TryParseQuantity("-1", false, out _));
        Assert.False(InputParser.TryParseQuantity("1,2345", true, out _));
    }

    [Theory]
    [InlineData("19", 1900L)]
    [InlineData("5,5", 550L)]
    [InlineData("0", 0L)]
    [InlineData("19,25", 1925L)]
    public void Percentages_have_two_decimals(string text, long expected)
    {
        Assert.True(InputParser.TryParsePercent(text, out var scaled));
        Assert.Equal(expected, scaled);
        Assert.False(InputParser.TryParsePercent("19,255", out _));
    }

    [Theory]
    [InlineData(125050L, 2, "1250,50")]
    [InlineData(5L, 2, "0,05")]
    [InlineData(0L, 2, "0,00")]
    [InlineData(-2500L, 3, "-2,500")]
    [InlineData(7L, 0, "7")]
    public void Plain_formatting_pads_the_decimals(long value, int decimals, string expected)
    {
        Assert.Equal(expected, InputParser.FormatPlain(value, decimals));
    }

    [Theory]
    [InlineData(2500L, "2,5")]
    [InlineData(10000L, "10")]
    [InlineData(-125L, "-0,125")]
    [InlineData(0L, "0")]
    [InlineData(1L, "0,001")]
    [InlineData(long.MinValue, "-9223372036854775,808")]
    public void Quantities_show_without_useless_zeros(long scaled, string expected)
    {
        Assert.Equal(expected, InputParser.FormatQuantity(scaled));
    }

    [Theory]
    [InlineData(1900L, "19")]
    [InlineData(550L, "5,5")]
    [InlineData(0L, "0")]
    public void Percentages_show_without_useless_zeros(long scaled, string expected)
    {
        Assert.Equal(expected, InputParser.FormatPercent(scaled));
    }

    [Theory]
    [InlineData(125050L)]
    [InlineData(1L)]
    [InlineData(99_999_999_999_999L)]
    public void What_is_shown_can_be_typed_back_unchanged(long minor)
    {
        Assert.True(InputParser.TryParseMoney(InputParser.FormatPlain(minor, 2), out var back));
        Assert.Equal(minor, back);
    }
}
