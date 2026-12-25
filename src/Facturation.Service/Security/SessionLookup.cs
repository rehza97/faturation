using System;
using Facturation.Core.Commands;

namespace Facturation.Service.Security;

/// <summary>The answer to "who is behind this session token right now?".</summary>
public sealed class SessionLookup
{
    /// <summary>The session does not exist (never opened, signed out, or the service restarted).</summary>
    public const string Invalid = "session_invalid";

    /// <summary>The session was idle too long, or reached its maximum length.</summary>
    public const string Expired = "session_expired";

    /// <summary>The user was deactivated since signing in (test E09).</summary>
    public const string UserDisabled = "user_disabled";

    private SessionLookup(ActorContext actor, Guid shopId, bool mustChange, string errorCode)
    {
        MustChange = mustChange;
        Actor = actor;
        ShopId = shopId;
        ErrorCode = errorCode;
    }

    /// <summary>True when the session is valid and <see cref="Actor"/> is set.</summary>
    public bool Ok => ErrorCode == null;

    /// <summary>Who the person is and what they may do, read fresh from the database on this request.</summary>
    public ActorContext Actor { get; }

    /// <summary>The shop the person belongs to.</summary>
    public Guid ShopId { get; }

    /// <summary>True while the person must choose an own secret: nothing else is allowed.</summary>
    public bool MustChange { get; }

    /// <summary>Why the session is not valid. Null when it is.</summary>
    public string ErrorCode { get; }

    /// <summary>A valid session.</summary>
    public static SessionLookup Success(ActorContext actor, Guid shopId, bool mustChange) => new(actor, shopId, mustChange, null);

    /// <summary>A refused session.</summary>
    public static SessionLookup Failure(string errorCode) => new(null, Guid.Empty, false, errorCode);
}
