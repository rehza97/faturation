using Facturation.Core;
using Facturation.Core.Security;
using Xunit;

namespace Facturation.Tests.Core;

/// <summary>Owners and managers need a password of 8 or more characters; cashiers a 4 to 6 digit PIN that is not trivially guessable.</summary>
public class CredentialPolicyTests
{
    private readonly CredentialPolicy _policy = new(new SecuritySettings());

    [Theory]
    [InlineData(Role.Owner, "12345678")]
    [InlineData(Role.Manager, "correct horse")]
    [InlineData(Role.Cashier, "7391")]
    [InlineData(Role.Cashier, "839204")]
    [InlineData(Role.Cashier, "13579")]
    public void Acceptable_secrets_pass(Role role, string secret)
    {
        Assert.Null(_policy.Check(role, secret));
    }

    [Theory]
    [InlineData(Role.Owner, "1234567")]
    [InlineData(Role.Manager, "")]
    [InlineData(Role.Manager, null)]
    public void A_password_shorter_than_8_is_refused(Role role, string secret)
    {
        Assert.Equal(CredentialPolicy.TooShort, _policy.Check(role, secret));
    }

    [Theory]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("12a45")]
    [InlineData("12 45")]
    [InlineData("")]
    [InlineData(null)]
    public void A_cashier_pin_must_be_4_to_6_digits(string pin)
    {
        Assert.Equal(CredentialPolicy.PinMustBeDigits, _policy.Check(Role.Cashier, pin));
    }

    [Theory]
    [InlineData("0000")]
    [InlineData("777777")]
    [InlineData("1234")]
    [InlineData("4321")]
    [InlineData("654321")]
    [InlineData("123456")]
    public void An_easy_pin_is_refused(string pin)
    {
        Assert.Equal(CredentialPolicy.PinTooEasy, _policy.Check(Role.Cashier, pin));
    }

    [Theory]
    [InlineData("amine")]
    [InlineData("a.b-c_d")]
    [InlineData("Caissier2")]
    public void Good_usernames_pass(string name)
    {
        Assert.Null(_policy.CheckUsername(name));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData("quote'name")]
    [InlineData("a-very-long-name-that-is-more-than-32-characters")]
    [InlineData("")]
    [InlineData(null)]
    public void Bad_usernames_are_refused(string name)
    {
        Assert.Equal(CredentialPolicy.InvalidUsername, _policy.CheckUsername(name));
    }
}
