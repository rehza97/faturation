using System;

namespace Facturation.Core.Security;

/// <summary>How long an account stays locked after too many wrong answers. Pure arithmetic, no clock and no database.</summary>
public sealed class LockoutPolicy
{
    private readonly SecuritySettings _settings;

    /// <summary>Creates the policy from the shop's security settings.</summary>
    public LockoutPolicy(SecuritySettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// The length of the next lockout. <paramref name="previousLockouts"/> is how many times this account was locked before:
    /// 0 gives the first length (5 minutes), 1 doubles it, and so on up to the maximum (60 minutes).
    /// </summary>
    public TimeSpan NextLockout(int previousLockouts)
    {
        var length = _settings.FirstLockout;
        for (var i = 0; i < previousLockouts && length < _settings.MaxLockout; i++)
        {
            length += length;
        }

        return length < _settings.MaxLockout ? length : _settings.MaxLockout;
    }

    /// <summary>True when <paramref name="failedInARow"/> wrong answers are enough to lock the account.</summary>
    public bool ShouldLock(int failedInARow) => failedInARow >= _settings.LockoutThreshold;
}
