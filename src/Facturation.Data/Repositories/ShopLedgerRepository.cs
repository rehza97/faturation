using System;
using System.Globalization;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>The small pieces of the shop tables that are not plain rows: the change counter, the party account and the credit code.</summary>
public sealed class ShopLedgerRepository
{
    /// <summary>Takes the next change number of the shop. Every row a command touches gets the same one.</summary>
    public long NextChange(UnitOfWork unit, Guid shopId)
    {
        using (var move = unit.CreateCommand("INSERT INTO shop_change(shop_id, last_no) VALUES(@shop, 1) ON CONFLICT(shop_id) DO UPDATE SET last_no = last_no + 1"))
        {
            move.Parameters.AddWithValue("@shop", shopId.ToString());
            move.ExecuteNonQuery();
        }

        using var read = unit.CreateCommand("SELECT last_no FROM shop_change WHERE shop_id=@shop");
        read.Parameters.AddWithValue("@shop", shopId.ToString());
        return Convert.ToInt64(read.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Writes one line of a party's account. The caller moves the balance on the party row by the same amount.</summary>
    public void AddPartyEntry(UnitOfWork unit, Guid shopId, string partyId, long signedAmountMinor, string reason, Guid actorId, Guid commandId, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO party_entry(id, shop_id, party_id, signed_amount_minor, reason, recorded_at, actor_id, command_id) VALUES(@id, @shop, @party, @amount, @reason, @now, @actor, @cmd)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@party", partyId);
        command.Parameters.AddWithValue("@amount", signedAmountMinor);
        command.Parameters.AddWithValue("@reason", reason);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>Stores the scrambled credit code of a client, or removes it (null).</summary>
    public void SetCreditCode(UnitOfWork unit, Guid shopId, string partyId, string hash)
    {
        using var command = unit.CreateCommand("UPDATE party SET credit_code_hash=@hash WHERE id=@id AND shop_id=@shop");
        command.Parameters.AddWithValue("@hash", (object)hash ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", partyId);
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>The scrambled credit code of a client, or null.</summary>
    public string CreditCode(UnitOfWork unit, Guid shopId, string partyId)
    {
        using var command = unit.CreateCommand("SELECT credit_code_hash FROM party WHERE id=@id AND shop_id=@shop");
        command.Parameters.AddWithValue("@id", partyId);
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        return command.ExecuteScalar() as string;
    }

    /// <summary>Removes the lines of an order, a quote or a purchase before its new lines are written. The database refuses this for any other document, and for a purchase whose old version was not kept.</summary>
    public void RemoveLines(UnitOfWork unit, Guid shopId, string documentId)
    {
        using var command = unit.CreateCommand("DELETE FROM trade_line WHERE document_id=@id AND shop_id=@shop");
        command.Parameters.AddWithValue("@id", documentId);
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>The latest day an invoice or a credit note was dated, up to a moment, or null. A cancelled one counts: its number stays used.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="shopId">The shop.</param>
    /// <param name="kind">"Invoice" or "CreditNote".</param>
    /// <param name="until">Later dates were typed by mistake before they were refused, so they do not count.</param>
    public string LastInvoiceDate(UnitOfWork unit, Guid shopId, string kind, string until)
    {
        using var command = unit.CreateCommand("SELECT MAX(date) FROM sale_invoice WHERE shop_id=@shop AND kind=@kind AND date<=@until");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@kind", kind);
        command.Parameters.AddWithValue("@until", until);
        return command.ExecuteScalar() as string;
    }

    /// <summary>One whole number out of the shop's rows, for example a sum or a highest number. The query has "@shop" and may have "@value".</summary>
    public long Number(UnitOfWork unit, Guid shopId, string sql, object value = null)
    {
        using var command = unit.CreateCommand(sql);
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@value", value ?? DBNull.Value);
        var result = command.ExecuteScalar();
        return result == null || result == DBNull.Value ? 0 : Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }
}
