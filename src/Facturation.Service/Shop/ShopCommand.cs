using System;
using System.Text.Json;
using Facturation.Core.Commands;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Time;
using Facturation.Service.Handlers;

namespace Facturation.Service.Shop;

/// <summary>
/// One change to the shop: its name, the rights that allow it, and what it does. The payload is read first; a payload that does not fit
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
    /// <param name="rights">The rights that allow it; one of them is enough.</param>
    /// <param name="run">Does the work and gives the result back.</param>
    public ShopCommand(IClock clock, string name, string[] rights, Func<ShopWriter, TPayload, string> run)
    {
        _clock = clock;
        _run = run;
        Name = name;
        Rights = rights;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string[] Rights { get; }

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        try
        {
            var payload = WireJson.Read<TPayload>(request.Payload ?? string.Empty);
            if (payload == null)
            {
                return HandlerResult.Refuse(CommandPayload.Invalid);
            }

            var shop = new ShopWriter(unit, request, _clock);
            var result = _run(shop, payload);
            shop.Prices.Write(shop);
            return HandlerResult.Ok(result);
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

/// <summary>A shop command with the rights it needs.</summary>
public interface IShopCommand : ICommandHandler
{
    /// <summary>The rights that allow it; one of them is enough.</summary>
    string[] Rights { get; }
}
