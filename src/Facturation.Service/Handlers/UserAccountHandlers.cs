using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Time;
using Facturation.Service.Security;
using Facturation.Service.Shop;

namespace Facturation.Service.Handlers;

/// <summary>What the commands about one user have in common: read who it is about, do the work, and write a line in the activity log.</summary>
public abstract class UserAccountHandler : ICommandHandler
{
    private readonly IClock _clock;

    /// <summary>Creates the handler.</summary>
    protected UserAccountHandler(IClock clock) => _clock = clock;

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <summary>The users.</summary>
    protected UserRepository Users { get; } = new();

    /// <summary>The time now.</summary>
    protected DateTimeOffset Now => _clock.UtcNow;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        if (CommandPayload.Parse(request.Payload)?.Id("userId") is not { } id)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var user = Users.FindById(unit, id);
        if (user == null || user.ShopId != request.ShopId)
        {
            return HandlerResult.Refuse(DeactivateUserHandler.UserNotFound);
        }

        var problem = Change(unit, request, user);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        new ShopWriter(unit, request, _clock).Log(Name, user.Username);
        return HandlerResult.Ok(user.Id.ToString());
    }

    /// <summary>Changes the user; gives the reason when it must be refused, otherwise null.</summary>
    protected abstract string Change(UnitOfWork unit, CommandRequest request, UserRecord user);
}

/// <summary>The owner lets a locked person try again at once.</summary>
public sealed class UnlockUserHandler : UserAccountHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "UnlockUser";

    /// <summary>Creates the handler.</summary>
    public UnlockUserHandler(IClock clock)
        : base(clock)
    {
    }

    /// <inheritdoc />
    public override string Name => CommandName;

    /// <inheritdoc />
    protected override string Change(UnitOfWork unit, CommandRequest request, UserRecord user)
    {
        Users.SaveLockState(unit, user.Id, 0, 0, null);
        return null;
    }
}

/// <summary>The owner lets a switched-off person work again.</summary>
public sealed class ReactivateUserHandler : UserAccountHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "ReactivateUser";

    /// <summary>Creates the handler.</summary>
    public ReactivateUserHandler(IClock clock)
        : base(clock)
    {
    }

    /// <inheritdoc />
    public override string Name => CommandName;

    /// <inheritdoc />
    protected override string Change(UnitOfWork unit, CommandRequest request, UserRecord user)
    {
        Users.SetActive(unit, user.Id, true, Now);
        return null;
    }
}

/// <summary>
/// The owner gives somebody a new password or PIN, sent in <see cref="CommandRequest.Secret"/>. The person must choose another one at the next
/// sign-in, so the owner does not know it. For the own account there is <see cref="ChangePasswordHandler"/>, which asks for the old one.
/// </summary>
public sealed class ResetUserSecretHandler : UserAccountHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "ResetUserSecret";

    private readonly PasswordHasher _hasher;
    private readonly CredentialPolicy _credentials;

    /// <summary>Creates the handler.</summary>
    public ResetUserSecretHandler(PasswordHasher hasher, IClock clock, SecuritySettings settings)
        : base(clock)
    {
        _hasher = hasher;
        _credentials = new CredentialPolicy(settings);
    }

    /// <inheritdoc />
    public override string Name => CommandName;

    /// <inheritdoc />
    protected override string Change(UnitOfWork unit, CommandRequest request, UserRecord user)
    {
        if (user.Id == request.Actor.Id)
        {
            return CommandErrors.PermissionDenied;
        }

        var problem = _credentials.Check(user.Role, request.Secret);
        if (problem == null)
        {
            Users.SetPasswordHash(unit, user.Id, _hasher.Hash(request.Secret), mustChange: true);
        }

        return problem;
    }
}

/// <summary>The owner says what one person may do. Payload: <see cref="SaveUserRightsPayload"/>. It counts from that person's next request.</summary>
public sealed class SaveUserRightsHandler : UserAccountHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "SaveUserRights";

    /// <summary>A right is unknown, or it is about the owner or the inspector, whose rights are fixed.</summary>
    public const string InvalidRight = "invalid_right";

    /// <summary>Creates the handler.</summary>
    public SaveUserRightsHandler(IClock clock)
        : base(clock)
    {
    }

    /// <inheritdoc />
    public override string Name => CommandName;

    /// <inheritdoc />
    protected override string Change(UnitOfWork unit, CommandRequest request, UserRecord user)
    {
        var payload = Read(request.Payload);
        if (payload?.Rights == null || payload.RefusedFamilies == null)
        {
            return CommandPayload.Invalid;
        }

        var refused = payload.RefusedFamilies.Select(f => RightsCatalog.RefusedFamily + f).ToList();
        if (user.Role is Role.Owner or Role.Inspector || !payload.Rights.All(k => RightsCatalog.All.Any(r => r.Key == k)) || !refused.All(RightsCatalog.IsKnown))
        {
            return InvalidRight;
        }

        var wanted = new HashSet<string>(payload.Rights, StringComparer.Ordinal);
        var changes = RightsCatalog.All.Where(r => RightsCatalog.IsGivenTo(user.Role.ToString(), r.Key) != wanted.Contains(r.Key)).ToDictionary(r => r.Key, r => wanted.Contains(r.Key));
        foreach (var family in refused)
        {
            changes[family] = true;
        }

        Users.ReplaceRights(unit, user.Id, changes);
        return null;
    }

    private static SaveUserRightsPayload Read(string json)
    {
        try
        {
            return WireJson.Read<SaveUserRightsPayload>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
