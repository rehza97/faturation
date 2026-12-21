using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Facturation.Platform.Reporting;
using Xunit;

namespace Facturation.Tests.Platform;

public class FingerprintTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception ThrowFromA(string message)
    {
        try { throw new InvalidOperationException(message); }
        catch (Exception ex) { return ex; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Exception ThrowFromB(string message)
    {
        try { throw new InvalidOperationException(message); }
        catch (Exception ex) { return ex; }
    }

    [Fact]
    public void The_same_bug_with_different_messages_gets_the_same_fingerprint()
    {
        Assert.Equal(Fingerprint.For("ui", ThrowFromA("customer 12 not found")), Fingerprint.For("ui", ThrowFromA("customer 99 not found")));
    }

    [Fact]
    public void A_different_place_or_kind_gets_a_different_fingerprint()
    {
        Assert.NotEqual(Fingerprint.For("ui", ThrowFromA("x")), Fingerprint.For("ui", ThrowFromB("x")));
        Assert.NotEqual(Fingerprint.For("ui", ThrowFromA("x")), Fingerprint.For("service", ThrowFromA("x")));
    }

    [Fact]
    public void Fingerprints_have_the_shape_the_server_accepts()
    {
        Assert.Matches(new Regex("^[0-9a-f]{32}$"), Fingerprint.For("ui", ThrowFromA("x")));
        Assert.Matches(new Regex("^[0-9a-f]{32}$"), Fingerprint.ForUserReport());
    }
}
