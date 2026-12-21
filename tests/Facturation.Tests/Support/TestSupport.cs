using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Platform.Logging;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;

namespace Facturation.Tests.Support;

/// <summary>A clock the test controls. Starts at a fixed moment so results never depend on when the test runs.</summary>
public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>A new empty folder for one test.</summary>
public static class TempFolder
{
    public static string Create()
    {
        var path = Path.Combine(Path.GetTempPath(), "facturation-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

/// <summary>A cloud that answers with scripted results and remembers what it was sent.</summary>
public sealed class FakeTransport : IReportTransport
{
    private readonly Queue<SendResult> _script = new();
    private int _sent;

    public SendResult Default { get; set; } = SendResult.Accepted;

    public List<string> Received { get; } = new();

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public int SendCount => _sent;

    public void Script(params SendResult[] results)
    {
        foreach (var result in results)
        {
            _script.Enqueue(result);
        }
    }

    public async Task<SendResult> SendAsync(string json, CancellationToken cancellation)
    {
        Interlocked.Increment(ref _sent);
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellation);
        }

        lock (Received)
        {
            Received.Add(json);
        }

        return _script.Count > 0 ? _script.Dequeue() : Default;
    }
}

/// <summary>A log that keeps its messages so tests can check them.</summary>
public sealed class RecordingLog : ILog
{
    public List<string> Lines { get; } = new();

    public void Info(string message) => Lines.Add("INFO " + message);

    public void Warn(string message, Exception exception = null) => Lines.Add("WARN " + message);

    public void Error(string message, Exception exception = null) => Lines.Add("ERROR " + message);
}
