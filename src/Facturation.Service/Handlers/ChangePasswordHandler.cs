using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Service.Security;

namespace Facturation.Service.Handlers;

/// <summary>
/// A signed-in person changes their OWN password or PIN. The payload is empty (<c>{}</c>); <see cref="CommandRequest.Secret"/> holds
/// <c>{"current":"...","new":"..."}</c>. The current secret must be right, so someone who finds a screen left open cannot lock the owner out.
/// </summary>
public sealed class ChangePasswordHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "ChangePassword";

    private readonly PasswordHasher _hasher;
    private readonly CredentialPolicy _credentials;
    private readonly UserRepository _users = new();

    /// <summary>Creates the handler.</summary>
    public ChangePasswordHandler(PasswordHasher hasher, SecuritySettings settings)
    {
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

        if (!_hasher.Verify(current, user.PasswordHash))
        {
            return HandlerResult.Refuse(SignInResult.InvalidCredentials);
        }

        var problem = _credentials.Check(user.Role, replacement);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        _users.SetPasswordHash(unit, user.Id, _hasher.Hash(replacement));
        return HandlerResult.Ok(user.Id.ToString());
    }
}
