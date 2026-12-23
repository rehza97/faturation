using System;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// Owner switches a user off. Payload: <c>{"userId":"..."}</c>. The user row and all their history stay (blueprint model rules);
/// their open session stops working at their next request because the session store reads the user again every time (test E09).
/// </summary>
public sealed class DeactivateUserHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "DeactivateUser";

    /// <summary>No user has that identifier.</summary>
    public const string UserNotFound = "user_not_found";

    /// <summary>The shop must always keep at least one active owner, or nobody could manage users or restore data.</summary>
    public const string LastOwner = "last_owner";

    private readonly IClock _clock;
    private readonly UserRepository _users = new();

    /// <summary>Creates the handler.</summary>
    public DeactivateUserHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var idText = CommandPayload.Parse(request.Payload)?.Text("userId");
        if (idText == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        if (!Guid.TryParse(idText, out var userId))
        {
            return HandlerResult.Refuse(UserNotFound);
        }

        var user = _users.FindById(unit, userId);
        if (user == null || user.ShopId != request.ShopId)
        {
            return HandlerResult.Refuse(UserNotFound);
        }

        if (user.Active && user.Role == Role.Owner && _users.CountActiveOwners(unit) <= 1)
        {
            return HandlerResult.Refuse(LastOwner);
        }

        _users.SetActive(unit, userId, false, _clock.UtcNow);
        return HandlerResult.Ok(userId.ToString());
    }
}
