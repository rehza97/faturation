using System;
using System.Globalization;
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

    /// <summary>When the shop was created (its owner is created with it), or null when there is none.</summary>
    public DateTimeOffset? CreatedAt(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT min(created_at) FROM app_user");
        return command.ExecuteScalar() is string text ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The shop's legal name, as printed on invoices.</summary>
    public string LegalName(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand("SELECT legal_name FROM shop WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        return (string)command.ExecuteScalar();
    }

    /// <summary>Changes the legal name. Invoices already issued keep the name they were issued with.</summary>
    public void Rename(UnitOfWork unit, Guid id, string legalName)
    {
        using var command = unit.CreateCommand("UPDATE shop SET legal_name=@name WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@name", legalName);
        command.ExecuteNonQuery();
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
