using System;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>Real encrypted database: the counters, the unique numbers and the speed guards of the new invoice tables.</summary>
public class InvoiceDatabaseTests
{
    private readonly SecurityHarness _h = new();
    private readonly NumberSeriesRepository _numbers = new();

    [Fact]
    public void A_series_gives_1_2_3_and_each_series_counts_on_its_own()
    {
        using var unit = new UnitOfWork(_h.Database);
        Assert.Equal(1, _numbers.Allocate(unit, _h.ShopId, "invoice", "2026"));
        Assert.Equal(2, _numbers.Allocate(unit, _h.ShopId, "invoice", "2026"));
        Assert.Equal(1, _numbers.Allocate(unit, _h.ShopId, "invoice", "2027"));
        Assert.Equal(3, _numbers.Allocate(unit, _h.ShopId, "invoice", "2026"));
        Assert.Equal(1, _numbers.Allocate(unit, _h.ShopId, "customer", string.Empty));
        Assert.Equal("2027", _numbers.LatestKey(unit, _h.ShopId, "invoice"));
        Assert.Null(_numbers.LatestKey(unit, _h.ShopId, "nothing"));
    }

    [Fact]
    public void A_number_taken_in_a_transaction_that_is_not_committed_is_given_back()
    {
        using (var unit = new UnitOfWork(_h.Database))
        {
            Assert.Equal(1, _numbers.Allocate(unit, _h.ShopId, "invoice", "2026"));
        }

        using var again = new UnitOfWork(_h.Database);
        Assert.Equal(1, _numbers.Allocate(again, _h.ShopId, "invoice", "2026"));
    }

    [Fact]
    public void Raising_a_counter_only_moves_it_forward()
    {
        using var unit = new UnitOfWork(_h.Database);
        _numbers.RaiseTo(unit, _h.ShopId, "customer", string.Empty, 8);
        _numbers.RaiseTo(unit, _h.ShopId, "customer", string.Empty, 3);

        Assert.Equal(8, _numbers.Allocate(unit, _h.ShopId, "customer", string.Empty));
    }

    [Fact]
    public void The_database_refuses_two_invoices_with_the_same_number_in_a_series()
    {
        Insert("2026", 1);

        var error = Assert.ThrowsAny<Exception>(() => Insert("2026", 1));
        Assert.Contains("UNIQUE", error.Message.ToUpperInvariant());
        Insert("2027", 1);
    }

    [Fact]
    public void The_database_refuses_a_second_open_drawer_session()
    {
        InsertSession(open: true);
        InsertSession(open: false);

        Assert.ThrowsAny<Exception>(() => InsertSession(open: true));
    }

    [Fact]
    public void E_perf_every_new_query_uses_an_index_instead_of_reading_or_sorting_a_whole_table()
    {
        var shop = "'" + _h.ShopId + "'";
        foreach (var sql in new[]
        {
            "SELECT * FROM document d WHERE d.shop_id=" + shop + " ORDER BY d.series_key DESC, d.number DESC LIMIT 100 OFFSET 0",
            "SELECT SUM(amount_minor) FROM payment_allocation WHERE document_id='x'",
            "SELECT SUM(signed_amount_minor) FROM customer_account_entry WHERE customer_id='x'",
            "SELECT * FROM cash_session WHERE shop_id=" + shop + " AND closed_at IS NULL",
            "SELECT next_number FROM number_series WHERE shop_id=" + shop + " AND kind='invoice' AND series_key='2026'",
            "SELECT MAX(series_key) FROM number_series WHERE shop_id=" + shop + " AND kind='invoice'",
            "SELECT SUM(signed_amount_minor) FROM cash_movement WHERE session_id='x'",
            "SELECT * FROM stock_movement WHERE document_id='x'",
        })
        {
            var plan = Plan(sql);
            Assert.Contains("INDEX", plan.ToUpperInvariant());
            Assert.DoesNotContain("TEMP B-TREE", plan.ToUpperInvariant());
            Assert.False(plan.Contains("SCAN document ") || plan.EndsWith("SCAN document") || plan.Contains("SCAN customer_account_entry") || plan.Contains("SCAN payment_allocation")
                         || plan.Contains("SCAN cash_movement") || plan.Contains("SCAN stock_movement"), sql + " => " + plan);
        }
    }

    private string Plan(string sql)
    {
        using var connection = _h.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        using var reader = command.ExecuteReader();
        var plan = string.Empty;
        while (reader.Read())
        {
            plan += reader.GetString(3) + "; ";
        }

        return plan;
    }

    private void Insert(string series, long number)
    {
        using var connection = _h.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO document(id, shop_id, kind, series_key, number, number_text, seller_name, business_date, issued_at, issuer_id, subtotal_minor, tax_minor, total_minor, command_id) "
            + "VALUES(@id, @shop, 'Invoice', @series, @number, 'x', 'S', '2026-12-21', '2026-12-21T09:00:00.0000000+00:00', @user, 0, 0, 0, @cmd)";
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", _h.ShopId.ToString());
        command.Parameters.AddWithValue("@series", series);
        command.Parameters.AddWithValue("@number", number);
        command.Parameters.AddWithValue("@user", _h.OwnerId.ToString());
        command.Parameters.AddWithValue("@cmd", Guid.NewGuid().ToString());
        command.ExecuteNonQuery();
    }

    private void InsertSession(bool open)
    {
        using var connection = _h.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO cash_session(id, shop_id, opened_by, opened_at, opening_float_minor, closed_at, command_id) VALUES(@id, @shop, @user, '2026-12-21T09:00:00.0000000+00:00', 0, @closed, @cmd)";
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", _h.ShopId.ToString());
        command.Parameters.AddWithValue("@user", _h.OwnerId.ToString());
        command.Parameters.AddWithValue("@closed", open ? DBNull.Value : "2026-12-21T18:00:00.0000000+00:00");
        command.Parameters.AddWithValue("@cmd", Guid.NewGuid().ToString());
        command.ExecuteNonQuery();
    }
}
