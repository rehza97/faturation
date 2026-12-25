using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Facturation.Data.Unit;
using Microsoft.Data.Sqlite;

namespace Facturation.Data.Repositories;

/// <summary>
/// Reads and writes one table whose rows are plain objects: the property "PriceMinor" is the column "price_minor". Text, whole numbers and
/// yes/no are supported; lists are left to the caller. A property that is only in the view used for reading is never written.
/// Table and column names come from the code, never from a message; every value travels as a parameter.
/// </summary>
/// <typeparam name="T">The row type; it must have an <c>Id</c> and a <c>ChangeNo</c>.</typeparam>
public sealed class ShopTable<T>
    where T : class, new()
{
    private static readonly Dictionary<string, PropertyInfo> Properties = typeof(T).GetProperties()
        .Where(p => p.CanWrite && (p.PropertyType == typeof(string) || p.PropertyType == typeof(long) || p.PropertyType == typeof(int) || p.PropertyType == typeof(bool)))
        .ToDictionary(p => ColumnOf(p.Name), StringComparer.Ordinal);

    /// <summary>How each column of a read goes into a row, in the order of <see cref="Properties"/>. Compiled once: a large shop has hundreds of thousands of rows.</summary>
    private static readonly Action<SqliteDataReader, T>[] Fillers = Properties.Values.Select((p, i) => FillerFor(p, i)).ToArray();

    private readonly string _table;
    private readonly string _source;
    private string[] _written;

    /// <summary>Describes the table.</summary>
    /// <param name="table">The table that is written.</param>
    /// <param name="source">The view that is read, when it is not the table itself.</param>
    public ShopTable(string table, string source = null)
    {
        _table = table;
        _source = source ?? table;
    }

    /// <summary>The row with this identifier in this shop, or null.</summary>
    public T Find(UnitOfWork unit, Guid shopId, string id) => id == null ? null : Where(unit, shopId, "id=@p0", id).FirstOrDefault();

    /// <summary>The rows that match a condition, for example <c>"kind=@p0 AND number=@p1"</c>, in no promised order.</summary>
    public List<T> Where(UnitOfWork unit, Guid shopId, string condition, params object[] values) => Read(unit, shopId, "shop_id=@shop AND " + condition, values);

    /// <summary>The rows changed after a place, oldest change first. Several rows can share a change number, so the place is a number and an identifier.</summary>
    /// <remarks>The plus sign keeps the database from choosing an index on the shop, which would read and sort the whole table for every part.</remarks>
    public List<T> Since(UnitOfWork unit, Guid shopId, long changeNo, string id, int limit) =>
        Read(unit, shopId, "+shop_id=@shop AND (change_no, id) > (@p0, @p1) ORDER BY change_no, id LIMIT @p2", changeNo, id ?? string.Empty, limit);

    /// <summary>Adds a row.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="shopId">The shop.</param>
    /// <param name="row">The row.</param>
    /// <param name="commandId">The command that caused it, for a table that keeps it; otherwise null.</param>
    public void Insert(UnitOfWork unit, Guid shopId, T row, Guid? commandId = null)
    {
        var columns = Written(unit).Append("shop_id").Concat(commandId == null ? Array.Empty<string>() : new[] { "command_id" }).ToList();
        using var command = unit.CreateCommand($"INSERT INTO {_table}({string.Join(", ", columns)}) VALUES({string.Join(", ", columns.Select(c => "@" + c))})");
        Bind(unit, command, shopId, row);
        if (commandId != null)
        {
            command.Parameters.AddWithValue("@command_id", commandId.Value.ToString());
        }

        command.ExecuteNonQuery();
    }

    /// <summary>Writes a changed row over the old one.</summary>
    public void Update(UnitOfWork unit, Guid shopId, T row)
    {
        using var command = unit.CreateCommand($"UPDATE {_table} SET {string.Join(", ", Written(unit).Where(c => c != "id").Select(c => c + "=@" + c))} WHERE id=@id AND shop_id=@shop_id");
        Bind(unit, command, shopId, row);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("The row to change in " + _table + " does not exist.");
        }
    }

    private static string ColumnOf(string property) => Regex.Replace(property, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

    private static object ToCell(object value) => value switch
    {
        null => DBNull.Value,
        bool flag => flag ? 1L : 0L,
        _ => value,
    };

    private static Action<SqliteDataReader, T> FillerFor(PropertyInfo property, int column)
    {
        Action<T, TValue> Setter<TValue>() => (Action<T, TValue>)property.GetSetMethod().CreateDelegate(typeof(Action<T, TValue>));
        if (property.PropertyType == typeof(string))
        {
            var setText = Setter<string>();
            return (reader, row) => setText(row, reader.IsDBNull(column) ? null : reader.GetString(column));
        }

        if (property.PropertyType == typeof(bool))
        {
            var setFlag = Setter<bool>();
            return (reader, row) => setFlag(row, reader.GetInt64(column) != 0);
        }

        if (property.PropertyType == typeof(int))
        {
            var setNumber = Setter<int>();
            return (reader, row) => setNumber(row, reader.GetInt32(column));
        }

        var setLong = Setter<long>();
        return (reader, row) => setLong(row, reader.GetInt64(column));
    }

    /// <summary>The columns of the table that the row type has. Asked from the database once.</summary>
    private string[] Written(UnitOfWork unit)
    {
        if (_written == null)
        {
            using var command = unit.CreateCommand("SELECT name FROM pragma_table_info('" + _table + "')");
            using var reader = command.ExecuteReader();
            var names = new List<string>();
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
            }

            _written = names.Where(Properties.ContainsKey).ToArray();
        }

        return _written;
    }

    private void Bind(UnitOfWork unit, SqliteCommand command, Guid shopId, T row)
    {
        foreach (var column in Written(unit))
        {
            command.Parameters.AddWithValue("@" + column, ToCell(Properties[column].GetValue(row)));
        }

        command.Parameters.AddWithValue("@shop_id", shopId.ToString());
    }

    private List<T> Read(UnitOfWork unit, Guid shopId, string condition, params object[] values)
    {
        using var command = unit.CreateCommand($"SELECT {string.Join(", ", Properties.Keys)} FROM {_source} WHERE {condition}");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters.AddWithValue("@p" + i.ToString(CultureInfo.InvariantCulture), ToCell(values[i]));
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            var row = new T();
            foreach (var fill in Fillers)
            {
                fill(reader, row);
            }

            rows.Add(row);
        }

        return rows;
    }
}
