using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Facturation.Core.Text;
using Microsoft.Data.Sqlite;

namespace Facturation.Data;

/// <summary>
/// The encrypted shop database (SQLCipher). It opens connections with the right settings and applies
/// the numbered SQL scripts in <c>Migrations/</c> exactly once each, in order.
/// Only the Windows service ever uses this class; the screens never touch the database.
/// </summary>
public sealed class ShopDatabase
{
    private const int BusyWaitSeconds = 5;

    private readonly string _connectionString;

    /// <summary>Prepares access to the database file at <paramref name="path"/>, encrypted with <paramref name="key"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="key">The key.</param>
    /// <param name="pooled">False for a file that must be free again as soon as its connection is closed (a copy being checked).</param>
    public ShopDatabase(string path, string key, bool pooled = true)
    {
        SQLitePCL.Batteries_V2.Init();
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Password = key,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = pooled,

            // The provider applies this wait to every command and overrides any busy_timeout pragma, so it is the one that counts.
            DefaultTimeout = BusyWaitSeconds,
        }.ToString();
    }

    /// <summary>
    /// Opens a connection with write-ahead logging (readers do not block the writer),
    /// foreign keys enforced, and a 5 second wait when the database is busy (then it throws instead of freezing the caller).
    /// The caller must dispose the connection.
    /// </summary>
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            Execute(connection, "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;");
            // fold(text): lower case without accents, used by searches (see TextFolding).
            connection.CreateFunction("fold", (string text) => TextFolding.Fold(text), isDeterministic: true);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Creates or upgrades the database structure. Safe to call on every start: finished scripts are skipped.</summary>
    public void Migrate()
    {
        using var connection = Open();
        Execute(connection, "CREATE TABLE IF NOT EXISTS schema_version(name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)");

        var assembly = Assembly.GetExecutingAssembly();
        foreach (var script in Scripts())
        {
            if (WasApplied(connection, script))
            {
                continue;
            }

            using var reader = new StreamReader(assembly.GetManifestResourceStream(script));
            ApplyScript(connection, script, reader.ReadToEnd());
        }
    }

    /// <summary>How many structure scripts have been applied. Shown to the screens so a mismatch between program and database is visible (test E63).</summary>
    public int SchemaVersion()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM schema_version";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>The number of structure scripts this program knows. A database with more comes from a newer program.</summary>
    public static int KnownScripts => Scripts().Length;

    /// <summary>True for an existing database that <see cref="Migrate"/> would change. A brand-new file gives false: there is nothing to protect yet.</summary>
    public bool NeedsUpgrade()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='schema_version'";
        return (long)command.ExecuteScalar() > 0 && Scripts().Any(script => !WasApplied(connection, script));
    }

    /// <summary>True when the key opens the file and its content is sound.</summary>
    public bool IsSound()
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check(1)";
            return (string)command.ExecuteScalar() == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies this database over the one of <paramref name="target"/>, in one transaction: it is copied whole or not at all, even if the power fails.
    /// The two may have different keys; the copy is encrypted with the target's own. Work can go on in this database meanwhile.
    /// </summary>
    public void CopyTo(ShopDatabase target)
    {
        using var from = Open();
        using var to = target.Open();
        from.BackupDatabase(to);
    }

    /// <summary>Puts everything in the one database file, without the companion files SQLite uses while it works. Call it when nobody else has the file open.</summary>
    public void FoldIntoOneFile()
    {
        using var connection = Open();
        Execute(connection, "PRAGMA journal_mode=DELETE;");
    }

    private static string[] Scripts() => Assembly.GetExecutingAssembly().GetManifestResourceNames()
        .Where(name => name.EndsWith(".sql", StringComparison.Ordinal)).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    private static bool WasApplied(SqliteConnection connection, string script)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM schema_version WHERE name=@name";
        command.Parameters.AddWithValue("@name", script);
        return (long)command.ExecuteScalar() > 0;
    }

    /// <summary>Runs one script and records it in the same transaction, so a failure leaves no half-applied change.</summary>
    private static void ApplyScript(SqliteConnection connection, string script, string sql)
    {
        using var transaction = connection.BeginTransaction();

        using (var run = connection.CreateCommand())
        {
            run.Transaction = transaction;
            run.CommandText = sql;
            run.ExecuteNonQuery();
        }

        using (var record = connection.CreateCommand())
        {
            record.Transaction = transaction;
            record.CommandText = "INSERT INTO schema_version VALUES(@name, @time)";
            record.Parameters.AddWithValue("@name", script);
            record.Parameters.AddWithValue("@time", DateTime.UtcNow.ToString("o"));
            record.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
