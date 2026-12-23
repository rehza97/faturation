using System;
using System.Collections.Generic;
using Facturation.Core.Text;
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

    /// <summary>Finds a customer of the shop by code, ignoring letter case, or null. The shop is part of the question so the database can use its index.</summary>
    public CustomerRecord FindByCode(UnitOfWork unit, Guid shopId, string code)
    {
        using var command = unit.CreateCommand("SELECT " + Columns + " FROM customer WHERE shop_id=@shop AND lower(customer_code)=lower(@code)");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@code", code);
        return ReadOne(command);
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

    /// <summary>
    /// One page of the customers whose name, code or phone contains <paramref name="search"/> (ignoring case and accents; empty for all),
    /// in name order. <paramref name="total"/> is how many customers match in all.
    /// </summary>
    public List<CustomerRecord> Page(UnitOfWork unit, string search, int offset, int limit, out int total)
    {
        var words = TextFolding.Fold((search ?? string.Empty).Trim());
        if (words.Length == 0)
        {
            // No search words: a plain count and the name index give the page without computing anything for every row.
            using (var count = unit.CreateCommand("SELECT count(*) FROM customer"))
            {
                total = Convert.ToInt32(count.ExecuteScalar());
            }

            using var all = unit.CreateCommand("SELECT " + Columns + ", 0 FROM customer ORDER BY lower(display_name), id LIMIT @limit OFFSET @offset");
            all.Parameters.AddWithValue("@limit", limit);
            all.Parameters.AddWithValue("@offset", offset);
            return ReadPage(all, out _);
        }

        // With search words the table is read once: the same pass finds the matches, counts them and keeps the page.
        const string Where = "(instr(fold(display_name),@q)>0 OR instr(fold(customer_code),@q)>0 OR instr(fold(phone),@q)>0)";
        List<CustomerRecord> list;
        using (var command = unit.CreateCommand(
            "SELECT " + Columns + ", count(*) OVER () FROM customer WHERE " + Where + " ORDER BY lower(display_name), id LIMIT @limit OFFSET @offset"))
        {
            command.Parameters.AddWithValue("@q", words);
            command.Parameters.AddWithValue("@limit", limit);
            command.Parameters.AddWithValue("@offset", offset);
            list = ReadPage(command, out total);
        }

        if (list.Count == 0 && offset > 0)
        {
            // A page past the last match carries no rows to read the count from.
            using var count = unit.CreateCommand("SELECT count(*) FROM customer WHERE " + Where);
            count.Parameters.AddWithValue("@q", words);
            total = Convert.ToInt32(count.ExecuteScalar());
        }

        return list;
    }

    private static List<CustomerRecord> ReadPage(SqliteCommand command, out int total)
    {
        total = 0;
        using var reader = command.ExecuteReader();
        var list = new List<CustomerRecord>();
        while (reader.Read())
        {
            list.Add(Read(reader));
            total = (int)reader.GetInt64(8);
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
