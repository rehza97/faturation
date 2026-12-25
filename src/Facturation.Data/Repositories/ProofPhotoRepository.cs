using System;
using Facturation.Data.Unit;

namespace Facturation.Data.Repositories;

/// <summary>The pictures behind the photo rows, and the clearing of photos that were never used.</summary>
public sealed class ProofPhotoRepository
{
    private const string Waiting = "shop_id=@shop AND document_id IS NULL AND count_id IS NULL AND date<@before";

    /// <summary>Stores the picture of a photo.</summary>
    public void Put(UnitOfWork unit, string photoId, byte[] jpeg)
    {
        using var command = unit.CreateCommand("INSERT INTO proof_photo_content(photo_id, jpeg) VALUES(@id, @jpeg)");
        command.Parameters.AddWithValue("@id", photoId);
        command.Parameters.AddWithValue("@jpeg", jpeg);
        command.ExecuteNonQuery();
    }

    /// <summary>The picture of a photo of this shop, or null.</summary>
    public byte[] Find(UnitOfWork unit, Guid shopId, string photoId)
    {
        using var command = unit.CreateCommand("SELECT c.jpeg FROM proof_photo_content c JOIN proof_photo p ON p.id=c.photo_id WHERE p.id=@id AND p.shop_id=@shop");
        command.Parameters.AddWithValue("@id", photoId ?? string.Empty);
        command.Parameters.AddWithValue("@shop", shopId.ToString());
        return command.ExecuteScalar() as byte[];
    }

    /// <summary>Removes photos sent before a moment for a return or a count that was never recorded.</summary>
    /// <param name="unit">The transaction.</param>
    /// <param name="shopId">The shop.</param>
    /// <param name="before">The moment, as rows store it.</param>
    public void RemoveUnused(UnitOfWork unit, Guid shopId, string before)
    {
        foreach (var sql in new[] { $"DELETE FROM proof_photo_content WHERE photo_id IN (SELECT id FROM proof_photo WHERE {Waiting})", $"DELETE FROM proof_photo WHERE {Waiting}" })
        {
            using var command = unit.CreateCommand(sql);
            command.Parameters.AddWithValue("@shop", shopId.ToString());
            command.Parameters.AddWithValue("@before", before);
            command.ExecuteNonQuery();
        }
    }
}
