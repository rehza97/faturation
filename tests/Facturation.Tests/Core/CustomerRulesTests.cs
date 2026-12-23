using Facturation.Core.Domain.Customers;
using Xunit;

namespace Facturation.Tests.Core;

public class CustomerRulesTests
{
    private static string Check(string name = "Karim B.", string code = null, string phone = null, string address = null, string notes = null) =>
        CustomerRules.Check(name, code, phone, address, notes);

    [Fact]
    public void A_name_alone_is_enough()
    {
        Assert.Null(Check());
        Assert.Null(Check("Karim B.", "C-0001", "0550 12 34 56", "12 rue Didouche, Alger", "paie le vendredi\nfidèle"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tab\there")]
    public void A_missing_or_broken_name_is_refused(string name)
    {
        Assert.Equal(CustomerRules.InvalidName, Check(name));
    }

    [Fact]
    public void Name_length_limit_is_120_after_trimming()
    {
        Assert.Null(Check(new string('a', 120)));
        Assert.Null(Check("  " + new string('a', 120) + "  "));
        Assert.Equal(CustomerRules.InvalidName, Check(new string('a', 121)));
    }

    [Theory]
    [InlineData("C-0001", true)]
    [InlineData("client_7", true)]
    [InlineData("AbC-9", true)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("a b", false)]
    [InlineData("é1", false)]
    [InlineData("a/b", false)]
    public void Codes_hold_letters_digits_dash_and_underscore_only(string code, bool valid)
    {
        Assert.Equal(valid ? null : CustomerRules.InvalidCode, Check(code: code));
    }

    [Fact]
    public void Code_length_limit_is_32()
    {
        Assert.Null(Check(code: new string('a', 32)));
        Assert.Equal(CustomerRules.InvalidCode, Check(code: new string('a', 33)));
    }

    [Theory]
    [InlineData("0550123456", true)]
    [InlineData("+213 550 12 34 56", true)]
    [InlineData("(021) 23-45-67", true)]
    [InlineData("12345", false)]
    [InlineData("123456789012345678901", false)]
    [InlineData("0550-abc-123", false)]
    [InlineData("", false)]
    public void Phones_have_6_to_20_phone_characters(string phone, bool valid)
    {
        Assert.Equal(valid ? null : CustomerRules.InvalidPhone, Check(phone: phone));
    }

    [Fact]
    public void Address_and_notes_have_limits_and_notes_may_have_line_breaks()
    {
        Assert.Null(Check(address: new string('a', 200)));
        Assert.Equal(CustomerRules.InvalidAddress, Check(address: new string('a', 201)));
        Assert.Equal(CustomerRules.InvalidAddress, Check(address: "a\nb"));
        Assert.Null(Check(notes: new string('n', 500)));
        Assert.Equal(CustomerRules.InvalidNotes, Check(notes: new string('n', 501)));
        Assert.Equal(CustomerRules.InvalidNotes, Check(notes: "a\u0000b"));
    }

    [Fact]
    public void The_first_problem_found_is_reported_in_field_order()
    {
        Assert.Equal(CustomerRules.InvalidName, CustomerRules.Check("", "bad code", "x", new string('a', 300), null));
        Assert.Equal(CustomerRules.InvalidCode, CustomerRules.Check("ok", "bad code", "x", null, null));
    }

    [Theory]
    [InlineData("C-0001", 1L)]
    [InlineData("c-0007", 7L)]
    [InlineData("C-9999", 9999L)]
    [InlineData("C-10000", 10000L)]
    [InlineData("C-0", 0L)]
    public void NumberOf_reads_the_number_in_an_automatic_style_code(string code, long expected)
    {
        Assert.Equal(expected, CustomerRules.NumberOf(code));
    }

    [Theory]
    [InlineData("KARIM")]
    [InlineData("C-abc")]
    [InlineData("C-")]
    [InlineData("C--5")]
    [InlineData("C-+5")]
    [InlineData("X-0099")]
    [InlineData(null)]
    [InlineData("C-99999999999999999999")]
    [InlineData("C-9223372036854775807")]
    [InlineData("C-1000000000000")]
    public void NumberOf_ignores_hand_typed_codes_and_absurdly_large_numbers_instead_of_overflowing(string code)
    {
        Assert.Null(CustomerRules.NumberOf(code));
    }

    [Theory]
    [InlineData(1L, "C-0001")]
    [InlineData(42L, "C-0042")]
    [InlineData(9999L, "C-9999")]
    [InlineData(10000L, "C-10000")]
    public void FormatCode_uses_at_least_four_digits(long number, string expected)
    {
        Assert.Equal(expected, CustomerRules.FormatCode(number));
    }
}
