using System;
using System.IO;
using System.Linq;
using System.Threading;
using Facturation.Contracts.Rpc;
using Facturation.Core;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Platform.Backup;
using Facturation.Platform.Ipc;
using Facturation.Service.Backup;
using Facturation.Service.Security;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Backups and restores through the real pipe and real encrypted databases (tests E54 E58 E59 E63 E70 E110).</summary>
public sealed class BackupTests : IDisposable
{
    private readonly RpcHarness _shop = new();

    public void Dispose() => _shop.Dispose();

    [Fact]
    public void A_backup_is_one_sound_encrypted_file()
    {
        var token = Owner(_shop);
        var name = Backup(_shop, token);

        var file = Path.Combine(_shop.Paths.BackupsFolder, name);
        Assert.True(BackupArchive.IsIntact(file));
        Assert.Equal("Epicerie Test", BackupArchive.ReadInfo(file).ShopName);
        var text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(file));
        Assert.DoesNotContain("SQLite format 3", text);
        Assert.DoesNotContain(SecurityHarness.OwnerName, text);
        Assert.Equal(name, Assert.Single(Describe(_shop, token).Files).FileName);
        Assert.Empty(Directory.GetDirectories(_shop.Paths.DataFolder, "backup-work-*"));
    }

    [Fact]
    public void A_restore_brings_the_shop_back_signs_everybody_out_and_keeps_a_copy_of_the_shop_it_replaces()
    {
        var token = Owner(_shop);
        var name = Backup(_shop, token);
        _shop.Service.AddUser("later", Role.Cashier, "7391");

        Assert.Null(Restore(_shop, token, new StartRestoreBody { FileName = name }));

        Assert.Equal(0, _shop.Service.Count("app_user WHERE username='later'"));
        Assert.Equal(1, _shop.Service.Count("audit_event WHERE action='RestoreBackup'"));
        Assert.Equal(RpcErrors.SessionInvalid, _shop.Raw(RpcOperations.GetBackups, token: token).ErrorCode);
        var before = Describe(_shop, Owner(_shop)).Files.Single(f => f.Kind == BackupKinds.BeforeRestore);

        Assert.Null(Restore(_shop, Owner(_shop), new StartRestoreBody { FileName = before.FileName }));
        Assert.Equal(1, _shop.Service.Count("app_user WHERE username='later'"));
    }

    [Fact]
    public void A_backup_from_before_the_inspector_had_an_account_gets_one()
    {
        var token = Owner(_shop);
        _shop.Service.Scalar("DELETE FROM app_user WHERE role='Inspector'");
        var name = Backup(_shop, token);
        _shop.Backups.Restored += new InspectorAccount(_shop.Service.Database, _shop.Service.Clock, null).AddToOlderShop;

        Assert.Null(Restore(_shop, token, new StartRestoreBody { FileName = name }));

        Assert.Equal(1, _shop.Service.Count("app_user WHERE role='Inspector'"));
    }

    [Fact]
    public void Another_pc_opens_the_backup_with_the_recovery_code_only()
    {
        var file = BackupWithRealKey(_shop, out var code);
        using var other = new RpcHarness(setUp: false);

        Assert.Equal(BackupErrors.CodeNeeded, Restore(other, null, Incoming(other, file)));
        Assert.Equal(BackupErrors.CodeWrong, Restore(other, null, Incoming(other, file, "AAAA-BBBB")));
        Assert.Equal(BackupErrors.CodeWrong, Restore(other, null, Incoming(other, file, other.Keys.ReadPendingRecoveryCode())));
        Assert.True(other.Service.FirstRun.IsNeeded());

        Assert.Null(Restore(other, null, Incoming(other, file, code)));
        Assert.False(other.Service.FirstRun.IsNeeded());
        Assert.NotEmpty(Owner(other));
        Assert.Empty(Directory.GetFiles(other.Paths.IncomingBackupsFolder));
        Assert.Empty(Describe(other, Owner(other)).Files); // there was no shop to protect
    }

    [Fact]
    public void A_damaged_cut_or_foreign_file_is_refused_and_changes_nothing()
    {
        var token = Owner(_shop);
        var good = File.ReadAllBytes(Path.Combine(_shop.Paths.BackupsFolder, Backup(_shop, token)));
        _shop.Service.AddUser("later", Role.Cashier, "7391");
        var changed = (byte[])good.Clone();
        changed[good.Length / 2] ^= 1;
        var file = Path.Combine(_shop.Service.Folder, "bad");

        foreach (var bytes in new[] { changed, good.Take(good.Length / 2).ToArray(), new byte[] { 1, 2, 3 }, Array.Empty<byte>() })
        {
            File.WriteAllBytes(file, bytes);
            Assert.False(BackupArchive.IsIntact(file));
            Assert.Equal(BackupErrors.Unreadable, Restore(_shop, token, Incoming(_shop, file)));
        }

        Assert.Equal(1, _shop.Service.Count("app_user WHERE username='later'"));
        Assert.DoesNotContain(Describe(_shop, token).Files, f => f.Kind == BackupKinds.BeforeRestore);
    }

    [Fact]
    public void A_backup_of_a_newer_program_is_refused()
    {
        var token = Owner(_shop);
        var file = Path.Combine(_shop.Service.Folder, "newer");
        var database = Path.Combine(_shop.Service.Folder, "x.db");
        File.WriteAllBytes(database, new byte[100]);
        BackupArchive.Pack(file, database, _shop.Keys.ReadLockedKey(), new BackupInfo { ShopName = "x", SchemaVersion = ShopDatabase.KnownScripts + 1 });

        Assert.Equal(BackupErrors.Newer, Restore(_shop, token, Incoming(_shop, file)));
    }

    [Theory]
    [InlineData("..\\data\\shop.db")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("2026-12-25_101010_manuel.fcsauv")]
    [InlineData("")]
    public void Only_names_of_the_two_folders_are_accepted(string name)
    {
        var token = Owner(_shop);
        Assert.Equal(BackupErrors.NotFound, Restore(_shop, token, new StartRestoreBody { FileName = name }));
        Assert.Equal(BackupErrors.NotFound, Restore(_shop, token, new StartRestoreBody { IncomingName = name }));
        Assert.Equal(RpcErrors.BadRequest, _shop.Raw(RpcOperations.StartRestore, new StartRestoreBody { FileName = name, IncomingName = name }, token).ErrorCode);
    }

    [Fact]
    public void Only_the_owner_may_back_up_and_restore()
    {
        _shop.Service.AddUser("lea", Role.Manager, "manager-password-1");
        var manager = _shop.SignInToken("lea", "manager-password-1");
        foreach (var operation in new[] { RpcOperations.GetBackups, RpcOperations.StartBackup, RpcOperations.BackupCopied, RpcOperations.StartRestore })
        {
            Assert.Equal(RpcErrors.PermissionDenied, _shop.Raw(operation, new StartRestoreBody { FileName = "x" }, manager).ErrorCode);
            Assert.Equal(RpcErrors.SessionInvalid, _shop.Raw(operation, new StartRestoreBody { FileName = "x" }).ErrorCode);
        }

        Assert.Equal(RpcErrors.NotFound, _shop.Raw(RpcOperations.GetBackupProgress, new BackupTask { Id = "x" }).ErrorCode);
    }

    [Fact]
    public void Files_dated_in_the_days_to_come_do_not_push_the_real_backups_out()
    {
        for (var day = 1; day <= 14; day++)
        {
            File.WriteAllText(Path.Combine(_shop.Paths.BackupsFolder, $"2030-01-{day:00}_090000_auto.fcsauv"), "put here by somebody");
        }

        _shop.Backups.MakeDailyBackup();
        Assert.Contains(_shop.Backups.Describe().Files, f => f.MadeAt.StartsWith("2026-12-21", StringComparison.Ordinal));
    }

    [Fact]
    public void There_is_one_automatic_backup_a_day_and_fourteen_are_kept()
    {
        for (var day = 1; day <= 14; day++)
        {
            File.WriteAllText(Path.Combine(_shop.Paths.BackupsFolder, $"2026-12-{day:00}_090000_auto.fcsauv"), "an older day");
        }

        for (var day = 0; day < 2; day++)
        {
            _shop.Backups.MakeDailyBackup();
            _shop.Backups.MakeDailyBackup();
            _shop.Service.Clock.Advance(TimeSpan.FromDays(1));
        }

        var files = _shop.Backups.Describe().Files;
        Assert.Equal(14, files.Count);
        Assert.StartsWith("2026-12-22", files[0].MadeAt);
        Assert.StartsWith("2026-12-21", files[1].MadeAt);
        Assert.StartsWith("2026-12-03", files[13].MadeAt);
        Assert.Null(_shop.Backups.Describe().LastError);
    }

    [Fact]
    public void A_day_without_a_shop_has_no_backup()
    {
        using var empty = new RpcHarness(setUp: false);
        empty.Backups.MakeDailyBackup();
        Assert.Empty(empty.Backups.Describe().Files);
    }

    [Fact]
    public void A_backup_that_cannot_be_written_is_told_and_tried_again()
    {
        Directory.Delete(_shop.Paths.BackupsFolder);
        File.WriteAllText(_shop.Paths.BackupsFolder, "in the way");
        Assert.ThrowsAny<IOException>(() => _shop.Backups.CreateNow(BackupKinds.Daily));

        File.Delete(_shop.Paths.BackupsFolder);
        Directory.CreateDirectory(_shop.Paths.BackupsFolder);
        Assert.NotNull(Backup(_shop, Owner(_shop)));
    }

    [Fact]
    public void While_a_restore_runs_every_other_request_is_refused()
    {
        var token = Owner(_shop);
        using var started = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        var restore = new Thread(() => _shop.Backups.Gate.RunAlone(() =>
        {
            started.Set();
            finish.Wait();
        }));
        restore.Start();
        started.Wait();
        Assert.Equal(BackupErrors.Busy, _shop.Raw(RpcOperations.GetSettings, token: token).ErrorCode);
        finish.Set();
        restore.Join();
        Assert.True(_shop.Raw(RpcOperations.GetSettings, token: token).Ok);
    }

    [Fact]
    public void The_date_of_the_last_copy_is_remembered()
    {
        var token = Owner(_shop);
        Assert.Null(Describe(_shop, token).LastCopyAt);
        Assert.True(_shop.Raw(RpcOperations.BackupCopied, token: token).Ok);
        Assert.StartsWith("2026-12-21", Describe(_shop, token).LastCopyAt);
    }

    [Fact]
    public void An_old_database_is_seen_as_needing_an_upgrade_and_a_new_file_is_not()
    {
        var database = new ShopDatabase(Path.Combine(_shop.Service.Folder, "fresh.db"), "k");
        Assert.False(database.NeedsUpgrade());
        database.Migrate();
        Assert.False(database.NeedsUpgrade());
        using (var connection = database.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "DELETE FROM schema_version WHERE name LIKE '%011_%'";
            command.ExecuteNonQuery();
        }

        Assert.True(database.NeedsUpgrade());
    }

    private static string Owner(RpcHarness shop) => shop.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);

    private static BackupsInfo Describe(RpcHarness shop, string token) => WireJson.Read<BackupsInfo>(shop.Raw(RpcOperations.GetBackups, token: token).Body);

    private static string Backup(RpcHarness shop, string token)
    {
        var progress = Finish(shop, shop.Raw(RpcOperations.StartBackup, token: token));
        Assert.Null(progress.ErrorCode);
        return progress.FileName;
    }

    /// <summary>Restores and gives the error code, or null.</summary>
    private static string Restore(RpcHarness shop, string token, StartRestoreBody body) => Finish(shop, shop.Raw(RpcOperations.StartRestore, body, token)).ErrorCode;

    private static BackupProgress Finish(RpcHarness shop, RpcResponse started)
    {
        Assert.True(started.Ok, started.ErrorCode);
        var task = WireJson.Read<BackupTask>(started.Body);
        for (var i = 0; i < 400; i++)
        {
            var progress = WireJson.Read<BackupProgress>(shop.Raw(RpcOperations.GetBackupProgress, task).Body);
            if (!progress.IsRunning)
            {
                return progress;
            }

            Thread.Sleep(50);
        }

        throw new TimeoutException("The backup or restore did not finish.");
    }

    private static StartRestoreBody Incoming(RpcHarness shop, string file, string code = null)
    {
        var name = Guid.NewGuid().ToString("N");
        File.Copy(file, Path.Combine(shop.Paths.IncomingBackupsFolder, name));
        return new StartRestoreBody { IncomingName = name, RecoveryCode = code };
    }

    /// <summary>The test shop uses a fixed key; a backup for another PC needs a database whose key is the one the recovery code locks.</summary>
    private static string BackupWithRealKey(RpcHarness shop, out string code)
    {
        code = shop.Keys.ReadPendingRecoveryCode();
        var file = Path.Combine(shop.Service.Folder, "real.db");
        var real = new ShopDatabase(file, DatabaseKeyStore.UnlockKey(shop.Keys.ReadLockedKey(), code), pooled: false);
        shop.Service.Database.CopyTo(real);
        real.FoldIntoOneFile();
        SqliteConnection.ClearAllPools();
        var target = Path.Combine(shop.Service.Folder, "usb.fcsauv");
        BackupArchive.Pack(target, file, shop.Keys.ReadLockedKey(), new BackupInfo { ShopName = "Epicerie Test", SchemaVersion = real.SchemaVersion() });
        return target;
    }
}
