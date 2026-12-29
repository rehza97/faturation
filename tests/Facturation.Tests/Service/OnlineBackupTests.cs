using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Settings;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>The backup of the day on the server: sent once, tried again after a failure, and only when the owner wants it.</summary>
public sealed class OnlineBackupTests : IDisposable
{
    private readonly RpcHarness _shop = new();

    public void Dispose() => _shop.Dispose();

    private string State => _shop.Online.Describe().OnlineState;

    private void Activate() => Assert.Null(_shop.Licence.Activate(new ActivateLicenceBody { Key = FakeCloud.Key, ServerAddress = FakeCloud.Address }));

    private void Set(string value) => Assert.True(_shop.Service.Run(
        _shop.Service.Owner,
        SaveSettingsHandler.CommandName,
        WireJson.Write(new SaveSettingsPayload { Values = { new SettingValue { Name = SettingsCatalog.OnlineBackup, Value = value } } })).Succeeded);

    [Fact]
    public void The_backup_of_the_day_is_sent_whole_and_once()
    {
        Activate();
        _shop.Backups.MakeDailyBackup();
        Assert.Equal(OnlineBackupStates.Waiting, State);
        Assert.True(_shop.Online.Send());
        Assert.False(_shop.Online.Send());

        var (hash, content) = Assert.Single(_shop.Cloud.Backups);
        Assert.Equal(File.ReadAllBytes(Directory.GetFiles(_shop.Paths.BackupsFolder).Single()), content);
        using var sha = SHA256.Create();
        Assert.Equal(string.Concat(sha.ComputeHash(content).Select(b => b.ToString("x2"))), hash);
        Assert.Equal(OnlineBackupStates.Sent, State);
        Assert.StartsWith("2026-12-21", _shop.Online.Describe().LastOnlineAt);

        _shop.Service.Clock.Advance(TimeSpan.FromDays(1));
        _shop.Backups.MakeDailyBackup();
        Assert.True(_shop.Online.Send());
        Assert.Equal(2, _shop.Cloud.Backups.Count);
    }

    [Fact]
    public void Nothing_leaves_a_pc_that_is_not_activated_or_whose_owner_said_no()
    {
        _shop.Backups.MakeDailyBackup();
        Assert.False(_shop.Online.Send());
        Assert.Equal(OnlineBackupStates.NotActivated, State);

        Activate();
        Set("0");
        Assert.False(_shop.Online.Send());
        Assert.Equal(OnlineBackupStates.Off, State);
        Assert.Empty(_shop.Cloud.Backups);

        Set("1");
        Assert.True(_shop.Online.Send());
    }

    [Fact]
    public void A_backup_made_by_hand_goes_too_but_one_made_before_a_restore_does_not()
    {
        Activate();
        _shop.Backups.CreateNow("avant-restauration");
        Assert.False(_shop.Online.Send());
        _shop.Backups.CreateNow("manuel");
        Assert.True(_shop.Online.Send());
        Assert.False(_shop.Online.Send());
    }

    [Fact]
    public void Without_a_connection_it_is_tried_again_after_an_hour()
    {
        Activate();
        _shop.Backups.MakeDailyBackup();
        _shop.Cloud.IsAway = true;
        Assert.False(_shop.Online.Send());
        _shop.Cloud.IsAway = false;
        Assert.False(_shop.Online.Send());
        Assert.Equal(OnlineBackupStates.Waiting, State);
        _shop.Service.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True(_shop.Online.Send());
    }

    [Fact]
    public void A_refused_file_is_not_sent_again_but_the_next_one_is()
    {
        Activate();
        _shop.Backups.MakeDailyBackup();
        _shop.Cloud.Refuses = "backup_too_large";
        Assert.False(_shop.Online.Send());
        Assert.Equal(OnlineBackupStates.Refused, State);

        _shop.Cloud.Refuses = null;
        _shop.Service.Clock.Advance(TimeSpan.FromHours(2));
        Assert.False(_shop.Online.Send());
        _shop.Service.Clock.Advance(TimeSpan.FromDays(1));
        _shop.Backups.MakeDailyBackup();
        Assert.True(_shop.Online.Send());
    }

    [Fact]
    public void A_file_damaged_on_the_way_is_sent_again()
    {
        Activate();
        _shop.Backups.MakeDailyBackup();
        _shop.Cloud.Refuses = "backup_damaged";
        Assert.False(_shop.Online.Send());
        Assert.Equal(OnlineBackupStates.Waiting, State);
        _shop.Cloud.Refuses = null;
        _shop.Service.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True(_shop.Online.Send());
    }

    [Fact]
    public void The_server_learns_the_name_of_the_pc_and_whether_backups_are_off()
    {
        _shop.Licence.IsBackupOff = () => !_shop.Online.IsWanted();
        Activate();
        Set("0");
        Assert.Null(_shop.Licence.Confirm());
        Assert.Contains(_shop.Cloud.Calls, c => c.StartsWith("/licenses/activate") && c.Contains(Environment.MachineName));
        Assert.Contains(_shop.Cloud.Calls, c => c.StartsWith("/licenses/validate") && c.Contains("\"backup_is_off\":true"));
    }
}
