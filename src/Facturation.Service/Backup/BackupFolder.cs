using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Backup;

namespace Facturation.Service.Backup;

/// <summary>Why a backup was made. It is part of the file name.</summary>
public static class BackupKinds
{
    /// <summary>The owner asked for it.</summary>
    public const string Manual = "manuel";

    /// <summary>The one of each day.</summary>
    public const string Daily = "auto";

    /// <summary>Made before a backup replaces the shop.</summary>
    public const string BeforeRestore = "avant-restauration";

    /// <summary>Made before a new version of the program changes the database.</summary>
    public const string BeforeUpgrade = "avant-mise-a-jour";
}

/// <summary>The backups kept on this PC: their names, their list, and how many of each kind stay.</summary>
internal sealed class BackupFolder
{
    private const string TimeInName = "yyyy-MM-dd_HHmmss";
    private static readonly Regex NameShape = new(@"^(?<time>\d{4}-\d\d-\d\d_\d{6})(-\d+)?_(?<kind>[a-z-]+)\.fcsauv$", RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, int> Kept = new()
    {
        [BackupKinds.Daily] = 14,
        [BackupKinds.Manual] = 5,
        [BackupKinds.BeforeRestore] = 3,
        [BackupKinds.BeforeUpgrade] = 3,
    };

    private readonly string _folder;

    /// <summary>Uses a folder, which must exist.</summary>
    public BackupFolder(string folder) => _folder = folder;

    /// <summary>A free file path for a backup made now.</summary>
    public string NewPath(DateTime now, string kind)
    {
        var time = now.ToString(TimeInName, CultureInfo.InvariantCulture);
        var path = Path.Combine(_folder, $"{time}_{kind}{BackupArchive.Extension}");
        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(_folder, $"{time}-{i}_{kind}{BackupArchive.Extension}");
        }

        return path;
    }

    /// <summary>The backups, newest first.</summary>
    public List<BackupSummary> List() => new DirectoryInfo(_folder).GetFiles("*" + BackupArchive.Extension)
        .Select(f => (File: f, Name: NameShape.Match(f.Name)))
        .Where(f => f.Name.Success)
        .OrderByDescending(f => f.File.Name, StringComparer.Ordinal)
        .Select(f => new BackupSummary
        {
            FileName = f.File.Name,
            Kind = f.Name.Groups["kind"].Value,
            Bytes = f.File.Length,
            MadeAt = DateTime.ParseExact(f.Name.Groups["time"].Value, TimeInName, CultureInfo.InvariantCulture).ToString("s", CultureInfo.InvariantCulture),
        })
        .ToList();

    /// <summary>The path of a backup of this folder, or null when the name is not one of them. A name with a folder in it never matches.</summary>
    public string Find(string fileName)
    {
        var isName = fileName != null && NameShape.IsMatch(fileName);
        var path = isName ? Path.Combine(_folder, fileName) : null;
        return isName && File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Removes the oldest backups of each kind beyond the number that is kept. A file dated in the days to come does not count: whoever could add such
    /// files, or a clock that was wrong, would otherwise make the real backups go.
    /// </summary>
    /// <param name="now">The time now.</param>
    public void RemoveOld(DateTime now)
    {
        var tomorrow = now.AddDays(1).ToString("s", CultureInfo.InvariantCulture);
        foreach (var old in List().Where(b => string.CompareOrdinal(b.MadeAt, tomorrow) <= 0).GroupBy(b => b.Kind).SelectMany(g => g.Skip(Kept.TryGetValue(g.Key, out var count) ? count : int.MaxValue)))
        {
            File.Delete(Path.Combine(_folder, old.FileName));
        }
    }
}
