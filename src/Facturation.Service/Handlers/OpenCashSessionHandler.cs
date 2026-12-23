using Facturation.Core.Commands;
using Facturation.Core.Domain.Cash;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// A manager or the owner opens the cash drawer for the day with a starting float. Cash can only be taken while a session is open.
/// Payload: see <c>OpenCashSessionPayload</c>. The result is the session identifier.
/// </summary>
public sealed class OpenCashSessionHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "OpenCashSession";

    private readonly IClock _clock;
    private readonly CashSessionRepository _sessions = new();

    /// <summary>Creates the handler.</summary>
    public OpenCashSessionHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var amount = CommandPayload.Parse(request.Payload)?.Integer("floatMinor");
        if (amount == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var problem = CashRules.CheckFloat(amount.Value);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        if (_sessions.FindOpen(unit, request.ShopId) != null)
        {
            return HandlerResult.Refuse(CashRules.SessionAlreadyOpen);
        }

        var id = _sessions.Open(unit, request.ShopId, request.Actor.Id, amount.Value, request.CommandId, _clock.UtcNow);
        return HandlerResult.Ok(id.ToString());
    }
}
