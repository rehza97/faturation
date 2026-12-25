using System;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>
/// The stock ledger and its running total. A movement and the balance change are written together by <see cref="Post"/>, inside the caller's
/// transaction, so they can never disagree. The ledger is append-only (database triggers refuse update and delete).
/// </summary>
public sealed class StockRepository
{
    private const string Available = "Available";

    /// <summary>The shop's one stock location (blueprint: one default location in the first version), created the first time it is needed.</summary>
    public Guid EnsureDefaultLocation(UnitOfWork unit, Guid shopId)
    {
        using (var find = unit.CreateCommand("SELECT id FROM stock_location WHERE shop_id=@shop ORDER BY id LIMIT 1"))
        {
            find.Parameters.AddWithValue("@shop", shopId.ToString());
            var existing = find.ExecuteScalar();
            if (existing != null)
            {
                return Guid.Parse((string)existing);
            }
        }

        var id = Guid.NewGuid();
        using var insert = unit.CreateCommand("INSERT INTO stock_location(id, shop_id, name, active) VALUES(@id, @shop, 'Principal', 1)");
        insert.Parameters.AddWithValue("@id", id.ToString());
        insert.Parameters.AddWithValue("@shop", shopId.ToString());
        insert.ExecuteNonQuery();
        return id;
    }

    /// <summary>True when the product already has at least one movement.</summary>
    public bool HasMovements(UnitOfWork unit, Guid itemId)
    {
        using var command = unit.CreateCommand("SELECT 1 FROM stock_movement WHERE item_id=@item LIMIT 1");
        command.Parameters.AddWithValue("@item", itemId.ToString());
        return command.ExecuteScalar() != null;
    }

    /// <summary>The sellable stock of a product at a location, times 1000 (0 when it never had any).</summary>
    public long OnHand(UnitOfWork unit, Guid itemId, Guid locationId)
    {
        using var command = unit.CreateCommand("SELECT quantity_scaled FROM stock_balance WHERE item_id=@item AND location_id=@loc AND condition=@cond");
        command.Parameters.AddWithValue("@item", itemId.ToString());
        command.Parameters.AddWithValue("@loc", locationId.ToString());
        command.Parameters.AddWithValue("@cond", Available);
        var value = command.ExecuteScalar();
        return value == null ? 0 : Convert.ToInt64(value);
    }

    /// <summary>Writes one ledger row and moves the balance by the same amount. The caller has already checked the new balance with <see cref="StockRules.Apply"/>.</summary>
    public void Post(UnitOfWork unit, Guid shopId, Guid itemId, Guid locationId, Guid actorId, StockMovementKind kind, long signedQuantityScaled,
        string reason, Guid commandId, DateTimeOffset now, Guid? documentId = null, string tradeDocumentId = null)
    {
        using (var movement = unit.CreateCommand(
            "INSERT INTO stock_movement(id, shop_id, item_id, location_id, actor_id, kind, condition, signed_qty_scaled, reason, recorded_at, command_id, document_id, trade_document_id) "
            + "VALUES(@id, @shop, @item, @loc, @actor, @kind, @cond, @qty, @reason, @now, @cmd, @doc, @trade)"))
        {
            movement.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
            movement.Parameters.AddWithValue("@shop", shopId.ToString());
            movement.Parameters.AddWithValue("@item", itemId.ToString());
            movement.Parameters.AddWithValue("@loc", locationId.ToString());
            movement.Parameters.AddWithValue("@actor", actorId.ToString());
            movement.Parameters.AddWithValue("@kind", kind.ToString());
            movement.Parameters.AddWithValue("@cond", Available);
            movement.Parameters.AddWithValue("@qty", signedQuantityScaled);
            movement.Parameters.AddWithValue("@reason", (object)reason ?? DBNull.Value);
            movement.Parameters.AddWithValue("@now", now.ToString("o"));
            movement.Parameters.AddWithValue("@cmd", commandId.ToString());
            movement.Parameters.AddWithValue("@doc", documentId.HasValue ? documentId.Value.ToString() : DBNull.Value);
            movement.Parameters.AddWithValue("@trade", (object)tradeDocumentId ?? DBNull.Value);
            movement.ExecuteNonQuery();
        }

        using var balance = unit.CreateCommand(
            "INSERT INTO stock_balance(item_id, location_id, condition, quantity_scaled, row_version) VALUES(@item, @loc, @cond, @qty, 1) "
            + "ON CONFLICT(item_id, location_id, condition) DO UPDATE SET quantity_scaled = quantity_scaled + @qty, row_version = row_version + 1");
        balance.Parameters.AddWithValue("@item", itemId.ToString());
        balance.Parameters.AddWithValue("@loc", locationId.ToString());
        balance.Parameters.AddWithValue("@cond", Available);
        balance.Parameters.AddWithValue("@qty", signedQuantityScaled);
        balance.ExecuteNonQuery();
    }
}
