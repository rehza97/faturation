using System;
using System.IO;
using Facturation.Data;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>Runs against a real temporary encrypted file, never a mock (docs/CODING_STYLE.md).</summary>
public class ShopDatabaseTests
{
    private static string NewTempDatabasePath() => Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");

    [Fact]
    public void E02_wrong_key_cannot_read_the_database()
    {
        var path = NewTempDatabasePath();
        new ShopDatabase(path, "right-key").Migrate();

        Assert.ThrowsAny<Exception>(() =>
        {
            using var connection = new ShopDatabase(path, "wrong-key").Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM shop";
            command.ExecuteScalar();
        });
    }

    [Fact]
    public void E20_financial_events_cannot_be_deleted()
    {
        var database = new ShopDatabase(NewTempDatabasePath(), "key");
        database.Migrate();

        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO financial_event VALUES('e1','s',1,1,'t',x'00',NULL,x'01','now')";
        command.ExecuteNonQuery();

        command.CommandText = "DELETE FROM financial_event";
        Assert.ThrowsAny<Exception>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void Migrating_twice_applies_each_script_only_once()
    {
        var database = new ShopDatabase(NewTempDatabasePath(), "key");
        database.Migrate();
        var afterFirst = CountAppliedScripts(database);
        database.Migrate();

        Assert.True(afterFirst >= 2, "001_init and 002_audit must both be applied");
        Assert.Equal(afterFirst, CountAppliedScripts(database));
    }

    private static long CountAppliedScripts(ShopDatabase database)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM schema_version";
        return (long)command.ExecuteScalar();
    }
}
