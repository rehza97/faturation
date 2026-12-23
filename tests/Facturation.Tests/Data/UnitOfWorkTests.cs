using System;
using System.IO;
using Facturation.Data;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>The transaction wrapper behind every command: all or nothing, and it never leaves the database locked or the file held open.</summary>
public class UnitOfWorkTests
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "uow-" + Guid.NewGuid() + ".db");
    private readonly ShopDatabase _database;

    public UnitOfWorkTests()
    {
        _database = new ShopDatabase(_path, "key");
        _database.Migrate();
        using var connection = _database.Open();
        Run(connection, "CREATE TABLE t(v TEXT)");
    }

    [Fact]
    public void Commit_saves_what_was_written()
    {
        using (var unit = new UnitOfWork(_database))
        {
            Write(unit, "kept");
            unit.Commit();
        }

        Assert.Equal(1L, Count());
    }

    [Fact]
    public void Disposing_without_commit_undoes_what_was_written()
    {
        using (var unit = new UnitOfWork(_database))
        {
            Write(unit, "lost");
        }

        Assert.Equal(0L, Count());
    }

    [Fact]
    public void A_unit_that_cannot_start_because_the_database_is_busy_throws_and_does_not_leave_the_file_held_open()
    {
        using (var blocker = _database.Open())
        {
            Run(blocker, "BEGIN IMMEDIATE"); // another writer holds the lock

            Assert.ThrowsAny<SqliteException>(() => new UnitOfWork(_database));

            Run(blocker, "ROLLBACK");
        }

        SqliteConnection.ClearAllPools();
        File.Delete(_path); // fails with an IOException if the failed unit left its connection open
        Assert.False(File.Exists(_path));
    }

    private long Count()
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM t";
        return (long)command.ExecuteScalar();
    }

    private static void Write(UnitOfWork unit, string value)
    {
        using var command = unit.CreateCommand("INSERT INTO t VALUES(@v)");
        command.Parameters.AddWithValue("@v", value);
        command.ExecuteNonQuery();
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
