using System;
using System.IO;

namespace Facturation.Service.Backup;

/// <summary>A private folder for the files of one backup or restore, removed at the end. It stands in the protected data folder.</summary>
internal sealed class WorkFolder : IDisposable
{
    private const string Prefix = "backup-work-";
    private readonly string _path;

    /// <summary>Creates the folder.</summary>
    public WorkFolder(string dataFolder)
    {
        _path = Path.Combine(dataFolder, Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_path);
    }

    /// <summary>The full path of a file in it.</summary>
    public string File(string name) => Path.Combine(_path, name);

    /// <summary>Removes the folders that an interrupted run left behind.</summary>
    public static void RemoveAll(string dataFolder)
    {
        foreach (var folder in Directory.GetDirectories(dataFolder, Prefix + "*"))
        {
            Remove(folder);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Remove(_path);

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Something still reads a file, for example a virus scanner. The next start removes the folder.
        }
    }
}
