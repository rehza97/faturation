using System;
using Facturation.Core.Commands;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>
/// The memory that makes retrying safe: one row per saved command, written in the same transaction as the change itself,
/// so "the change happened" and "the receipt exists" are always true together.
/// </summary>
public sealed class CommandReceiptRepository
{
    /// <summary>Returns the receipt for <paramref name="commandId"/>, or null if this command was never saved.</summary>
    public PriorReceipt FindPrior(UnitOfWork unit, Guid commandId)
    {
        using var command = unit.CreateCommand(
            "SELECT actor_id, origin_device_id, request_hash, result_ref FROM command_receipt WHERE command_id=@id");
        command.Parameters.AddWithValue("@id", commandId.ToString());
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new PriorReceipt(
            Guid.Parse(reader.GetString(0)),
            Guid.Parse(reader.GetString(1)),
            reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    /// <summary>Remembers that <paramref name="request"/> was saved with the answer <paramref name="resultRef"/>.</summary>
    public void Record(UnitOfWork unit, CommandRequest request, string resultRef, DateTimeOffset committedAt)
    {
        using var command = unit.CreateCommand(
            "INSERT INTO command_receipt(command_id, shop_id, origin_device_id, actor_id, request_hash, result_ref, committed_at) " +
            "VALUES(@id, @shop, @origin, @actor, @hash, @result, @at)");
        command.Parameters.AddWithValue("@id", request.CommandId.ToString());
        command.Parameters.AddWithValue("@shop", request.ShopId.ToString());
        command.Parameters.AddWithValue("@origin", request.OriginDeviceId.ToString());
        command.Parameters.AddWithValue("@actor", request.Actor.Id.ToString());
        command.Parameters.AddWithValue("@hash", request.RequestHash());
        command.Parameters.AddWithValue("@result", resultRef ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@at", committedAt.ToString("o"));
        command.ExecuteNonQuery();
    }
}
