using System;
using System.Linq;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Settings;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

public class SettingsCommandTests
{
    private readonly SecurityHarness _h = new();

    private CommandOutcome Save(ActorContext actor, Guid? id, params (string Name, string Value)[] values) =>
        _h.Run(actor, SaveSettingsHandler.CommandName, WireJson.Write(new SaveSettingsPayload { Values = values.Select(v => new SettingValue { Name = v.Name, Value = v.Value }).ToList() }), id: id);

    private string Read(string name)
    {
        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        return new SettingsRepository().All(unit, _h.ShopId).TryGetValue(name, out var value) ? value : null;
    }

    [Fact]
    public void The_owner_saves_settings_and_a_later_save_replaces_only_what_it_names()
    {
        Assert.Equal("2", Save(_h.Owner, null, ("Vat", "9"), ("Symbol", "DZD")).ResultRef);
        Assert.Equal("1", Save(_h.Owner, null, ("Vat", "19"), ("Symbol", "DZD")).ResultRef);
        _h.Rebuild();
        Assert.Equal("19", Read("Vat"));
        Assert.Equal("DZD", Read("Symbol"));
        Assert.Equal(2, _h.Count("shop_setting"));
    }

    [Fact]
    public void One_bad_value_refuses_the_whole_change()
    {
        foreach (var bad in new[] { ("Vat", "101"), ("NoSuchSetting", "1"), ("Credit", "9"), ("Symbol", (string)null) })
        {
            Assert.Equal(SaveSettingsHandler.InvalidSetting, Save(_h.Owner, null, ("ShopCity", "Alger"), bad).ErrorCode);
        }

        Assert.Equal(SaveSettingsHandler.InvalidSetting, Save(_h.Owner, null, ("Vat", "9"), ("Vat", "19")).ErrorCode);
        Assert.Equal("invalid_payload", Save(_h.Owner, null).ErrorCode);
        Assert.Equal(0, _h.Count("shop_setting"));
    }

    [Fact]
    public void Only_the_owner_may_save()
    {
        foreach (var (name, role, secret) in new[] { ("sara", Role.Manager, "long-enough-pass"), ("amine", Role.Cashier, "4829") })
        {
            var actor = new ActorContext(_h.AddUser(name, role, secret), role);
            Assert.Equal(CommandErrors.PermissionDenied, Save(actor, null, ("Vat", "9")).ErrorCode);
        }

        Assert.Equal(0, _h.Count("shop_setting"));
    }

    [Fact]
    public void The_same_command_twice_changes_nothing_the_second_time()
    {
        var id = Guid.NewGuid();
        Save(_h.Owner, id, ("Vat", "9"));
        Save(_h.Owner, null, ("Vat", "19"));
        Assert.True(Save(_h.Owner, id, ("Vat", "9")).IsReplay);
        Assert.Equal("19", Read("Vat"));
    }

    [Fact]
    public void Changing_the_shop_name_changes_the_name_printed_on_the_next_invoices()
    {
        Assert.True(Save(_h.Owner, null, ("ShopName", " Nouveau nom ")).Succeeded);
        Assert.Equal(1, _h.Count("shop WHERE legal_name='Nouveau nom'"));
    }

    [Fact]
    public void The_largest_logo_can_be_saved() =>
        Assert.True(Save(_h.Owner, null, ("ShopLogo", new string('A', SettingsCatalog.LongestLogo))).Succeeded);
}
