using System;
using System.Collections.Generic;
using System.Globalization;
using Facturation.Contracts.Settings;
using Facturation.Core.Commands;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Shop;

namespace Facturation.Service.Handlers;

/// <summary>
/// The owner changes the shop's settings. Payload: see <c>SaveSettingsPayload</c>. One unknown name or bad value refuses the whole change.
/// The result is the number of settings that really changed.
/// </summary>
public sealed class SaveSettingsHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "SaveSettings";

    /// <summary>A setting is unknown, given twice, or has a value it does not accept.</summary>
    public const string InvalidSetting = "invalid_setting";

    private readonly IClock _clock;
    private readonly SettingsRepository _settings = new();
    private readonly ShopRepository _shops = new();

    /// <summary>Creates the handler.</summary>
    public SaveSettingsHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var items = CommandPayload.Parse(request.Payload)?.Items("values");
        if (items == null || items.Count == 0)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var wanted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var (name, value) = (item.Text("name"), item.Text("value"));
            if (SettingsCatalog.Find(name)?.Accepts(value) != true || wanted.ContainsKey(name))
            {
                return HandlerResult.Refuse(InvalidSetting);
            }

            wanted.Add(name, value);
        }

        var saved = _settings.All(unit, request.ShopId);
        var changes = 0;
        foreach (var setting in wanted)
        {
            if (!saved.TryGetValue(setting.Key, out var old) || old != setting.Value)
            {
                _settings.Save(unit, request.ShopId, setting.Key, setting.Value, request.Actor.Id, request.CommandId, _clock.UtcNow);
                changes++;
            }
        }

        if (wanted.TryGetValue("ShopName", out var shopName))
        {
            _shops.Rename(unit, request.ShopId, shopName.Trim());
        }

        if (changes > 0)
        {
            new ShopWriter(unit, request, _clock).Log("Settings", string.Empty);
        }

        return HandlerResult.Ok(changes.ToString(CultureInfo.InvariantCulture));
    }
}
