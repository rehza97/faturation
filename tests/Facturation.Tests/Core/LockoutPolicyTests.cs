using System;
using Facturation.Core.Security;
using Xunit;

namespace Facturation.Tests.Core;

/// <summary>E05: a lockout starts at 5 minutes and doubles each time, never beyond 60 minutes.</summary>
public class LockoutPolicyTests
{
    private readonly LockoutPolicy _policy = new(new SecuritySettings());

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(3, 40)]
    [InlineData(4, 60)]
    [InlineData(5, 60)]
    [InlineData(50, 60)]
    public void Each_lockout_doubles_up_to_the_maximum(int previousLockouts, int expectedMinutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), _policy.NextLockout(previousLockouts));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void The_account_locks_at_the_fifth_wrong_answer(int failedInARow, bool expected)
    {
        Assert.Equal(expected, _policy.ShouldLock(failedInARow));
    }
}
