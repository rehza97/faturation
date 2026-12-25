using System;
using System.Collections.Generic;
using System.Globalization;
using Facturation.Core;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Repositories;

/// <summary>Reads and writes users. Users are never deleted: deactivating keeps the row so the history still points at a person.</summary>
public sealed class UserRepository
{
    private const string Columns = "id, shop_id, username, password_hash, role, active, failed_count, lockout_level, locked_until, must_change";

    /// <summary>Finds a user by the typed name, ignoring letter case. Returns null when there is none.</summary>
    public UserRecord FindByUsername(UnitOfWork unit, string username)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM app_user WHERE lower(username)=lower(@name)");
        command.Parameters.AddWithValue("@name", username);
        return ReadOne(command);
    }

    /// <summary>Finds a user by identifier. Returns null when there is none.</summary>
    public UserRecord FindById(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM app_user WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        return ReadOne(command);
    }

    /// <summary>Every user of the shop, by name. Deactivated users are included (their history still points at them).</summary>
    public System.Collections.Generic.List<UserRecord> ListAll(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM app_user ORDER BY lower(username)");
        using var reader = command.ExecuteReader();
        var users = new System.Collections.Generic.List<UserRecord>();
        while (reader.Read())
        {
            users.Add(Read(reader));
        }

        return users;
    }

    /// <summary>How many active owners the shop has. The last one can never be deactivated.</summary>
    public int CountActiveOwners(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT count(*) FROM app_user WHERE role=@role AND active=1");
        command.Parameters.AddWithValue("@role", Role.Owner.ToString());
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>Adds a new user. The caller has already checked the name is free.</summary>
    public void Insert(UnitOfWork unit, UserRecord user, DateTimeOffset createdAt)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO app_user(id, shop_id, username, password_hash, role, active, created_at, must_change) VALUES(@id, @shop, @name, @hash, @role, 1, @at, @must)");
        command.Parameters.AddWithValue("@id", user.Id.ToString());
        command.Parameters.AddWithValue("@shop", user.ShopId.ToString());
        command.Parameters.AddWithValue("@name", user.Username);
        command.Parameters.AddWithValue("@hash", user.PasswordHash);
        command.Parameters.AddWithValue("@role", user.Role.ToString());
        command.Parameters.AddWithValue("@at", createdAt.ToString("o"));
        command.Parameters.AddWithValue("@must", user.MustChange ? 1 : 0);
        command.ExecuteNonQuery();
    }

    /// <summary>Stores the sign-in counters after a wrong answer, a lockout or a success.</summary>
    public void SaveLockState(UnitOfWork unit, Guid id, int failedCount, int lockoutLevel, DateTimeOffset? lockedUntil)
    {
        using var command = unit.CreateCommand("UPDATE app_user SET failed_count=@failed, lockout_level=@level, locked_until=@until WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@failed", failedCount);
        command.Parameters.AddWithValue("@level", lockoutLevel);
        command.Parameters.AddWithValue("@until", lockedUntil?.ToString("o") ?? (object)DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Deactivates a user (or turns them back on). The row, the name and every audit line stay.</summary>
    public void SetActive(UnitOfWork unit, Guid id, bool active, DateTimeOffset at)
    {
        using var command = unit.CreateCommand("UPDATE app_user SET active=@active, deactivated_at=@at WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@active", active ? 1 : 0);
        command.Parameters.AddWithValue("@at", active ? (object)DBNull.Value : at.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>Stores a new password hash and clears the lockout.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="id">The user.</param>
    /// <param name="passwordHash">The hash.</param>
    /// <param name="mustChange">True when somebody else chose the secret, so the person must choose another one at the next sign-in.</param>
    public void SetPasswordHash(UnitOfWork unit, Guid id, string passwordHash, bool mustChange)
    {
        using var command = unit.CreateCommand("UPDATE app_user SET password_hash=@hash, must_change=@must, failed_count=0, lockout_level=0, locked_until=NULL WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@hash", passwordHash);
        command.Parameters.AddWithValue("@must", mustChange ? 1 : 0);
        command.ExecuteNonQuery();
    }

    /// <summary>Changes what a user may do. Takes effect on that user's next request.</summary>
    public void SetRole(UnitOfWork unit, Guid id, Role role)
    {
        using var command = unit.CreateCommand("UPDATE app_user SET role=@role WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@role", role.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>What the owner changed for this person compared with the role: the right, and whether it was given or taken away.</summary>
    public Dictionary<string, bool> RightsChanged(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand("SELECT right_key, allowed FROM user_right WHERE user_id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        using var reader = command.ExecuteReader();
        var changes = new Dictionary<string, bool>(StringComparer.Ordinal);
        while (reader.Read())
        {
            changes[reader.GetString(0)] = reader.GetInt32(1) == 1;
        }

        return changes;
    }

    /// <summary>Replaces what was changed for this person.</summary>
    public void ReplaceRights(UnitOfWork unit, Guid id, IReadOnlyDictionary<string, bool> changes)
    {
        using (var clear = unit.CreateCommand("DELETE FROM user_right WHERE user_id=@id"))
        {
            clear.Parameters.AddWithValue("@id", id.ToString());
            clear.ExecuteNonQuery();
        }

        foreach (var change in changes)
        {
            using var insert = unit.CreateCommand("INSERT INTO user_right(user_id, right_key, allowed) VALUES(@id, @key, @allowed)");
            insert.Parameters.AddWithValue("@id", id.ToString());
            insert.Parameters.AddWithValue("@key", change.Key);
            insert.Parameters.AddWithValue("@allowed", change.Value ? 1 : 0);
            insert.ExecuteNonQuery();
        }
    }

    private static UserRecord ReadOne(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    private static UserRecord Read(SqliteDataReader reader)
    {
        return new UserRecord
        {
            Id = Guid.Parse(reader.GetString(0)),
            ShopId = Guid.Parse(reader.GetString(1)),
            Username = reader.GetString(2),
            PasswordHash = reader.GetString(3),
            Role = (Role)Enum.Parse(typeof(Role), reader.GetString(4)),
            Active = reader.GetInt32(5) == 1,
            FailedCount = reader.GetInt32(6),
            LockoutLevel = reader.GetInt32(7),
            LockedUntil = reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8), CultureInfo.InvariantCulture),
            MustChange = reader.GetInt32(9) == 1,
        };
    }
}
