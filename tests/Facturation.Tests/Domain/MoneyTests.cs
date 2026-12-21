using System;
using Facturation.Core;
using Xunit;

namespace Facturation.Tests.Domain;

public class MoneyTests
{
    [Fact]
    public void Adding_amounts_is_exact()
    {
        Assert.Equal(new Money(1000), new Money(300) + new Money(700));
    }

    [Fact]
    public void E15_amount_overflow_is_rejected_not_wrapped()
    {
        Assert.Throws<OverflowException>(() => new Money(long.MaxValue) + new Money(1));
    }
}
