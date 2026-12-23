using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Unit;

namespace Facturation.Service.Handlers;

/// <summary>
/// A manager corrects the stock after a loss, breakage or a counting mistake. Payload: <c>StockEntryPayload</c> with a signed, non-zero quantity and a
/// required reason (the note). The result is the new stock on hand (times 1000).
/// </summary>
public sealed class AdjustStockHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "AdjustStock";

    private readonly StockPoster _poster;

    /// <summary>Creates the handler.</summary>
    public AdjustStockHandler(StockPoster poster)
    {
        _poster = poster;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var payload = CommandPayload.Parse(request.Payload);
        var quantity = payload?.Integer("quantityScaled");
        if (payload == null || quantity == null || payload.Text("itemId") == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var reason = payload.Text("note");
        var problem = StockRules.CheckAdjustment(quantity.Value, reason);
        return problem != null
            ? HandlerResult.Refuse(problem)
            : _poster.Post(unit, request, payload.Id("itemId"), StockMovementKind.Adjustment, quantity.Value, reason.Trim());
    }
}
