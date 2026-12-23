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

    /// <summary>Opens a connection to <paramref name="database"/> and starts the transaction.</summary>
    public UnitOfWork(ShopDatabase database)
    {
        _connection = database.Open();
        _transaction = _connection.BeginTransaction(deferred: false);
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
        if (!_finished)
        {
            _transaction.Rollback();
        }

        _transaction.Dispose();
        _connection.Dispose();
    }
}
