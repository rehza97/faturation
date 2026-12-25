using System;
using System.Collections.Generic;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>Reads and writes the shop's settings. It does not know which names or values are allowed: the handler checks that.</summary>
public sealed class SettingsRepository
{
    /// <summary>Every saved setting of a shop, by name.</summary>
    public Dictionary<string, string> All(UnitOfWork unit, Guid shopId)
    {
        using var command = unit.CreateCommand("SELECT name, value FROM shop_setting WHERE shop_id=@shop ORDER BY name");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        using var reader = command.ExecuteReader();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            values[reader.GetString(0)] = reader.GetString(1);
        }

        return values;
    }

    /// <summary>When a setting was last saved, or null when it never was.</summary>
    public DateTimeOffset? SavedAt(UnitOfWork unit, Guid shopId, string name)
    {
        using var command = unit.CreateCommand("SELECT updated_at FROM shop_setting WHERE shop_id=@shop AND name=@name");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@name", name);
        return command.ExecuteScalar() is string text ? DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Saves one setting, over the old value if there is one.</summary>
    public void Save(UnitOfWork unit, Guid shopId, string name, string value, Guid actorId, Guid commandId, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO shop_setting(shop_id, name, value, updated_at, actor_id, command_id) VALUES(@shop, @name, @value, @now, @actor, @cmd) "
            + "ON CONFLICT(shop_id, name) DO UPDATE SET value=excluded.value, updated_at=excluded.updated_at, actor_id=excluded.actor_id, command_id=excluded.command_id");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@value", value);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
    }
}
