using System;
using System.Collections.Generic;

namespace Facturation.Service.Security;

/// <summary>
/// Slows down guessing over many names on this PC: the lockout counts per account only. After too many wrong answers in a short time, everybody
/// waits until the oldest of them is long enough ago. It is kept in memory: a restart of the service clears it, the account lockouts stay.
/// </summary>
internal sealed class AttemptThrottle
{
    private readonly int _most;
    private readonly TimeSpan _window;
    private readonly Queue<DateTimeOffset> _wrong = new();
    private readonly object _lock = new();

    /// <summary>Creates the throttle.</summary>
    /// <param name="most">How many wrong answers are allowed within the window.</param>
    /// <param name="window">The window.</param>
    public AttemptThrottle(int most, TimeSpan window)
    {
        _most = most;
        _window = window;
    }

    /// <summary>How long to wait before trying again; zero when nothing stands in the way.</summary>
    internal TimeSpan WaitAt(DateTimeOffset now)
    {
        lock (_lock)
        {
            while (_wrong.Count > 0 && now - _wrong.Peek() >= _window)
            {
                _wrong.Dequeue();
            }

            return _wrong.Count < _most ? TimeSpan.Zero : _wrong.Peek() + _window - now;
        }
    }

    /// <summary>Notes a wrong answer.</summary>
    internal void Note(DateTimeOffset now)
    {
        lock (_lock)
        {
            _wrong.Enqueue(now);
        }
    }
}
