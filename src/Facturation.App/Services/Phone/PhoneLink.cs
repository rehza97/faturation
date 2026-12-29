using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Facturation.App.Services.Phone;

/// <summary>
/// Everything one phone needs to send photos. On the shop's own network that is the address of the page: one code to scan. Where the PC is on no
/// network, or the phone is not on it, the PC makes a small Wi-Fi that must be joined first: two codes.
/// </summary>
internal sealed class PhoneLink : IDisposable
{
    private readonly PhoneHotspot _hotspot;
    private readonly PhonePhotoServer _server;

    private PhoneLink(PhoneHotspot hotspot, PhonePhotoServer server)
    {
        _hotspot = hotspot;
        _server = server;
        if (hotspot != null)
        {
            hotspot.PhoneJoined += () => PhoneJoined?.Invoke();
        }

        server.PageOpened += () => PageOpened?.Invoke();
    }

    /// <summary>Raised, on any thread, when a phone joined the network of this PC.</summary>
    public event Action PhoneJoined;

    /// <summary>Raised, on any thread, when the phone opened the page.</summary>
    public event Action PageOpened;

    /// <summary>The network made by this PC, or null when the phone must be on the shop's own Wi-Fi.</summary>
    public string NetworkName => _hotspot?.Name;

    /// <summary>The password of the network.</summary>
    public string NetworkPassword => _hotspot?.Password;

    /// <summary>What the first QR code says: phones understand it as "join this network".</summary>
    public string JoinCode => _hotspot == null ? null : JoinCodeFor(_hotspot.Name, _hotspot.Password);

    /// <summary>The address of the page, which the only or the second QR code holds.</summary>
    public string Url => _server.Url;

    /// <summary>Opens the page, and a network for the phone when one is needed.</summary>
    /// <param name="articles">The names of the articles.</param>
    /// <param name="take">Takes in a photo; called on any thread.</param>
    /// <param name="withOwnWiFi">True when the phone is not on the shop's network.</param>
    /// <returns>The link, or null when this PC has no Wi-Fi and is on no network.</returns>
    public static async Task<PhoneLink> OpenAsync(IReadOnlyList<string> articles, Func<int, byte[], PhotoAnswer> take, bool withOwnWiFi)
    {
        var shop = PhoneAddresses.OnShopNetwork();
        var hotspot = withOwnWiFi || shop == null ? await PhoneHotspot.OpenAsync() : null;
        var address = hotspot?.Address ?? shop;
        try
        {
            return address == null ? null : new PhoneLink(hotspot, new PhonePhotoServer(address, articles, take));
        }
        catch (SocketException)
        {
            hotspot?.Dispose();
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _server.Dispose();
        _hotspot?.Dispose();
    }

    /// <summary>The usual text of a Wi-Fi QR code. Names and passwords made here hold no sign that needs care.</summary>
    internal static string JoinCodeFor(string name, string password) => $"WIFI:T:WPA;S:{name};P:{password};;";
}
