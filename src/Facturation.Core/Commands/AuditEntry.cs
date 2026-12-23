using System;

namespace Facturation.Core.Commands;

/// <summary>
/// One line of the audit trail: who did what, to what, and whether it worked.
/// Never put secrets or the command's data here; the trail is for "who and what", not "every value" (blueprint model rules).
/// </summary>
public sealed class AuditEntry
{
    /// <summary>Creates an entry.</summary>
    public AuditEntry(Guid shopId, Guid? actorId, string action, string targetType, string targetId, string outcome, string reason, Guid correlationId)
    {
        ShopId = shopId;
        ActorId = actorId;
        Action = action;
        TargetType = targetType;
        TargetId = targetId;
        Outcome = outcome;
        Reason = reason;
        CorrelationId = correlationId;
    }

    /// <summary>The shop.</summary>
    public Guid ShopId { get; }

    /// <summary>The person, or null when nobody was signed in.</summary>
    public Guid? ActorId { get; }

    /// <summary>What was attempted, for example the command name.</summary>
    public string Action { get; }

    /// <summary>The kind of thing it touched, for example <c>command</c>.</summary>
    public string TargetType { get; }

    /// <summary>Which one, as text.</summary>
    public string TargetId { get; }

    /// <summary><c>succeeded</c> or <c>rejected</c>.</summary>
    public string Outcome { get; }

    /// <summary>For a refusal, the error code. Otherwise null.</summary>
    public string Reason { get; }

    /// <summary>Ties the line to the command that caused it.</summary>
    public Guid CorrelationId { get; }
}
