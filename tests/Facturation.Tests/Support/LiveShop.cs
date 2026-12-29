using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.Views.Replica;
using Facturation.Contracts.Shop;
using Xunit;

namespace Facturation.Tests.Support;

/// <summary>The screens' copy of the shop joined to a real service: real pipe, real encrypted database. What a test does here is what a window does.</summary>
internal sealed class LiveShop : IDisposable
{
    private readonly RpcHarness _service = new();
    private readonly PipeServiceClient _client;

    private LiveShop() => _client = new PipeServiceClient(_service.PipeName);

    /// <summary>The database and clock below.</summary>
    internal SecurityHarness Service => _service.Service;

    /// <summary>Opens an empty shop as its owner. Photos of returns are optional, as most tests are about something else.</summary>
    internal static async Task<LiveShop> OpenAsync()
    {
        var shop = new LiveShop();
        shop.Service.Clock.UtcNow = DateTimeOffset.UtcNow; // the screens date what they send with the clock of this PC
        await shop.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        Assert.Null(await SettingsStore.Current.SaveAsync(new Dictionary<string, string> { [PhotoRules.Setting] = "0" }));
        return shop;
    }

    /// <summary>Signs in, which reads everything again as after a restart.</summary>
    internal async Task SignInAsync(string name, string secret)
    {
        var info = await _client.SignInAsync(name, secret);
        Assert.True(info.Ok, info.ErrorCode);
        ShopBook.User = info.Value.Username;
        SettingsStore.Current = new SettingsStore(_client, info.Value.Role);
        ShopStore.Current = new ShopStore(_client) { RetryDelay = TimeSpan.Zero };
        Assert.Null(await SettingsStore.Current.LoadAsync());
        Assert.Null(await ShopStore.Current.LoadAsync());
    }

    /// <summary>Waits for a change that must be saved and gives its identifier.</summary>
    internal static async Task<string> Saved(Task<ShopResult> change)
    {
        var result = await change;
        Assert.Null(result.Problem);
        return result.Id;
    }

    /// <summary>Waits for a document that must be saved and gives it as the lists show it.</summary>
    internal static async Task<TradeDocument> SavedDocument(Task<ShopResult> change) => ShopBook.DocumentWith(await Saved(change));

    public void Dispose()
    {
        (SettingsStore.Current, ShopStore.Current) = (null, null);
        ShopBook.Clear();
        ShopSettings.Load(Array.Empty<System.Collections.Generic.KeyValuePair<string, string>>());
        _client.Dispose();
        _service.Dispose();
    }
}
