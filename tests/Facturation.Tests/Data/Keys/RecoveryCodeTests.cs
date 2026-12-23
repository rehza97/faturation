using System.Linq;
using Facturation.Data.Keys;
using Xunit;

namespace Facturation.Tests.Data.Keys;

/// <summary>The code the owner writes on paper must survive a round trip and catch typing mistakes.</summary>
public class RecoveryCodeTests
{
    [Fact]
    public void A_code_reads_back_to_the_same_secret()
    {
        var secret = RecoveryCode.NewSecret();

        Assert.True(RecoveryCode.TryParse(RecoveryCode.Format(secret), out var parsed));
        Assert.Equal(secret, parsed);
    }

    [Fact]
    public void Case_dashes_and_spaces_do_not_matter()
    {
        var secret = RecoveryCode.NewSecret();
        var typed = RecoveryCode.Format(secret).ToLowerInvariant().Replace("-", "  ");

        Assert.True(RecoveryCode.TryParse(typed, out var parsed));
        Assert.Equal(secret, parsed);
    }

    [Fact]
    public void E58_one_wrong_character_is_caught_by_the_check_group()
    {
        var code = RecoveryCode.Format(RecoveryCode.NewSecret());
        var firstLetter = code.IndexOf(code.First(char.IsLetter));
        var changed = code.ToCharArray();
        changed[firstLetter] = changed[firstLetter] == 'A' ? 'B' : 'A';

        Assert.False(RecoveryCode.TryParse(new string(changed), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-EFGH")]
    [InlineData("0000-0000-0000-0000-0000-0000-0000-0000-0000-0000-0000-0000-0000-0000")]
    public void Garbage_is_refused(string typed)
    {
        Assert.False(RecoveryCode.TryParse(typed, out _));
    }

    [Fact]
    public void A_code_is_52_secret_characters_plus_4_check_characters_in_groups_of_4()
    {
        var parts = RecoveryCode.Format(RecoveryCode.NewSecret()).Split('-');

        Assert.Equal(14, parts.Length);
        Assert.All(parts, part => Assert.Equal(4, part.Length));
    }

    [Fact]
    public void Two_new_secrets_differ()
    {
        Assert.NotEqual(RecoveryCode.NewSecret(), RecoveryCode.NewSecret());
    }
}
