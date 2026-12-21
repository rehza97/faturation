using System;
using System.IO;
using System.Linq;
using System.Text;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;

namespace Facturation.Platform.Logging;

/// <summary>
/// Writes one text file per day (<c>service-20261221.log</c>) and deletes files older than <c>keepDays</c>.
/// Secrets are redacted before writing. Logging problems (disk full, locked file) are swallowed: logging must never crash the shop.
/// </summary>
public sealed class FileLog : ILog
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
    private readonly string _folder;
    private readonly string _name;
    private readonly IClock _clock;
    private readonly int _keepDays;
    private readonly object _lock = new();
    private string _lastCleanedDay = string.Empty;

    /// <summary>Creates a log writing to <paramref name="folder"/>, with file names starting with <paramref name="name"/> (e.g. "app", "service").</summary>
    public FileLog(string folder, string name, IClock clock, int keepDays = 14)
    {
        _folder = folder;
        _name = name;
        _clock = clock;
        _keepDays = keepDays;
    }

    /// <inheritdoc />
    public void Info(string message) => Write("INFO", message, null);

    /// <inheritdoc />
    public void Warn(string message, Exception exception = null) => Write("WARN", message, exception);

    /// <inheritdoc />
    public void Error(string message, Exception exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception exception)
    {
        try
        {
            var now = _clock.UtcNow;
            var text = message + (exception == null ? string.Empty : Environment.NewLine + exception);
            var line = $"{now:yyyy-MM-ddTHH:mm:ss.fffZ} {level} {SecretRedactor.RedactText(text)}{Environment.NewLine}";
            lock (_lock)
            {
                Directory.CreateDirectory(_folder);
                File.AppendAllText(Path.Combine(_folder, $"{_name}-{now:yyyyMMdd}.log"), line, Utf8NoBom);
                DeleteOldFilesOncePerDay(now);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // Deliberately ignored: see the class summary.
        }
    }

    private void DeleteOldFilesOncePerDay(DateTimeOffset now)
    {
        var day = now.ToString("yyyyMMdd");
        if (day == _lastCleanedDay)
        {
            return;
        }

        _lastCleanedDay = day;
        var oldest = now.AddDays(-_keepDays).ToString("yyyyMMdd");
        foreach (var file in Directory.GetFiles(_folder, _name + "-*.log").Where(f => string.CompareOrdinal(DayOf(f), oldest) < 0))
        {
            File.Delete(file);
        }
    }

    private static string DayOf(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Substring(name.LastIndexOf('-') + 1);
    }
}
