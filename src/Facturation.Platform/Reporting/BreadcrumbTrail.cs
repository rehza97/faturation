using System.Collections.Generic;
using Facturation.Platform.Time;

namespace Facturation.Platform.Reporting;

/// <summary>Remembers the last <see cref="Capacity"/> user steps in memory. Older steps fall off the front. Safe to call from any thread.</summary>
public sealed class BreadcrumbTrail
{
    /// <summary>How many steps are kept (the server accepts at most this many).</summary>
    public const int Capacity = 20;

    private readonly IClock _clock;
    private readonly Queue<Breadcrumb> _steps = new();
    private readonly object _lock = new();

    /// <summary>Creates an empty trail.</summary>
    public BreadcrumbTrail(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>Records a step, e.g. <c>Add("screen", "Invoices")</c>.</summary>
    public void Add(string type, string name)
    {
        var step = new Breadcrumb
        {
            Time = _clock.UtcNow,
            Type = SecretRedactor.Clean(type, 20),
            Name = SecretRedactor.Clean(name, 200),
        };
        lock (_lock)
        {
            _steps.Enqueue(step);
            while (_steps.Count > Capacity)
            {
                _steps.Dequeue();
            }
        }
    }

    /// <summary>A copy of the current steps, oldest first.</summary>
    public List<Breadcrumb> Snapshot()
    {
        lock (_lock)
        {
            return new List<Breadcrumb>(_steps);
        }
    }
}
