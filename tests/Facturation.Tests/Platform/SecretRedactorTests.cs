using Facturation.Platform.Reporting;
using Xunit;

namespace Facturation.Tests.Platform;

public class SecretRedactorTests
{
    [Theory]
    [InlineData("password")]
    [InlineData("apiKey")]
    [InlineData("pairing_code")]
    [InlineData("ActivationSecret")]
    [InlineData("recovery-key")]
    [InlineData("Authorization")]
    public void Secret_looking_field_names_are_detected(string name) => Assert.True(SecretRedactor.IsSecretName(name));

    [Theory]
    [InlineData("customer")]
    [InlineData("phone")]
    [InlineData("amount")]
    [InlineData("invoiceNumber")]
    [InlineData("keyboard")]
    public void Ordinary_field_names_are_kept(string name) => Assert.False(SecretRedactor.IsSecretName(name));

    [Fact]
    public void Text_secrets_are_hidden_but_personal_values_are_kept()
    {
        var cleaned = SecretRedactor.RedactText("Pay failed password=hunter2 token: 'abc 123' for Karim B. phone 0555123456 amount 12500");
        Assert.DoesNotContain("hunter2", cleaned);
        Assert.DoesNotContain("abc 123", cleaned);
        Assert.Contains("Karim B.", cleaned);
        Assert.Contains("0555123456", cleaned);
        Assert.Contains("12500", cleaned);
        Assert.Contains("password=[redacted]", cleaned);
    }

    [Fact]
    public void Bearer_tokens_and_unlabelled_activation_keys_are_hidden()
    {
        var key = "3f2504e0-4f89-41d3-9a0c-0305e82c3301.AbCdEfGhIjKlMnOpQrSt";
        var cleaned = SecretRedactor.RedactText("Authorization failed: Bearer eyJhbGciOi.payload.sig while activating " + key);
        Assert.DoesNotContain("eyJhbGciOi", cleaned);
        Assert.DoesNotContain("AbCdEfGhIjKlMnOpQrSt", cleaned);
    }

    [Fact]
    public void Clean_cuts_to_the_limit_after_redacting()
    {
        Assert.Equal(10, SecretRedactor.Clean(new string('x', 50), 10).Length);
        Assert.Equal(string.Empty, SecretRedactor.Clean(null, 10));
    }
}
