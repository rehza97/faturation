using Facturation.Service.Security;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>The stored hash must verify the right secret, refuse everything else, and never contain the secret.</summary>
public class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new(1000);

    [Fact]
    public void The_right_secret_verifies_and_a_wrong_one_does_not()
    {
        var stored = _hasher.Hash("correct-horse");

        Assert.True(_hasher.Verify("correct-horse", stored));
        Assert.False(_hasher.Verify("correct-horsE", stored));
        Assert.False(_hasher.Verify(string.Empty, stored));
        Assert.False(_hasher.Verify(null, stored));
    }

    [Fact]
    public void The_same_secret_gives_a_different_text_every_time_because_the_salt_is_random()
    {
        Assert.NotEqual(_hasher.Hash("same"), _hasher.Hash("same"));
    }

    [Fact]
    public void The_stored_text_does_not_contain_the_secret()
    {
        Assert.DoesNotContain("correct-horse", _hasher.Hash("correct-horse"));
    }

    [Fact]
    public void A_hash_made_with_fewer_rounds_still_verifies_but_is_flagged_for_remaking()
    {
        var old = new PasswordHasher(100).Hash("secret-1");

        Assert.True(_hasher.Verify("secret-1", old));
        Assert.True(_hasher.NeedsRehash(old));
        Assert.False(_hasher.NeedsRehash(_hasher.Hash("secret-1")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plain-text-password")]
    [InlineData("pbkdf2-sha256$abc$AAAA$AAAA")]
    [InlineData("pbkdf2-sha256$1000$not base64$also not")]
    [InlineData("pbkdf2-sha256$99999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("other$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void Damaged_or_unknown_stored_text_never_matches_and_never_throws(string stored)
    {
        Assert.False(_hasher.Verify("anything", stored));
        Assert.True(_hasher.NeedsRehash(stored));
    }

    [Fact]
    public void A_changed_byte_in_the_stored_hash_fails_verification()
    {
        var stored = _hasher.Hash("secret-1");
        var last = stored[stored.Length - 3];
        var tampered = stored.Substring(0, stored.Length - 3) + (last == 'A' ? 'B' : 'A') + stored.Substring(stored.Length - 2);

        Assert.False(_hasher.Verify("secret-1", tampered));
    }
}
