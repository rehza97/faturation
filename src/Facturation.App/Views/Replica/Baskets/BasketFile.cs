using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Facturation.Platform.Ipc;
using Facturation.Platform.Logging;

namespace Facturation.App.Views.Replica.Baskets;

/// <summary>
/// Keeps the unfinished baskets of each person on the disk, one file per person, written after every change. So a basket survives a closed window,
/// a crash and a power cut. A basket is not a sale: stock and money are untouched until the service has saved the sale (ADR 0027).
/// </summary>
internal sealed class BasketFile
{
    private readonly string _folder;
    private readonly ILog _log;
    private string _lastWritten;

    /// <summary>Uses a folder, which must exist.</summary>
    public BasketFile(string folder, ILog log)
    {
        _folder = folder;
        _log = log;
    }

    /// <summary>The file of this PC, or null in a test that keeps no baskets.</summary>
    internal static BasketFile Current { get; set; }

    /// <summary>Writes the baskets of a person. A problem with the disk is logged and never stops a sale.</summary>
    internal void Save(string user, SavedBaskets baskets)
    {
        var text = WireJson.Write(baskets);
        var path = PathOf(user);
        if (path + text == _lastWritten)
        {
            return;
        }

        try
        {
            // Written beside, then swapped in: a power cut leaves the old file or the new one, never half of one.
            var fresh = path + ".new";
            using (var stream = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (File.Exists(path))
            {
                File.Replace(fresh, path, null);
            }
            else
            {
                File.Move(fresh, path);
            }

            _lastWritten = path + text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("The baskets could not be kept on the disk. " + ex.Message);
        }
    }

    /// <summary>The baskets a person left, or null when there are none or they cannot be read.</summary>
    internal SavedBaskets Load(string user)
    {
        try
        {
            var path = PathOf(user);
            var saved = File.Exists(path) ? WireJson.Read<SavedBaskets>(File.ReadAllText(path, Encoding.UTF8)) : null;
            return saved?.Baskets?.All(b => b?.Lines != null && b.Lines.All(l => l is { Quantity: > 0, Price: >= 0 })) == true ? saved : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _log.Warn("The kept baskets could not be read. " + ex.Message);
            return null;
        }
    }

    /// <summary>A name may hold characters a file name may not, so the file is named after its fingerprint.</summary>
    private string PathOf(string user)
    {
        using var hash = SHA256.Create();
        return Path.Combine(_folder, string.Concat(hash.ComputeHash(Encoding.UTF8.GetBytes(user.ToUpperInvariant())).Take(12).Select(b => b.ToString("x2"))) + ".json");
    }
}
