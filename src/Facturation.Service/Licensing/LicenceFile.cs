using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Facturation.Data.Keys;
using Facturation.Platform.Ipc;

namespace Facturation.Service.Licensing;

/// <summary>What this PC keeps about its activation.</summary>
public sealed class LicenceRecord
{
    /// <summary>The secret that proves which PC this is.</summary>
    public string Credential { get; set; }

    /// <summary>The signed terms, exactly as received.</summary>
    public string Statement { get; set; }

    /// <summary>The signature of <see cref="Statement"/>.</summary>
    public string Signature { get; set; }

    /// <summary>The key that checks the server's signatures.</summary>
    public string PublicKey { get; set; }

    /// <summary>Why the server refused this PC the last time, or null.</summary>
    public string RefusalCode { get; set; }

    /// <summary>The latest moment this PC has seen: turning the clock back gives no extra days.</summary>
    public DateTimeOffset LastSeen { get; set; }
}

/// <summary>The licence file. It is locked for this PC (DPAPI): a copy on another PC cannot be read.</summary>
public sealed class LicenceFile
{
    private readonly string _path;
    private readonly IKeyProtector _protector;

    /// <summary>Uses the file at <paramref name="path"/>.</summary>
    public LicenceFile(string path, IKeyProtector protector = null)
    {
        _path = path;
        _protector = protector ?? new DpapiKeyProtector("Facturation.Licence.v1");
    }

    /// <summary>The record, or null when there is none or it cannot be read; the owner then activates again.</summary>
    public LicenceRecord Read()
    {
        try
        {
            return File.Exists(_path) ? WireJson.Read<LicenceRecord>(Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(_path)))) : null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Replaces the record. A power cut leaves the old one or the new one, never half a file.</summary>
    public void Write(LicenceRecord record)
    {
        var fresh = _path + ".tmp";
        File.WriteAllBytes(fresh, _protector.Protect(Encoding.UTF8.GetBytes(WireJson.Write(record))));
        if (File.Exists(_path))
        {
            File.Replace(fresh, _path, null);
        }
        else
        {
            File.Move(fresh, _path);
        }
    }

    /// <summary>Forgets the activation.</summary>
    public void Delete() => File.Delete(_path);
}
