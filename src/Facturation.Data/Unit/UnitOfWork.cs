using System;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Unit;

/// <summary>
/// One database transaction around one command. Everything done through it is saved together by <see cref="Commit"/>,
/// or not at all: disposing without committing undoes every change (tests E42, E122).
/// The transaction takes the write lock immediately, so two writers can never interleave.
/// </summary>
public sealed class UnitOfWork : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SqliteTransaction _transaction;
    private bool _finished;

    /// <summary>Opens a connection to <paramref name="database"/> and starts the transaction (taking the write lock at once).</summary>
    public UnitOfWork(ShopDatabase database)
        : this(database, forReadingOnly: false)
    {
    }

    /// <summary>
    /// Same, but with <paramref name="forReadingOnly"/> set it does not take the write lock, so reading (for example checking a signed-in
    /// user on every request) never blocks a writer. Do not write through a reading unit.
    /// </summary>
    public UnitOfWork(ShopDatabase database, bool forReadingOnly)
    {
        _connection = database.Open();
        try
        {
            _transaction = _connection.BeginTransaction(deferred: forReadingOnly);
        }
        catch
        {
            // The database is busy or broken: do not leave the file held open by a connection nobody owns.
            _connection.Dispose();
            throw;
        }
    }

    /// <summary>Makes a command that runs inside this transaction. The caller disposes it.</summary>
    public SqliteCommand CreateCommand(string sql)
    {
        var command = _connection.CreateCommand();
        command.Transaction = _transaction;
        command.CommandText = sql;
        return command;
    }

    /// <summary>Saves every change made through this unit.</summary>
    public void Commit()
    {
        _transaction.Commit();
        _finished = true;
    }

    /// <summary>Undoes everything that was not committed, then closes the connection.</summary>
    public void Dispose()
    {
        try
        {
            if (!_finished)
            {
                _transaction.Rollback();
            }
        }
        catch (Exception ex) when (ex is SqliteException || ex is InvalidOperationException)
        {
            // The connection is already broken. Closing it below discards the open transaction anyway, and a second
            // error here must not hide the first one that made us get here.
        }
        finally
        {
            _transaction.Dispose();
            _connection.Dispose();
        }
    }
}
