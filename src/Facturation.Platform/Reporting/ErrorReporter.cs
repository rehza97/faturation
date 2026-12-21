using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Facturation.Platform.Logging;
using Facturation.Platform.Time;

namespace Facturation.Platform.Reporting;

/// <summary>
/// Turns an exception (or a user's "Signaler un problème") into a clean <see cref="ErrorReport"/> and puts it in the durable
/// <see cref="ReportQueue"/>. Uploading is somebody else's job (<see cref="ReportUploader"/>), so reporting works offline and
/// inside a crash. Reporting NEVER throws: an error while reporting an error must not take the shop down.
/// </summary>
public sealed class ErrorReporter
{
    private const int MaxSamePerWindow = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ReporterInfo _info;
    private readonly ReportQueue _queue;
    private readonly BreadcrumbTrail _trail;
    private readonly ILog _log;
    private readonly IClock _clock;
    private readonly Dictionary<string, List<DateTimeOffset>> _recent = new();
    private readonly object _lock = new();

    /// <summary>Creates a reporter. All parts are passed in so tests can replace them.</summary>
    public ErrorReporter(ReporterInfo info, ReportQueue queue, BreadcrumbTrail trail, ILog log, IClock clock)
    {
        _info = info;
        _queue = queue;
        _trail = trail;
        _log = log;
        _clock = clock;
    }

    /// <summary>
    /// Records an error. <paramref name="kind"/> is one of ui, service, rpc, http, crash. <paramref name="context"/> holds the values
    /// involved in the failing action (customer, amount, command name...); secrets in it are blanked automatically.
    /// </summary>
    public void Report(Exception exception, string kind, IDictionary<string, string> context = null)
    {
        try
        {
            _log.Error("Unhandled " + kind + " error: " + exception.GetType().Name, exception);
            var report = Build(kind, Fingerprint.For(kind, exception), exception.GetType().Name + ": " + exception.Message, exception.ToString(), string.Empty, context);
            Enqueue(report);
        }
        catch (Exception reportingFailure)
        {
            _log.Error("Could not record an error report.", reportingFailure);
        }
    }

    /// <summary>Records what the user typed in "Signaler un problème", with the recent steps and the screen's values.</summary>
    public void ReportUserProblem(string note, IDictionary<string, string> context = null)
    {
        try
        {
            var report = Build("user_report", Fingerprint.ForUserReport(), "Problem reported by the user", string.Empty, note, context);
            Enqueue(report);
        }
        catch (Exception reportingFailure)
        {
            _log.Error("Could not record a user problem report.", reportingFailure);
        }
    }

    private ErrorReport Build(string kind, string fingerprint, string message, string stack, string note, IDictionary<string, string> context)
    {
        var now = _clock.UtcNow;
        var process = Process.GetCurrentProcess();
        return new ErrorReport
        {
            Fingerprint = fingerprint,
            Kind = kind,
            Message = SecretRedactor.Clean(message, ErrorReport.Limits.Message),
            Stack = SecretRedactor.Clean(stack, ErrorReport.Limits.Stack),
            UserNote = SecretRedactor.Clean(note, ErrorReport.Limits.UserNote),
            Breadcrumbs = _trail.Snapshot(),
            Context = CleanContext(context),
            AppVersion = SecretRedactor.Truncate(_info.AppVersion, 40),
            RuntimeVersion = SecretRedactor.Truncate(Environment.Version.ToString(), 40),
            Platform = SecretRedactor.Truncate(_info.Program, 100),
            InstallationId = SecretRedactor.Truncate(_info.InstallationId, 64),
            ShopName = SecretRedactor.Truncate(_info.ShopName, 200),
            OsRelease = SecretRedactor.Truncate(Environment.OSVersion.Version.ToString(), 60),
            UptimeSeconds = (int)Math.Max(0, (now.UtcDateTime - process.StartTime.ToUniversalTime()).TotalSeconds),
            MemoryMegabytes = (int)(Environment.WorkingSet / (1024 * 1024)),
            Locale = SecretRedactor.Truncate(CultureInfo.CurrentUICulture.Name, 20),
            DatabaseSchemaVersion = _info.DatabaseSchemaVersion(),
            OccurredAt = now,
        };
    }

    /// <summary>Secret-named fields are blanked, other values are kept (support needs them), and everything is cut to the server's limits.</summary>
    private static Dictionary<string, string> CleanContext(IDictionary<string, string> context)
    {
        var clean = new Dictionary<string, string>();
        if (context == null)
        {
            return clean;
        }

        foreach (var pair in context)
        {
            if (clean.Count >= ErrorReport.Limits.ContextEntries)
            {
                break;
            }

            var name = SecretRedactor.Truncate(pair.Key, ErrorReport.Limits.ContextName);
            clean[name] = SecretRedactor.IsSecretName(name)
                ? SecretRedactor.Redacted
                : SecretRedactor.Clean(pair.Value, ErrorReport.Limits.ContextValue);
        }

        return clean;
    }

    private void Enqueue(ErrorReport report)
    {
        if (IsFlooding(report.Fingerprint))
        {
            return; // the same error in a loop must not fill the queue
        }

        _queue.Enqueue(JsonSerializer.Serialize(report));
    }

    private bool IsFlooding(string fingerprint)
    {
        var now = _clock.UtcNow;
        lock (_lock)
        {
            if (!_recent.TryGetValue(fingerprint, out var times))
            {
                times = new List<DateTimeOffset>();
                _recent[fingerprint] = times;
            }

            times.RemoveAll(t => now - t > Window);
            if (times.Count >= MaxSamePerWindow)
            {
                return true;
            }

            times.Add(now);
            return false;
        }
    }
}
