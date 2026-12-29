using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Facturation.Platform.Time;

namespace Facturation.Platform.Reporting;

/// <summary>
/// A folder of report files waiting to be uploaded. This is what makes reporting survive a crash, a restart and being offline.
/// <list type="bullet">
/// <item>Each report is written to a temporary file, then renamed, so a crash never leaves half a report.</item>
/// <item>Before sending, an uploader CLAIMS a report by creating a marker file <c>X.json.claim</c> with
/// <see cref="FileMode.CreateNew"/>. Creating a file that must not exist is atomic, so when the App and the Service race for the same
/// report exactly one wins. (A rename is NOT used as the lock: on this Windows version two programs can both be told a rename of the
/// same file succeeded. That was measured, not assumed; see ReportQueueTests.)</item>
/// <item>The marker holds the claim time. A marker left by a program that crashed mid-upload is removed after <see cref="ClaimTimeout"/>.</item>
/// <item>The folder is capped at <see cref="MaxReports"/> waiting reports; the oldest are dropped so a long outage cannot fill the disk.</item>
/// </list>
/// </summary>
public sealed class ReportQueue
{
    /// <summary>Most reports kept waiting.</summary>
    public const int MaxReports = 200;

    /// <summary>How long a claim may stay unfinished before another uploader may take the report back.</summary>
    public static readonly TimeSpan ClaimTimeout = TimeSpan.FromMinutes(10);

    private const string ClaimSuffix = ".claim";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
    private readonly string _folder;
    private readonly IClock _clock;

    /// <summary>Uses <paramref name="folder"/> (created if missing).</summary>
    public ReportQueue(string folder, IClock clock)
    {
        _folder = folder;
        _clock = clock;
        Directory.CreateDirectory(folder);
    }

    /// <summary>How many reports are waiting (not counting ones being sent).</summary>
    public int Count => Pending(int.MaxValue).Count;

    /// <summary>Saves a report (already serialised as JSON) and returns its file path.</summary>
    public string Enqueue(string json)
    {
        var final = Path.Combine(_folder, $"{_clock.UtcNow.UtcTicks:D19}-{Guid.NewGuid():N}.json");
        var temporary = final + ".tmp";
        File.WriteAllText(temporary, json, Utf8NoBom);
        File.Move(temporary, final);
        DropOldestBeyondLimit();
        return final;
    }

    /// <summary>Waiting reports, oldest first. Reports being written or already claimed are not listed.</summary>
    /// <param name="max">The most to list.</param>
    /// <param name="minimumAge">Younger reports are left out.</param>
    public List<string> Pending(int max, TimeSpan minimumAge = default) =>
        Directory.GetFiles(_folder, "*.json")
            .Where(file => !File.Exists(file + ClaimSuffix) && (minimumAge == default || IsOlderThan(file, minimumAge)))
            .OrderBy(file => file, StringComparer.Ordinal)
            .Take(max)
            .ToList();

    /// <summary>
    /// Tries to take ownership of a report. Returns the report's path if this caller won, or null if another process got there first
    /// (or the report was already delivered).
    /// </summary>
    public string TryClaim(string file)
    {
        var marker = file + ClaimSuffix;
        try
        {
            using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var time = Utf8NoBom.GetBytes(_clock.UtcNow.UtcTicks.ToString());
                stream.Write(time, 0, time.Length);
            }
        }
        catch (IOException)
        {
            return null; // someone else holds the marker
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        // We may have won the marker only after the report was delivered and deleted by the previous owner.
        if (!File.Exists(file))
        {
            File.Delete(marker);
            return null;
        }

        return file;
    }

    /// <summary>Reads a claimed report.</summary>
    public string Read(string claimedFile) => File.ReadAllText(claimedFile, Utf8NoBom);

    /// <summary>Removes a delivered (or permanently refused) report. The report goes first, then the marker, so a late loser never sees a free marker next to a live report.</summary>
    public void Delete(string claimedFile)
    {
        File.Delete(claimedFile);
        File.Delete(claimedFile + ClaimSuffix);
    }

    /// <summary>Puts a claimed report back so it is tried again later.</summary>
    public void Release(string claimedFile) => File.Delete(claimedFile + ClaimSuffix);

    /// <summary>Gives back claims abandoned by a process that crashed mid-upload.</summary>
    public void ReleaseStaleClaims()
    {
        var limit = _clock.UtcNow - ClaimTimeout;
        foreach (var marker in Directory.GetFiles(_folder, "*" + ClaimSuffix))
        {
            if (TryReadClaimTime(marker, out var claimedAt) && claimedAt < limit)
            {
                try
                {
                    File.Delete(marker);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Released or finished by its owner at the same moment.
                }
            }
        }
    }

    /// <summary>The name of a report starts with the moment it was written.</summary>
    private bool IsOlderThan(string file, TimeSpan age) =>
        !long.TryParse(Path.GetFileName(file).Split('-')[0], out var ticks) || ticks <= (_clock.UtcNow - age).UtcTicks;

    private static bool TryReadClaimTime(string marker, out DateTimeOffset claimedAt)
    {
        claimedAt = default;
        try
        {
            using var stream = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Utf8NoBom);
            if (!long.TryParse(reader.ReadToEnd(), out var ticks))
            {
                return false; // still being written, or empty: leave it alone for now
            }

            claimedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void DropOldestBeyondLimit()
    {
        var waiting = Pending(int.MaxValue);
        foreach (var file in waiting.Take(Math.Max(0, waiting.Count - MaxReports)))
        {
            File.Delete(file);
        }
    }
}
