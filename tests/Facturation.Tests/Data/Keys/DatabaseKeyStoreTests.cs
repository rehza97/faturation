using System;
using System.IO;
using System.Linq;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Data.Keys;

/// <summary>Real files, real Windows DPAPI, real SQLCipher database. No mocks.</summary>
public class DatabaseKeyStoreTests
{
    private readonly string _folder = TempFolder.Create();

    private string DatabaseFile => Path.Combine(_folder, "shop.db");

    private DatabaseKeyStore NewStore() => new(_folder, DatabaseFile);

    private static void CanOpen(string databaseFile, string key)
    {
        using var connection = new ShopDatabase(databaseFile, key).Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM shop";
        command.ExecuteScalar();
    }

    [Fact]
    public void First_start_creates_the_key_and_a_recovery_code()
    {
        var result = NewStore().LoadOrCreate();

        Assert.True(result.WasCreated);
        Assert.False(string.IsNullOrEmpty(result.Key));
        Assert.True(RecoveryCode.TryParse(result.NewRecoveryCode, out _));
    }

    [Fact]
    public void The_same_key_comes_back_after_a_restart_and_the_code_is_not_shown_again()
    {
        var first = NewStore().LoadOrCreate();
        var second = NewStore().LoadOrCreate();

        Assert.Equal(first.Key, second.Key);
        Assert.False(second.WasCreated);
        Assert.Null(second.NewRecoveryCode);
    }

    [Fact]
    public void E01_the_key_is_not_stored_in_clear_and_the_database_file_is_not_readable_text()
    {
        var result = NewStore().LoadOrCreate();
        var database = new ShopDatabase(DatabaseFile, result.Key);
        database.Migrate();

        var keyFile = File.ReadAllBytes(Path.Combine(_folder, "db.key"));
        var rawKey = Convert.FromBase64String(result.Key);
        Assert.False(Contains(keyFile, rawKey));
        Assert.DoesNotContain(result.Key, File.ReadAllText(Path.Combine(_folder, "db.key"), System.Text.Encoding.GetEncoding("iso-8859-1")));

        SqliteConnection.ClearAllPools();
        var header = File.ReadAllBytes(DatabaseFile).Take(15).ToArray();
        Assert.NotEqual("SQLite format 3", System.Text.Encoding.ASCII.GetString(header));
    }

    [Fact]
    public void E02_a_wrong_key_cannot_open_the_database()
    {
        var result = NewStore().LoadOrCreate();
        new ShopDatabase(DatabaseFile, result.Key).Migrate();

        CanOpen(DatabaseFile, result.Key);
        Assert.ThrowsAny<Exception>(() => CanOpen(DatabaseFile, "another-key"));
    }

    [Fact]
    public void E02_a_missing_key_file_with_an_existing_database_stops_and_changes_nothing()
    {
        var result = NewStore().LoadOrCreate();
        new ShopDatabase(DatabaseFile, result.Key).Migrate();
        File.Delete(Path.Combine(_folder, "db.key"));
        var before = Snapshot();

        Assert.Throws<KeyUnavailableException>(() => NewStore().LoadOrCreate());

        Assert.Equal(before, Snapshot());
        Assert.False(File.Exists(Path.Combine(_folder, "db.key")));
    }

    [Fact]
    public void E02_a_damaged_key_file_stops_and_changes_nothing()
    {
        var result = NewStore().LoadOrCreate();
        new ShopDatabase(DatabaseFile, result.Key).Migrate();
        File.WriteAllBytes(Path.Combine(_folder, "db.key"), new byte[] { 1, 2, 3 });
        var before = Snapshot();

        Assert.Throws<KeyUnavailableException>(() => NewStore().LoadOrCreate());

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void E59_a_new_pc_rebinds_the_key_with_the_recovery_code()
    {
        var created = NewStore().LoadOrCreate();
        new ShopDatabase(DatabaseFile, created.Key).Migrate();

        // "New PC": the folder is copied, but this installation's Windows cannot unlock the old db.key.
        var otherPc = new DatabaseKeyStore(_folder, DatabaseFile, new DpapiKeyProtector("another-pc"));
        Assert.Throws<KeyUnavailableException>(() => otherPc.LoadOrCreate());

        otherPc.RestoreFromRecoveryCode(created.NewRecoveryCode);

        var restored = otherPc.LoadOrCreate();
        Assert.Equal(created.Key, restored.Key);
        CanOpen(DatabaseFile, restored.Key);
    }

    [Fact]
    public void E58_a_wrong_or_mistyped_code_is_refused_and_nothing_is_written()
    {
        var created = NewStore().LoadOrCreate();
        new ShopDatabase(DatabaseFile, created.Key).Migrate();
        var otherPc = new DatabaseKeyStore(_folder, DatabaseFile, new DpapiKeyProtector("another-pc"));
        var before = Snapshot();

        var wrongButValid = RecoveryCode.Format(RecoveryCode.NewSecret());
        Assert.Throws<KeyUnavailableException>(() => otherPc.RestoreFromRecoveryCode(wrongButValid));
        Assert.Throws<KeyUnavailableException>(() => otherPc.RestoreFromRecoveryCode("ABCD-EFGH"));
        Assert.Throws<KeyUnavailableException>(() => otherPc.RestoreFromRecoveryCode(null));

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void E58_a_changed_recovery_file_is_refused()
    {
        var created = NewStore().LoadOrCreate();
        var wrapFile = Path.Combine(_folder, "recovery.wrap");
        var bytes = File.ReadAllBytes(wrapFile);
        bytes[bytes.Length - 1] ^= 1;
        File.WriteAllBytes(wrapFile, bytes);

        Assert.Throws<KeyUnavailableException>(() => NewStore().RestoreFromRecoveryCode(created.NewRecoveryCode));
    }

    [Fact]
    public void The_pending_code_is_stored_locked_and_removed_once_confirmed()
    {
        var store = NewStore();
        var created = store.LoadOrCreate();

        Assert.True(store.HasPendingRecoveryCode);
        Assert.Equal(created.NewRecoveryCode, store.ReadPendingRecoveryCode());
        var stored = File.ReadAllText(Path.Combine(_folder, "recovery-pending.dat"), System.Text.Encoding.GetEncoding("iso-8859-1"));
        Assert.DoesNotContain(created.NewRecoveryCode.Replace("-", string.Empty).Substring(0, 12), stored.Replace("-", string.Empty));

        store.ConfirmRecoveryCodeSaved();

        Assert.False(store.HasPendingRecoveryCode);
        Assert.Null(store.ReadPendingRecoveryCode());
    }

    [Fact]
    public void A_crash_before_the_key_file_was_written_simply_starts_over()
    {
        NewStore().LoadOrCreate();
        File.Delete(Path.Combine(_folder, "db.key")); // no database yet, so this is a half-finished first start

        var again = NewStore().LoadOrCreate();

        Assert.True(again.WasCreated);
    }

    /// <summary>Every file in the folder, byte for byte. Pooled connections are closed first so the database file is not locked.</summary>
    private string Snapshot()
    {
        SqliteConnection.ClearAllPools();
        return string.Join("|", Directory.GetFiles(_folder).OrderBy(f => f).Select(f => Path.GetFileName(f) + ":" + Convert.ToBase64String(File.ReadAllBytes(f))));
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.Skip(i).Take(needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }
}
