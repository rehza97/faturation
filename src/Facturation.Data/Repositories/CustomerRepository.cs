using System;
using System.Collections.Generic;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Repositories;

/// <summary>Reads and writes customer profiles. Nothing is ever deleted: a customer is switched off.</summary>
public sealed class CustomerRepository
{
    private const string Columns = "id, shop_id, customer_code, display_name, phone, address, notes, active";

    /// <summary>Finds a customer by identifier, or null.</summary>
    public CustomerRecord FindById(UnitOfWork unit, Guid id)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM customer WHERE id=@id");
        command.Parameters.AddWithValue("@id", id.ToString());
        return ReadOne(command);
    }

    /// <summary>Finds a customer by code, ignoring letter case, or null.</summary>
    public CustomerRecord FindByCode(UnitOfWork unit, string code)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM customer WHERE lower(customer_code)=lower(@code)");
        command.Parameters.AddWithValue("@code", code);
        return ReadOne(command);
    }

    /// <summary>Every customer code in use, for choosing the next automatic one.</summary>
    public List<string> AllCodes(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT customer_code FROM customer");
        using var reader = command.ExecuteReader();
        var codes = new List<string>();
        while (reader.Read())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    /// <summary>Adds a customer. The caller has already checked the code is free.</summary>
    public void Insert(UnitOfWork unit, CustomerRecord customer, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO customer(id, shop_id, customer_code, display_name, phone, address, notes, active, created_at, updated_at) "
            + "VALUES(@id, @shop, @code, @name, @phone, @address, @notes, @active, @now, @now)");
        Bind(command, customer);
        command.Parameters.AddWithValue("@shop", customer.ShopId.ToString());
        command.Parameters.AddWithValue("@code", customer.Code);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>Changes a customer's details. The code is never changed.</summary>
    public void Update(UnitOfWork unit, CustomerRecord customer, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "UPDATE customer SET display_name=@name, phone=@phone, address=@address, notes=@notes, active=@active, updated_at=@now WHERE id=@id");
        Bind(command, customer);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.ExecuteNonQuery();
    }

    /// <summary>Every customer by name.</summary>
    public List<CustomerRecord> List(UnitOfWork unit)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM customer ORDER BY lower(display_name), id");
        using var reader = command.ExecuteReader();
        var list = new List<CustomerRecord>();
        while (reader.Read())
        {
            list.Add(Read(reader));
        }

        return list;
    }

    private static void Bind(SqliteCommand command, CustomerRecord customer)
    {
        command.Parameters.AddWithValue("@id", customer.Id.ToString());
        command.Parameters.AddWithValue("@name", customer.Name);
        command.Parameters.AddWithValue("@phone", (object)customer.Phone ?? DBNull.Value);
        command.Parameters.AddWithValue("@address", (object)customer.Address ?? DBNull.Value);
        command.Parameters.AddWithValue("@notes", (object)customer.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("@active", customer.Active ? 1 : 0);
    }

    private static CustomerRecord ReadOne(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    private static CustomerRecord Read(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        ShopId = Guid.Parse(reader.GetString(1)),
        Code = reader.GetString(2),
        Name = reader.GetString(3),
        Phone = reader.IsDBNull(4) ? null : reader.GetString(4),
        Address = reader.IsDBNull(5) ? null : reader.GetString(5),
        Notes = reader.IsDBNull(6) ? null : reader.GetString(6),
        Active = reader.GetInt64(7) != 0,
    };
}
