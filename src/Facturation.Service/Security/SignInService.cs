using System;
using System.Collections.Generic;
using Facturation.Contracts.Security;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Security;

/// <summary>
/// Checks a typed name and secret (password or PIN), counts wrong answers, locks the account after too many (test E05) and
/// opens a session on success. The counters live in the database, so restarting the service does not reset a lockout.
/// Every outcome is written to the audit trail; the typed secret is never stored, logged or audited.
/// The slow hash check runs OUTSIDE any write transaction, so a sign-in never holds up a sale being saved.
/// </summary>
public sealed class SignInService
{
    private readonly ShopDatabase _database;
    private readonly PasswordHasher _hasher;
    private readonly SessionStore _sessions;
    private readonly IClock _clock;
    private readonly SecuritySettings _settings;
    private readonly LockoutPolicy _lockout;
    private readonly UserRepository _users = new();
    private readonly ShopRepository _shops = new();
    private readonly AuditRepository _audit = new();
    private readonly AttemptThrottle _throttle;
    private readonly Lazy<string> _dummyHash;

    /// <summary>Creates the service.</summary>
    public SignInService(ShopDatabase database, PasswordHasher hasher, SessionStore sessions, IClock clock, SecuritySettings settings)
    {
        _database = database;
        _hasher = hasher;
        _sessions = sessions;
        _clock = clock;
        _settings = settings;
        _lockout = new LockoutPolicy(settings);
        _throttle = new AttemptThrottle(settings.MostWrongOnThisPc, settings.WrongOnThisPcWindow);

        // A real hash to check against when the name is unknown, so "unknown name" takes as long as "wrong secret".
        _dummyHash = new Lazy<string>(() => hasher.Hash("not-a-real-secret"));
    }

    /// <summary>Tries to sign in. Never throws for a wrong name, a wrong secret, a lock or a disabled user.</summary>
    public SignInResult SignIn(string username, string secret)
    {
        var wait = _throttle.WaitAt(_clock.UtcNow);
        if (wait > TimeSpan.Zero)
        {
            return SignInResult.Refused(SignInResult.TooManyAttempts, (int)Math.Ceiling(wait.TotalMinutes));
        }

        var user = string.IsNullOrWhiteSpace(username) ? null : ReadUser(username.Trim());
        if (user == null)
        {
            _throttle.Note(_clock.UtcNow);
            _hasher.Verify(secret, _dummyHash.Value);
            RecordOutcome(null, "rejected", SignInResult.InvalidCredentials);
            return SignInResult.Refused(SignInResult.InvalidCredentials);
        }

        var now = _clock.UtcNow;
        if (!user.Active)
        {
            _hasher.Verify(secret, _dummyHash.Value);
            RecordOutcome(user, "rejected", SignInResult.AccountDisabled);
            return SignInResult.Refused(SignInResult.AccountDisabled);
        }

        if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
        {
            RecordOutcome(user, "rejected", SignInResult.AccountLocked);
            return SignInResult.Refused(SignInResult.AccountLocked, MinutesUntil(user.LockedUntil.Value, now));
        }

        return _hasher.Verify(secret, user.PasswordHash) ? Succeed(user, secret) : RegisterWrongAnswer(user);
    }

    /// <summary>Ends a session (the "sign out" button).</summary>
    public void SignOut(string token) => _sessions.SignOut(token);

    /// <summary>Checks the secret of somebody who is signed in, before a sensitive step. A wrong one counts towards the lockout.</summary>
    /// <returns>Null when it is right, otherwise the refusal.</returns>
    public SignInResult CheckAgain(Guid userId, string secret)
    {
        UserRecord user;
        using (var unit = new UnitOfWork(_database, forReadingOnly: true))
        {
            user = _users.FindById(unit, userId);
        }

        var now = _clock.UtcNow;
        if (user.LockedUntil > now)
        {
            return SignInResult.Refused(SignInResult.AccountLocked, MinutesUntil(user.LockedUntil.Value, now));
        }

        return _hasher.Verify(secret, user.PasswordHash) ? null : RegisterWrongAnswer(user);
    }

    /// <summary>Counts a wrong secret that a signed-in person typed somewhere else than on the sign-in screen, for example to change it.</summary>
    /// <returns>The refusal: a wrong secret, or a lock.</returns>
    public SignInResult NoteWrongSecret(Guid userId) => RegisterWrongAnswer(new UserRecord { Id = userId });

