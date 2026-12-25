using System;
using System.Collections.Generic;

namespace Facturation.Core.Commands;

/// <summary>Who is asking for a change: the signed-in person and the role they hold. Built by the service from the session, never taken from the screen.</summary>
public sealed class ActorContext
{
    /// <summary>Creates the actor.</summary>
    /// <param name="id">The user's identifier.</param>
    /// <param name="role">The role.</param>
    /// <param name="rights">The names of what this person may do; null for the first rights of the role.</param>
    public ActorContext(Guid id, Role role, IReadOnlyCollection<string> rights = null)
    {
        Rights = rights;
        Id = id;
        Role = role;
    }

    /// <summary>The user's identifier.</summary>
    public Guid Id { get; }

    /// <summary>What this user is allowed to do.</summary>
    public Role Role { get; }

    /// <summary>The names of what this person may do, or null for the first rights of the role.</summary>
    public IReadOnlyCollection<string> Rights { get; }
}
