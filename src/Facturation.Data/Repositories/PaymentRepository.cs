using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>Writes payments and the part of an invoice each one settles. Both are append-only.</summary>
public sealed class PaymentRepository
{
    /// <summary>Adds a payment and returns its identifier. <paramref name="method"/> is "Cash", "Card" or "Bank".</summary>
    public Guid Insert(UnitOfWork unit, Guid shopId, Guid? customerId, string method, long amountMinor, Guid actorId, Guid? sessionId, Guid commandId, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        using var command = unit.CreateCommand(
            "INSERT INTO payment(id, shop_id, customer_id, method, amount_minor, received_at, actor_id, session_id, command_id) "
            + "VALUES(@id, @shop, @customer, @method, @amount, @now, @actor, @session, @cmd)");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@customer", customerId.HasValue ? customerId.Value.ToString() : DBNull.Value);
        command.Parameters.AddWithValue("@method", method);
        command.Parameters.AddWithValue("@amount", amountMinor);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@session", sessionId.HasValue ? sessionId.Value.ToString() : DBNull.Value);
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
        return id;
    }

    /// <summary>Records that a payment settles <paramref name="amountMinor"/> of an invoice.</summary>
    public void Allocate(UnitOfWork unit, Guid paymentId, Guid documentId, long amountMinor)
    {
        using var command = unit.CreateCommand("INSERT INTO payment_allocation(id, payment_id, document_id, amount_minor) VALUES(@id, @payment, @doc, @amount)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@payment", paymentId.ToString());
        command.Parameters.AddWithValue("@doc", documentId.ToString());
        command.Parameters.AddWithValue("@amount", amountMinor);
        command.ExecuteNonQuery();
    }
}
