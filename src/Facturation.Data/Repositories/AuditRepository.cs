using System;
using Facturation.Core.Commands;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>Writes the audit trail. Lines can only be added, never changed or removed (database triggers enforce it).</summary>
public sealed class AuditRepository
{
    /// <summary>Adds one line inside the given transaction.</summary>
    public void Append(UnitOfWork unit, AuditEntry entry, DateTimeOffset recordedAt)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO audit_event(id, shop_id, actor_id, action, target_type, target_id, outcome, reason, recorded_at, correlation_id) " +
            "VALUES(@id, @shop, @actor, @action, @targetType, @targetId, @outcome, @reason, @at, @correlation)");
        command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@shop", entry.ShopId.ToString());
        command.Parameters.AddWithValue("@actor", entry.ActorId?.ToString() ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@action", entry.Action);
        command.Parameters.AddWithValue("@targetType", entry.TargetType);
        command.Parameters.AddWithValue("@targetId", entry.TargetId);
        command.Parameters.AddWithValue("@outcome", entry.Outcome);
        command.Parameters.AddWithValue("@reason", entry.Reason ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@at", recordedAt.ToString("o"));
        command.Parameters.AddWithValue("@correlation", entry.CorrelationId.ToString());
        command.ExecuteNonQuery();
    }
}
