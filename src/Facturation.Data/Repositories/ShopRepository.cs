using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>The shop record. v1 has exactly one shop per installation (blueprint model rules).</summary>
public sealed class ShopRepository
{
    /// <summary>The shop's identifier, or null when the first-run setup has not happened yet.</summary>
    public Guid? FindShopId(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT id FROM shop LIMIT 1");
        var value = command.ExecuteScalar();
        return value == null ? null : Guid.Parse((string)value);
    }

    /// <summary>Creates the shop. The caller has already checked there is none.</summary>
    public void Insert(UnitOfWork unit, Guid id, string legalName)
    {
        using var command = unit.CreateCommand("INSERT INTO shop(id, legal_name) VALUES(@id, @name)");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@name", legalName);
        command.ExecuteNonQuery();
    }
}
