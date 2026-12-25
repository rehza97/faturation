using System;
using Facturation.Platform.Settings;

namespace Facturation.Service.Licensing;

/// <summary>Where the online server is. Written by the installer, or by the owner at the activation when the installer did not know it.</summary>
public sealed class ServerAddress
{
    private readonly string _settingsFile;

    /// <summary>Reads the address from the machine settings.</summary>
    public ServerAddress(string settingsFile)
    {
        _settingsFile = settingsFile;
        Value = Clean(AppSettings.Load(settingsFile).CloudBaseUrl);
    }

    /// <summary>Raised once an address was saved, so what waited for one can start.</summary>
    public event Action Saved;

    /// <summary>The address without a slash at the end, or null when none is known.</summary>
    public string Value { get; private set; }

    /// <summary>
    /// A typed address in the form this program uses, or null when it cannot be used. Only encrypted addresses are accepted, because keys and
    /// customer values travel there; this same PC is the one exception, for tests.
    /// </summary>
    public static string Clean(string typed) =>
        Uri.TryCreate(typed?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        && uri.UserInfo.Length == 0
            ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/')
            : null;

    /// <summary>Uses an address from now on, without saving it.</summary>
    internal void Try(string address) => Value = address;

    /// <summary>Saves the address in use.</summary>
    internal void Save()
    {
        var settings = AppSettings.Load(_settingsFile);
        settings.CloudBaseUrl = Value;
        settings.Save(_settingsFile);
        Saved?.Invoke();
    }
}
