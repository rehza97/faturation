using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Facturation.Platform.Ipc;

namespace Facturation.Platform.Backup;

/// <summary>
/// The backup file: a zip that holds the encrypted database, its key locked with the recovery code, and a short description.
/// The database stays encrypted inside, so a lost USB key gives nothing away. Both sides use this class: the service writes and opens
/// backups, the screens read the description and check a copy.
/// </summary>
public static class BackupArchive
{
    /// <summary>The file name ending.</summary>
    public const string Extension = ".fcsauv";

    /// <summary>The layout written today.</summary>
    public const int CurrentFormat = 1;

    private const string InfoEntry = "info.json";
    private const string DatabaseEntry = "shop.db";
    private const string KeyEntry = "recovery.wrap";
    private const long LargestSmallEntry = 64 * 1024;

    /// <summary>Writes a backup. It appears under its name only when it is complete.</summary>
    /// <param name="target">The file to create.</param>
    /// <param name="databaseFile">A closed, encrypted copy of the database.</param>
    /// <param name="lockedKey">The key locked with the recovery code.</param>
    /// <param name="info">The description; its hash is filled in here.</param>
    public static void Pack(string target, string databaseFile, byte[] lockedKey, BackupInfo info)
    {
        var temporary = target + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                {
                    // Encrypted bytes do not shrink, so no time is spent trying.
                    using (var source = File.OpenRead(databaseFile))
                    using (var entry = zip.CreateEntry(DatabaseEntry, CompressionLevel.NoCompression).Open())
                    {
                        info.DatabaseHash = CopyAndHash(source, entry);
                    }

                    WriteSmall(zip, KeyEntry, lockedKey);
                    WriteSmall(zip, InfoEntry, System.Text.Encoding.UTF8.GetBytes(WireJson.Write(info)));
                }

                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, target);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>Reads the description only.</summary>
    /// <returns>Null when the file is not a backup this program can read.</returns>
    public static BackupInfo ReadInfo(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            return ReadInfo(zip);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Reads the whole file and compares its content with the hash inside.</summary>
    /// <returns>True when nothing is damaged.</returns>
    public static bool IsIntact(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var info = ReadInfo(zip);
            if (info == null || zip.GetEntry(KeyEntry) == null)
            {
                return false;
            }

            using var content = zip.GetEntry(DatabaseEntry).Open();
            return CopyAndHash(content, Stream.Null) == info.DatabaseHash;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Takes the database out to <paramref name="databaseTarget"/>.</summary>
    /// <param name="file">The backup.</param>
    /// <param name="databaseTarget">Where to write the encrypted database.</param>
    /// <param name="lockedKey">The key locked with the recovery code.</param>
    /// <returns>The description, or null when the file is damaged or is not a backup.</returns>
    public static BackupInfo Unpack(string file, string databaseTarget, out byte[] lockedKey)
    {
        lockedKey = null;
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var info = ReadInfo(zip);
            lockedKey = ReadSmall(zip, KeyEntry);
            if (info == null || lockedKey == null)
            {
                return null;
            }

            using var content = zip.GetEntry(DatabaseEntry).Open();
            using var target = new FileStream(databaseTarget, FileMode.CreateNew, FileAccess.Write);
            return CopyAndHash(content, target) == info.DatabaseHash ? info : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static BackupInfo ReadInfo(ZipArchive zip)
    {
        var bytes = ReadSmall(zip, InfoEntry);
        if (bytes == null || zip.GetEntry(DatabaseEntry) == null)
        {
            return null;
        }

        try
        {
            var info = WireJson.Read<BackupInfo>(System.Text.Encoding.UTF8.GetString(bytes));
            return info?.Format == CurrentFormat && !string.IsNullOrEmpty(info.DatabaseHash) ? info : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[] ReadSmall(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name);
        if (entry == null || entry.Length > LargestSmallEntry)
        {
            return null;
        }

        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static void WriteSmall(ZipArchive zip, string name, byte[] content)
    {
        using var entry = zip.CreateEntry(name).Open();
        entry.Write(content, 0, content.Length);
    }

    private static string CopyAndHash(Stream source, Stream target)
    {
        using var hash = SHA256.Create();
        var buffer = new byte[1024 * 1024];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            hash.TransformBlock(buffer, 0, read, null, 0);
            target.Write(buffer, 0, read);
        }

        hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return string.Concat(hash.Hash.Select(b => b.ToString("x2")));
    }
}