    /// <summary>
    /// An owner who forgot the password chooses another one with the recovery code. The code opens the whole shop, so guessing is slowed down
    /// like at sign-in.
    /// </summary>
    /// <param name="isCodeRight">Checks the typed recovery code.</param>
    /// <param name="username">The owner's name; empty when it was forgotten too, which is enough while the shop has one owner.</param>
    /// <param name="newSecret">The new password.</param>
    /// <param name="ownerName">The name of the owner whose password was changed, otherwise null.</param>
    /// <returns>Null when the password was changed, otherwise the refusal.</returns>
    public SignInResult ResetOwner(Func<bool> isCodeRight, string username, string newSecret, out string ownerName)
    {
        ownerName = null;
        var wait = _throttle.WaitAt(_clock.UtcNow);
        if (wait > TimeSpan.Zero)
        {
            return SignInResult.Refused(SignInResult.TooManyAttempts, (int)Math.Ceiling(wait.TotalMinutes));
        }

        var isNameLost = string.IsNullOrWhiteSpace(username);
        var user = isNameLost ? OnlyOwner() : ReadUser(username.Trim());
        var isOwner = user is { Active: true, Role: Role.Owner };
        var isRight = isCodeRight();
        if (isRight && isNameLost && !isOwner)
        {
            return SignInResult.Refused(SignInResult.OwnerNameNeeded); // said only to somebody who holds the code
        }

        if (!isRight || !isOwner)
        {
            _throttle.Note(_clock.UtcNow);
            RecordOutcome(user, "rejected", SignInResult.RecoveryRefused);
            return SignInResult.Refused(SignInResult.RecoveryRefused);
        }

        var problem = new CredentialPolicy(_settings).Check(user.Role, newSecret);
        if (problem != null)
        {
            return SignInResult.Refused(problem);
        }

        var hash = _hasher.Hash(newSecret);
        using var unit = new UnitOfWork(_database);
        _users.SetPasswordHash(unit, user.Id, hash, mustChange: false);
        _audit.Append(unit, new AuditEntry(user.ShopId, user.Id, "ResetOwnerSecret", "user", user.Id.ToString(), "succeeded", null, Guid.NewGuid()), _clock.UtcNow);
        unit.Commit();
        ownerName = user.Username;
        return null;
    }

    private SignInResult Succeed(UserRecord checkedUser, string secret)
    {
        // An older hash used fewer rounds. This is the only moment the secret is known, so it is hashed again now, outside the transaction.
        var strongerHash = _hasher.NeedsRehash(checkedUser.PasswordHash) ? _hasher.Hash(secret) : null;
        bool mustChange;
        IReadOnlyCollection<string> rights;
        using (var unit = new UnitOfWork(_database))
        {
            var user = _users.FindById(unit, checkedUser.Id);
            var now = _clock.UtcNow;
            if (user == null || !user.Active)
            {
                return SignInResult.Refused(SignInResult.AccountDisabled);
            }

            // Another attempt may have locked the account while we were checking the hash.
            if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
            {
                return SignInResult.Refused(SignInResult.AccountLocked, MinutesUntil(user.LockedUntil.Value, now));
            }

            _users.SaveLockState(unit, user.Id, 0, 0, null);
            if (strongerHash != null && user.PasswordHash == checkedUser.PasswordHash)
            {
                _users.SetPasswordHash(unit, user.Id, strongerHash, user.MustChange);
            }

            mustChange = user.MustChange;
            rights = RightsCatalog.Of(user.Role.ToString(), _users.RightsChanged(unit, user.Id));
            _audit.Append(unit, Entry(user, "succeeded", null), now);
            if (user.Role == Role.Inspector)
            {
                InspectorAccount.LogSignIn(unit, user, now);
            }

            unit.Commit();
        }

        return SignInResult.Success(_sessions.Open(checkedUser.Id), checkedUser.Id, checkedUser.Username, checkedUser.ShopId, checkedUser.Role, rights, mustChange);
    }

    private SignInResult RegisterWrongAnswer(UserRecord checkedUser)
    {
        _throttle.Note(_clock.UtcNow);
        using var unit = new UnitOfWork(_database);

        // Read the counters again inside the write transaction, so two quick attempts cannot both count as "the 4th".
        var user = _users.FindById(unit, checkedUser.Id);
        var now = _clock.UtcNow;
        var failed = user.FailedCount + 1;

        if (_lockout.ShouldLock(failed))
        {
            var until = now + _lockout.NextLockout(user.LockoutLevel);
            _users.SaveLockState(unit, user.Id, 0, user.LockoutLevel + 1, until);
            _audit.Append(unit, Entry(user, "rejected", SignInResult.AccountLocked), now);
            unit.Commit();
            return SignInResult.Refused(SignInResult.AccountLocked, MinutesUntil(until, now));
        }

        _users.SaveLockState(unit, user.Id, failed, user.LockoutLevel, user.LockedUntil);
        _audit.Append(unit, Entry(user, "rejected", SignInResult.InvalidCredentials), now);
        unit.Commit();
        return SignInResult.Refused(SignInResult.InvalidCredentials);
    }

    /// <summary>The owner when there is exactly one, otherwise null.</summary>
    private UserRecord OnlyOwner()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        var owners = _users.ListAll(unit).FindAll(u => u is { Active: true, Role: Role.Owner });
        return owners.Count == 1 ? owners[0] : null;
    }

    private UserRecord ReadUser(string username)
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return _users.FindByUsername(unit, username);
    }

    /// <summary>Writes one audit line in its own small transaction. A name that matched nobody is NOT recorded: it may be a password typed in the wrong box.</summary>
    private void RecordOutcome(UserRecord user, string outcome, string reason)
    {
        using var unit = new UnitOfWork(_database);
        _audit.Append(unit, user != null ? Entry(user, outcome, reason) : UnknownUserEntry(unit, outcome, reason), _clock.UtcNow);
        unit.Commit();
    }

    private AuditEntry UnknownUserEntry(UnitOfWork unit, string outcome, string reason) =>
        new(_shops.FindShopId(unit) ?? Guid.Empty, null, "SignIn", "user", "unknown", outcome, reason, Guid.NewGuid());

    private static AuditEntry Entry(UserRecord user, string outcome, string reason) =>
        new(user.ShopId, user.Id, "SignIn", "user", user.Id.ToString(), outcome, reason, Guid.NewGuid());

    private static int MinutesUntil(DateTimeOffset until, DateTimeOffset now) => (int)Math.Ceiling((until - now).TotalMinutes);
}
