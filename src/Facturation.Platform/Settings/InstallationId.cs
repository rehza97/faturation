using System;
using System.IO;

namespace Facturation.Platform.Settings;

/// <summary>A random identity for this installation. Lets support group errors and lets the cloud recognise a PC without personal data.</summary>
public static class InstallationId
{
    /// <summary>Returns the stored id, creating and saving a new one on first call.</summary>
    public static string LoadOrCreate(string file)
    {
        if (File.Exists(file))
        {
            var existing = File.ReadAllText(file).Trim();
            if (existing.Length >= 8 && existing.Length <= 64)
            {
                return existing;
            }
        }

        var created = "inst-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(file, created);
        return created;
    }
}
