using System;
using System.Text.Json;
using Facturation.Core;
using Facturation.Core.Commands;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Time;
using Facturation.Service.Handlers;

namespace Facturation.Service.Shop;

/// <summary>
/// One change to the shop: its name, the lowest role that may do it, and what it does. The payload is read first; a payload that does not fit
/// is a refusal. A <see cref="ShopRefusal"/> thrown anywhere undoes everything, because the pipeline does not commit a refused command.
/// </summary>
/// <typeparam name="TPayload">The payload type.</typeparam>
internal sealed class ShopCommand<TPayload> : IShopCommand
    where TPayload : class
{
    private readonly IClock _clock;
    private readonly Func<ShopWriter, TPayload, string> _run;

    /// <summary>Creates the command.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="name">The command name.</param>
    /// <param name="lowestRole">The lowest role that may send it.</param>
    /// <param name="run">Does the work and gives the result back.</param>
    public ShopCommand(IClock clock, string name, Role lowestRole, Func<ShopWriter, TPayload, string> run)
    {
        _clock = clock;
        _run = run;
        Name = name;
        LowestRole = lowestRole;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public Role LowestRole { get; }

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        try
        {
            var payload = WireJson.Read<TPayload>(request.Payload ?? string.Empty);
            return payload == null ? HandlerResult.Refuse(CommandPayload.Invalid) : HandlerResult.Ok(_run(new ShopWriter(unit, request, _clock), payload));
        }
        catch (JsonException)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }
        catch (ShopRefusal refusal)
        {
            return HandlerResult.Refuse(refusal.Message);
        }
    }
}

/// <summary>A shop command with the role it needs.</summary>
public interface IShopCommand : ICommandHandler
{
    /// <summary>The lowest role that may send it.</summary>
    Role LowestRole { get; }
}
