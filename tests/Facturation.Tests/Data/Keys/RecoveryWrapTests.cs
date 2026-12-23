using System.Security.Cryptography;
using Facturation.Data.Keys;
using Xunit;

namespace Facturation.Tests.Data.Keys;

/// <summary>E58: a wrong code or a damaged recovery file is refused, never half-accepted.</summary>
public class RecoveryWrapTests
{
    private static readonly byte[] Key = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32 };

    [Fact]
    public void The_right_code_gives_the_key_back()
    {
        var secret = RecoveryCode.NewSecret();

        Assert.Equal(Key, RecoveryWrap.Unwrap(RecoveryWrap.Wrap(Key, secret), secret));
    }

    [Fact]
    public void E58_a_wrong_code_is_refused()
    {
        var wrapped = RecoveryWrap.Wrap(Key, RecoveryCode.NewSecret());

        Assert.Throws<CryptographicException>(() => RecoveryWrap.Unwrap(wrapped, RecoveryCode.NewSecret()));
    }

    [Fact]
    public void E58_any_changed_byte_is_refused()
    {
        var secret = RecoveryCode.NewSecret();
        var wrapped = RecoveryWrap.Wrap(Key, secret);
        wrapped[wrapped.Length / 2] ^= 1;

        Assert.Throws<CryptographicException>(() => RecoveryWrap.Unwrap(wrapped, secret));
    }

    [Fact]
    public void A_truncated_file_is_refused()
    {
        Assert.Throws<CryptographicException>(() => RecoveryWrap.Unwrap(new byte[10], RecoveryCode.NewSecret()));
    }

    [Fact]
    public void The_wrapped_bytes_do_not_contain_the_key()
    {
        var wrapped = RecoveryWrap.Wrap(Key, RecoveryCode.NewSecret());

        Assert.DoesNotContain(System.Convert.ToBase64String(Key), System.Convert.ToBase64String(wrapped));
    }
}
