using System;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Handlers;

/// <summary>
/// Owner adds a user. Payload: <c>{"username":"amine","role":"Cashier"}</c>. The new password or PIN travels in
/// <see cref="CommandRequest.Secret"/>, so it is never stored or audited as text. The person must choose another one at the first sign-in.
/// </summary>
public sealed class CreateUserHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "CreateUser";

    /// <summary>The username is already used in this shop (letter case ignored).</summary>
    public const string UsernameTaken = "username_taken";

    /// <summary>The role in the payload is not one of Cashier, Manager, Owner.</summary>
    public const string InvalidRole = "invalid_role";

    private readonly PasswordHasher _hasher;
    private readonly IClock _clock;
    private readonly CredentialPolicy _credentials;
    private readonly UserRepository _users = new();

    /// <summary>Creates the handler.</summary>
    public CreateUserHandler(PasswordHasher hasher, IClock clock, SecuritySettings settings)
    {
        _hasher = hasher;
        _clock = clock;
        _credentials = new CredentialPolicy(settings);
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var payload = CommandPayload.Parse(request.Payload);
        var username = payload?.Text("username");
        var roleText = payload?.Text("role");
        if (username == null || roleText == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        if (!Enum.TryParse(roleText, out Role role) || !Enum.IsDefined(typeof(Role), role))
        {
            return HandlerResult.Refuse(InvalidRole);
        }

        var problem = _credentials.CheckUsername(username) ?? _credentials.Check(role, request.Secret);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        if (_users.FindByUsername(unit, username) != null)
        {
            return HandlerResult.Refuse(UsernameTaken);
        }

        var user = new UserRecord { Id = Guid.NewGuid(), ShopId = request.ShopId, Username = username, PasswordHash = _hasher.Hash(request.Secret), Role = role, Active = true, MustChange = true };
        _users.Insert(unit, user, _clock.UtcNow);
        return HandlerResult.Ok(user.Id.ToString());
    }
}
