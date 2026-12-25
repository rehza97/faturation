using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Handlers;

/// <summary>
/// A signed-in person changes their OWN password or PIN. The payload is empty (<c>{}</c>); <see cref="CommandRequest.Secret"/> holds
/// <c>{"current":"...","new":"..."}</c>. The current secret must be right, so someone who finds a screen left open cannot lock the owner out;
/// a wrong one counts towards the lockout (<see cref="SignInService.NoteWrongSecret"/>).
/// </summary>
public sealed class ChangePasswordHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "ChangePassword";

    /// <summary>The person must choose another secret than the one the owner gave.</summary>
    public const string SameSecret = "same_secret";

    private readonly PasswordHasher _hasher;
    private readonly IClock _clock;
    private readonly CredentialPolicy _credentials;
    private readonly UserRepository _users = new();

    /// <summary>Creates the handler.</summary>
    public ChangePasswordHandler(PasswordHasher hasher, IClock clock, SecuritySettings settings)
    {
        _clock = clock;
        _hasher = hasher;
        _credentials = new CredentialPolicy(settings);
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var secret = CommandPayload.Parse(request.Secret);
        var current = secret?.Text("current");
        var replacement = secret?.Text("new");
        if (current == null || replacement == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var user = _users.FindById(unit, request.Actor.Id);
        if (user == null || !user.Active)
        {
            return HandlerResult.Refuse(SignInResult.AccountDisabled);
        }

        if (user.LockedUntil > _clock.UtcNow)
        {
            return HandlerResult.Refuse(SignInResult.AccountLocked);
        }

        if (!_hasher.Verify(current, user.PasswordHash))
        {
            return HandlerResult.Refuse(SignInResult.InvalidCredentials);
        }

        var problem = user.MustChange && replacement == current ? SameSecret : _credentials.Check(user.Role, replacement);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        _users.SetPasswordHash(unit, user.Id, _hasher.Hash(replacement), mustChange: false);
        return HandlerResult.Ok(user.Id.ToString());
    }
}
