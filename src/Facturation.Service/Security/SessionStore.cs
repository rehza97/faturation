using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Facturation.Contracts.Security;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Security;

/// <summary>
/// The signed-in people. A session is a random token held ONLY in this program's memory (never in the database), so a service restart
/// signs everybody out. On every request <see cref="ActorFor"/> reads the user again from the database: a user deactivated, demoted or given
/// other rights after signing in is refused or limited from their very next request (test E09).
/// </summary>
public sealed class SessionStore
{
    private readonly ShopDatabase _database;
    private readonly IClock _clock;
    private readonly SecuritySettings _settings;
    private readonly UserRepository _users = new();
    private readonly object _lock = new();
    private readonly Dictionary<string, Session> _sessions = new();

    /// <summary>Creates an empty store.</summary>
    public SessionStore(ShopDatabase database, IClock clock, SecuritySettings settings)
    {
        _database = database;
        _clock = clock;
        _settings = settings;
    }

    /// <summary>Starts a session for <paramref name="userId"/> and returns its token. The caller has already checked the secret.</summary>
    public string Open(Guid userId)
    {
        var bytes = new byte[32];
        using (var random = RandomNumberGenerator.Create())
        {
            random.GetBytes(bytes);
        }

        var token = Convert.ToBase64String(bytes);
        var now = _clock.UtcNow;
        lock (_lock)
        {
            _sessions[token] = new Session { UserId = userId, StartedAt = now, LastSeen = now };
        }

        return token;
    }

    /// <summary>
    /// Checks the token and says who is behind it. Ends the session when it is too old or idle, or when the user was deactivated.
    /// A valid answer also restarts the idle timer.
    /// </summary>
    public SessionLookup ActorFor(string token)
    {
        var now = _clock.UtcNow;
        Session session;
        lock (_lock)
        {
            if (token == null || !_sessions.TryGetValue(token, out session))
            {
                return SessionLookup.Failure(SessionLookup.Invalid);
            }

            if (now - session.LastSeen > _settings.IdleTimeout || now - session.StartedAt > _settings.MaxSessionLength)
            {
                _sessions.Remove(token);
                return SessionLookup.Failure(SessionLookup.Expired);
            }
        }

        var (user, rights) = ReadUser(session.UserId);
        if (user == null || !user.Active)
        {
            SignOut(token);
            return SessionLookup.Failure(SessionLookup.UserDisabled);
        }

        lock (_lock)
        {
            session.LastSeen = now;
        }

        return SessionLookup.Success(new ActorContext(user.Id, user.Role, rights), user.ShopId, user.MustChange);
    }

    /// <summary>Ends a session. Unknown tokens are ignored.</summary>
    public void SignOut(string token)
    {
        if (token == null)
        {
            return;
        }

        lock (_lock)
        {
            _sessions.Remove(token);
        }
    }

    /// <summary>Signs everybody out, for example because the shop was replaced by a backup.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _sessions.Clear();
        }
    }

    private (UserRecord User, HashSet<string> Rights) ReadUser(Guid userId)
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var user = _users.FindById(unit, userId);
        return (user, user == null ? null : RightsCatalog.Of(user.Role.ToString(), _users.RightsChanged(unit, userId)));
    }

    private sealed class Session
    {
        public Guid UserId { get; set; }

        public DateTimeOffset StartedAt { get; set; }

        public DateTimeOffset LastSeen { get; set; }
    }
}
