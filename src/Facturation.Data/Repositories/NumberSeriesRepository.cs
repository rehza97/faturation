using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>
/// The counters that give out numbers: invoice numbers (one series per year) and customer codes. A number is taken inside the same transaction
/// that uses it, so two requests can never get the same one and a failed request gives its number back.
/// </summary>
public sealed class NumberSeriesRepository
{
    /// <summary>The kind of the invoice counter; its key is the year, for example "2026".</summary>
    public const string InvoiceKind = "invoice";

    /// <summary>The kind of the customer code counter; its key is empty.</summary>
    public const string CustomerKind = "customer";

    /// <summary>Takes the next number of a series (the first one is 1) and moves the counter on.</summary>
    public long Allocate(UnitOfWork unit, Guid shopId, string kind, string seriesKey)
    {
        using (var create = unit.CreateCommand(
            "INSERT OR IGNORE INTO number_series(id, shop_id, kind, series_key, next_number) VALUES(@id, @shop, @kind, @key, 1)"))
        {
            Bind(create, shopId, kind, seriesKey);
            create.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
            create.ExecuteNonQuery();
        }

        long number;
        using (var read = unit.CreateCommand("SELECT next_number FROM number_series WHERE shop_id=@shop AND kind=@kind AND series_key=@key"))
        {
            Bind(read, shopId, kind, seriesKey);
            number = Convert.ToInt64(read.ExecuteScalar());
        }

        using var move = unit.CreateCommand("UPDATE number_series SET next_number = next_number + 1 WHERE shop_id=@shop AND kind=@kind AND series_key=@key");
        Bind(move, shopId, kind, seriesKey);
        move.ExecuteNonQuery();
        return number;
    }

    /// <summary>Makes sure the next number of a series is at least <paramref name="nextNumber"/> (used when a person types a customer code that is ahead of the counter).</summary>
    public void RaiseTo(UnitOfWork unit, Guid shopId, string kind, string seriesKey, long nextNumber)
    {
        using (var create = unit.CreateCommand(
            "INSERT OR IGNORE INTO number_series(id, shop_id, kind, series_key, next_number) VALUES(@id, @shop, @kind, @key, 1)"))
        {
            Bind(create, shopId, kind, seriesKey);
            create.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
            create.ExecuteNonQuery();
        }

        using var raise = unit.CreateCommand("UPDATE number_series SET next_number = @next WHERE shop_id=@shop AND kind=@kind AND series_key=@key AND next_number < @next");
        Bind(raise, shopId, kind, seriesKey);
        raise.Parameters.AddWithValue("@next", nextNumber);
        raise.ExecuteNonQuery();
    }

    /// <summary>The latest series key used for a kind (for invoices: the latest year), or null when none exists yet. Used to spot a clock that went back.</summary>
    public string LatestKey(UnitOfWork unit, Guid shopId, string kind)
    {
        using var command = unit.CreateCommand("SELECT MAX(series_key) FROM number_series WHERE shop_id=@shop AND kind=@kind");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@kind", kind);
        var value = command.ExecuteScalar();
        return value == null || value == DBNull.Value ? null : Convert.ToString(value);
    }

    private static void Bind(Microsoft.Data.Sqlite.SqliteCommand command, Guid shopId, string kind, string seriesKey)
    {
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@kind", kind);
        command.Parameters.AddWithValue("@key", seriesKey);
    }
}
