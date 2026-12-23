using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>One cash drawer session as stored.</summary>
public sealed class CashSessionRecord
{
    /// <summary>Identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Who opened it.</summary>
    public Guid OpenedBy { get; set; }

    /// <summary>When it was opened.</summary>
    public DateTimeOffset OpenedAt { get; set; }

    /// <summary>The money put in the drawer at the start, in centimes.</summary>
    public long OpeningFloatMinor { get; set; }

    /// <summary>The cash received during the session so far, in centimes (filled by <see cref="CashSessionRepository.FindOpen"/>).</summary>
    public long CashReceivedMinor { get; set; }
}

/// <summary>Reads and writes cash drawer sessions and the cash movements in them.</summary>
public sealed class CashSessionRepository
{
    /// <summary>The kind of a movement made by a cash payment for a sale.</summary>
    public const string SaleCashKind = "SaleCash";

    /// <summary>The open session of the shop, or null. The database allows at most one.</summary>
    public CashSessionRecord FindOpen(UnitOfWork unit, Guid shopId)
    {
        using var command = unit.CreateCommand(
            "SELECT s.id, s.opened_by, s.opened_at, s.opening_float_minor, "
            + "IFNULL((SELECT SUM(m.signed_amount_minor) FROM cash_movement m WHERE m.session_id=s.id), 0) "
            + "FROM cash_session s WHERE s.shop_id=@shop AND s.closed_at IS NULL");
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new CashSessionRecord
            {
                Id = Guid.Parse(reader.GetString(0)),
                OpenedBy = Guid.Parse(reader.GetString(1)),
                OpenedAt = DateTimeOffset.Parse(reader.GetString(2), System.Globalization.CultureInfo.InvariantCulture),
                OpeningFloatMinor = reader.GetInt64(3),
                CashReceivedMinor = reader.GetInt64(4),
            }
            : null;
    }

    /// <summary>Opens a session. The caller has already checked none is open (the database refuses a second one anyway).</summary>
    public Guid Open(UnitOfWork unit, Guid shopId, Guid actorId, long openingFloatMinor, Guid commandId, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        using var command = unit.CreateCommand(
            "INSERT INTO cash_session(id, shop_id, opened_by, opened_at, opening_float_minor, command_id) VALUES(@id, @shop, @actor, @now, @float, @cmd)");
        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@float", openingFloatMinor);
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
        return id;
    }

    /// <summary>Adds one cash movement (positive: money in) to a session.</summary>
    public void AddMovement(UnitOfWork unit, Guid shopId, Guid sessionId, string kind, long signedAmountMinor, Guid? paymentId, Guid actorId, Guid commandId, DateTimeOffset now)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO cash_movement(id, shop_id, session_id, kind, signed_amount_minor, payment_id, recorded_at, actor_id, command_id) "
            + "VALUES(@id, @shop, @session, @kind, @amount, @payment, @now, @actor, @cmd)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        command.Parameters.AddWithValue("@session", sessionId.ToString());
        command.Parameters.AddWithValue("@kind", kind);
        command.Parameters.AddWithValue("@amount", signedAmountMinor);
        command.Parameters.AddWithValue("@payment", paymentId.HasValue ? paymentId.Value.ToString() : DBNull.Value);
        command.Parameters.AddWithValue("@now", now.ToString("o"));
        command.Parameters.AddWithValue("@actor", actorId.ToString());
        command.Parameters.AddWithValue("@cmd", commandId.ToString());
        command.ExecuteNonQuery();
    }
}
