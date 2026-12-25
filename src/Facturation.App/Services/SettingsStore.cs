using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;

namespace Facturation.App.Services;

/// <summary>Reads the shop's settings from the service at sign-in and sends the changes back. Only the owner may change them.</summary>
internal sealed class SettingsStore
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private bool _isLoaded;

    /// <summary>Creates the store for the person who signed in.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="role">The person's role.</param>
    public SettingsStore(IServiceClient client, string role)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
        MayChange = role == "Owner";
    }

    /// <summary>The store of the person signed in now, or null before the first sign-in.</summary>
    internal static SettingsStore Current { get; set; }

    /// <summary>True for the owner. The service enforces it too.</summary>
    internal bool MayChange { get; }

    /// <summary>Reads the saved settings.</summary>
    /// <returns>Null when all is well, otherwise the sentence to show.</returns>
    internal async Task<string> LoadAsync()
    {
        var result = await _client.GetSettingsAsync();
        if (!result.Ok)
        {
            return ErrorTexts.For(result);
        }

        ShopSettings.Load(result.Value.Values.Select(v => new KeyValuePair<string, string>(v.Name, v.Value)));
        _isLoaded = true;
        return null;
    }

    /// <summary>Saves what is different from the settings in use. They are used by the screens only once the service has saved them.</summary>
    /// <returns>Null when all is well, otherwise the sentence to show.</returns>
    internal async Task<string> SaveAsync(IReadOnlyDictionary<string, string> values)
    {
        if (!_isLoaded)
        {
            return Texts.Get("Settings.NotLoaded"); // saving over settings that were never read could undo them
        }

        if (_sender.UnresolvedChange is { } waiting)
        {
            var settled = await _sender.SendAsync(waiting.Name, waiting.Payload);
            var problem = settled.Ok ? await LoadAsync() : ErrorTexts.For(settled);
            if (problem != null)
            {
                return problem;
            }
        }

        var changes = values.Where(v => ShopSettings.Text(v.Key) != v.Value).ToDictionary(v => v.Key, v => v.Value);
        if (changes.Count == 0)
        {
            return null;
        }

        var payload = new SaveSettingsPayload { Values = changes.Select(c => new SettingValue { Name = c.Key, Value = c.Value }).ToList() };
        var result = await _sender.SendAsync("SaveSettings", WireJson.Write(payload));
        if (!result.Ok)
        {
            return ErrorTexts.For(result);
        }

        ShopSettings.Save(changes);
        return null;
    }
}
