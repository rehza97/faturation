using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using Windows.Devices.WiFiDirect;
using Windows.Security.Credentials;

namespace Facturation.App.Services.Phone;

/// <summary>
/// A small Wi-Fi network made by this PC for one phone (Wi-Fi Direct with an ordinary name and password, so any phone can join). It needs no
/// internet and no administrator, leaves the PC's own Wi-Fi alone, and disappears when it is closed. Its name and password are new each time.
/// </summary>
internal sealed class PhoneHotspot : IDisposable
{
    private static readonly TimeSpan StartTime = TimeSpan.FromSeconds(12);
    private readonly WiFiDirectAdvertisementPublisher _publisher = new();
    private readonly WiFiDirectConnectionListener _listener = new();
    private readonly ConcurrentBag<WiFiDirectDevice> _phones = new();

    private PhoneHotspot()
    {
        Name = "Facturation-" + PhoneSecrets.Text(4);
        Password = PhoneSecrets.Text(10);
        var advertisement = _publisher.Advertisement;
        advertisement.IsAutonomousGroupOwnerEnabled = true;
        advertisement.LegacySettings.IsEnabled = true;
        advertisement.LegacySettings.Ssid = Name;
        advertisement.LegacySettings.Passphrase = new PasswordCredential { Password = Password };
        _listener.ConnectionRequested += OnPhone;
    }

    /// <summary>Raised, on any thread, when a phone joined.</summary>
    public event Action PhoneJoined;

    /// <summary>The name of the network.</summary>
    public string Name { get; }

    /// <summary>Its password.</summary>
    public string Password { get; }

    /// <summary>The address of this PC on it.</summary>
    public IPAddress Address { get; private set; }

    /// <summary>Opens the network.</summary>
    /// <returns>The open network, or null when the Wi-Fi of this PC cannot do it or is off.</returns>
    public static async Task<PhoneHotspot> OpenAsync()
    {
        PhoneHotspot hotspot = null;
        try
        {
            var before = new HashSet<IPAddress>(PhoneAddresses.All().Select(a => a.Address));
            hotspot = new PhoneHotspot();
            hotspot._publisher.Start();
            var end = DateTime.UtcNow + StartTime;
            while (DateTime.UtcNow < end && hotspot._publisher.Status != WiFiDirectAdvertisementPublisherStatus.Aborted)
            {
                hotspot.Address = PhoneAddresses.All().FirstOrDefault(a => a.IsWiFiDirect && !before.Contains(a.Address)).Address;
                if (hotspot.Address != null)
                {
                    return hotspot;
                }

                await Task.Delay(200);
            }
        }
        catch (Exception ex) when (ex is COMException or TypeLoadException or FileNotFoundException or UnauthorizedAccessException or InvalidOperationException or NetworkInformationException)
        {
            Trace.TraceWarning("Phone hotspot not available: " + ex.GetType().Name);
        }

        hotspot?.Dispose();
        return null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _listener.ConnectionRequested -= OnPhone;
        while (_phones.TryTake(out var phone))
        {
            phone.Dispose();
        }

        if (_publisher.Status == WiFiDirectAdvertisementPublisherStatus.Started)
        {
            _publisher.Stop();
        }
    }

    /// <summary>Windows asks whether the phone may join. It knew the password, so it may; the link must be kept or Windows ends it.</summary>
    private async void OnPhone(WiFiDirectConnectionListener sender, WiFiDirectConnectionRequestedEventArgs args)
    {
        try
        {
            using var request = args.GetConnectionRequest();
            if (await WiFiDirectDevice.FromIdAsync(request.DeviceInformation.Id) is { } phone)
            {
                _phones.Add(phone);
                PhoneJoined?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("A phone could not join: " + ex.GetType().Name); // it may try again; an error must not end the program
        }
    }
}

/// <summary>The addresses of this PC on its networks.</summary>
internal static class PhoneAddresses
{
    /// <summary>Every address in use, with what is needed to choose one.</summary>
    internal static IEnumerable<(IPAddress Address, bool IsWiFiDirect, bool HasRouter)> All() =>
        from network in NetworkInterface.GetAllNetworkInterfaces()
        where network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback
        let properties = network.GetIPProperties()
        from address in properties.UnicastAddresses
        where address.Address.AddressFamily == AddressFamily.InterNetwork && !address.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)
        select (address.Address, network.Description.IndexOf("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) >= 0, properties.GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any)));

    /// <summary>The address of this PC on the shop's own network, or null when it is on none.</summary>
    internal static IPAddress OnShopNetwork() => All().FirstOrDefault(a => a.HasRouter && !a.IsWiFiDirect).Address;
}
