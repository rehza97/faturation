using System;

namespace Facturation.Core.Commands;

/// <summary>Who is asking for a change: the signed-in person and the role they hold. Built by the service from the session, never taken from the screen.</summary>
public sealed class ActorContext
{
    /// <summary>Creates the actor.</summary>
    public ActorContext(Guid id, Role role)
    {
        Id = id;
        Role = role;
    }

    /// <summary>The user's identifier.</summary>
    public Guid Id { get; }

    /// <summary>What this user is allowed to do.</summary>
    public Role Role { get; }
}
