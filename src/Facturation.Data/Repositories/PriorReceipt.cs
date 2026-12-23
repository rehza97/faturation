using System;
using Facturation.Core.Commands;

namespace Facturation.Data.Repositories;

/// <summary>What the database remembers about a command that was already saved.</summary>
public sealed class PriorReceipt
{
    /// <summary>Creates the record.</summary>
    public PriorReceipt(Guid actorId, Guid originDeviceId, string requestHash, string resultRef)
    {
        ActorId = actorId;
        OriginDeviceId = originDeviceId;
        RequestHash = requestHash;
        ResultRef = resultRef;
    }

    /// <summary>Who sent it.</summary>
    public Guid ActorId { get; }

    /// <summary>From which PC.</summary>
    public Guid OriginDeviceId { get; }

    /// <summary>Fingerprint of what was asked.</summary>
    public string RequestHash { get; }

    /// <summary>The answer that was given.</summary>
    public string ResultRef { get; }

    /// <summary>True when <paramref name="request"/> is the very same request: same person, same PC, same content (E18).</summary>
    public bool IsSameRequest(CommandRequest request) =>
        ActorId == request.Actor.Id && OriginDeviceId == request.OriginDeviceId && RequestHash == request.RequestHash();
}
