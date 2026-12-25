using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Backup;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The backup and restore windows' work, against a real service.</summary>
public sealed class BackupDeskTests : IDisposable
{
    private readonly RpcHarness _service = new();
    private readonly PipeServiceClient _client;
    private readonly BackupDesk _desk;

    public BackupDeskTests()
    {
        _client = new PipeServiceClient(_service.PipeName);
        _desk = new BackupDesk(_client) { AskEvery = TimeSpan.FromMilliseconds(20) };
    }

    public void Dispose()
    {
        _client.Dispose();
        _service.Dispose();
    }

    [Fact]
    public async Task A_backup_is_copied_checked_and_restored_from_the_copy()
    {
        await SignInAsync();
        var target = Path.Combine(_service.Service.Folder, "key.fcsauv");
        Assert.Equal(Texts.Get("Backup.ReminderNever"), await _desk.ReminderAsync());

        Assert.Null(await _desk.BackUpAsync(target, _ => { }));

        Assert.True(BackupArchive.IsIntact(target));
        var info = (await _desk.DescribeAsync()).Value;
        Assert.NotNull(info.LastCopyAt);
        Assert.Null(await _desk.RestoreAsync(target, info, string.Empty));
        Assert.Equal(RpcErrors.SessionInvalid, (await _desk.DescribeAsync()).ErrorCode);
        await SignInAsync();
        Assert.Null(await _desk.RestoreAsync(Path.Combine(info.Folder, info.Files.Single().FileName), info, string.Empty));
    }

    [Fact]
    public async Task A_copy_that_cannot_be_written_is_told_and_not_counted()
    {
        await SignInAsync();
        var problem = await _desk.BackUpAsync(Path.Combine(_service.Service.Folder, "no-such-folder", "key.fcsauv"), _ => { });
        Assert.Equal(Texts.Get("Backup.CopyFailed"), problem);
        Assert.Null((await _desk.DescribeAsync()).Value.LastCopyAt);
        Assert.Single((await _desk.DescribeAsync()).Value.Files);
    }

    [Fact]
    public void The_reminder_comes_after_a_week_or_a_failure()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0);
        Assert.Empty(BackupDesk.Reminder(new BackupsInfo { LastCopyAt = "2026-12-19T10:00:00" }, now));
        Assert.Contains("10/12/2026", BackupDesk.Reminder(new BackupsInfo { LastCopyAt = "2026-12-10T10:00:00" }, now));
        Assert.Equal(Texts.Get("Backup.ReminderError"), BackupDesk.Reminder(new BackupsInfo { LastCopyAt = "2026-12-25T09:00:00", LastError = BackupErrors.Failed }, now));
    }

    [Fact]
    public void The_name_of_a_copy_has_no_forbidden_sign() =>
        Assert.Equal("A-B 2026-12-25 10-05.fcsauv", BackupDesk.NameFor("A/B", new DateTime(2026, 12, 25, 10, 5, 0)));

    private async Task SignInAsync() => Assert.True((await _client.SignInAsync(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword)).Ok);
}
