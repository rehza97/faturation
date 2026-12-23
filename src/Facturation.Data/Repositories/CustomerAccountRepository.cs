using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>The customer account ledger: what a named customer owes. Append-only; the balance is the sum of the rows.</summary>
public sealed class CustomerAccountRepository
{
    /// <summary>The kind of an entry made by an invoice (the customer owes more).</summary>
    public const string SaleKind = "Sale";

    /// <summary>The kind of an entry made by a payment (the customer owes less).</summary>
    public const string PaymentKind = "Payment";

    /// <summary>Adds one entry. Positive = the customer owes the shop more; negative = less.</summary>
    public void Add(UnitOfWork unit, Guid shopId, Guid customerId, string kind, long signedAmountMinor, Guid? documentId, Guid? paymentId, Guid actorId, Guid commandId, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO customer_account_entry(id, shop_id, customer_id, kind, signed_amount_minor, document_id, payment_id, recorded_at, actor_id, command_id) "
            + "VALUES(@id, @shop, @customer, @kind, @amount, @doc, @payment, @now, @actor, @cmd)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@customer", customerId.ToString());
        command.Parameters.AddWithValue("@kind", kind);
        command.Parameters.AddWithValue("@amount", signedAmountMinor);
        command.Parameters.AddWithValue("@doc", documentId.HasValue ? documentId.Value.ToString() : DBNull.Value);
        command.Parameters.AddWithValue("@payment", paymentId.HasValue ? paymentId.Value.ToString() : DBNull.Value);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>What the customer owes the shop in centimes (negative: the shop owes the customer).</summary>
    public long Balance(UnitOfWork unit, Guid customerId)
    {
        using var command = unit.CreateCommand("SELECT IFNULL(SUM(signed_amount_minor), 0) FROM customer_account_entry WHERE customer_id=@customer");
        command.Parameters.AddWithValue("@customer", customerId.ToString());
        return Convert.ToInt64(command.ExecuteScalar());
    }
}
