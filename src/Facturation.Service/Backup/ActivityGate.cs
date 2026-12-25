using System;
using System.Threading;

namespace Facturation.Service.Backup;

/// <summary>
/// Lets the requests of the screens through side by side, and lets a restore wait until they are finished and keep new ones out.
/// A request that arrives meanwhile is refused at once instead of waiting.
/// </summary>
public sealed class ActivityGate
{
    private static readonly TimeSpan LongestRequest = TimeSpan.FromMinutes(1);
    private readonly ReaderWriterLockSlim _lock = new();

    /// <summary>Runs one request.</summary>
    /// <param name="request">The work.</param>
    /// <param name="whenClosed">Gives the answer while a restore is running.</param>
    public T Pass<T>(Func<T> request, Func<T> whenClosed)
    {
        if (!_lock.TryEnterReadLock(0))
        {
            return whenClosed();
        }

        try
        {
            return request();
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    /// <summary>Runs <paramref name="work"/> with nothing else going on.</summary>
    /// <exception cref="TimeoutException">A request did not end in time; nothing was run.</exception>
    public void RunAlone(Action work)
    {
        if (!_lock.TryEnterWriteLock(LongestRequest))
        {
            throw new TimeoutException("A request is still running.");
        }

        try
        {
            work();
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }
}
