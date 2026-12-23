using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Unit;

namespace Facturation.Service.Handlers;

/// <summary>A manager enters a delivery. Payload: <c>StockEntryPayload</c> with a positive quantity. The result is the new stock on hand (times 1000).</summary>
public sealed class ReceiveStockHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "ReceiveStock";

    private readonly StockPoster _poster;

    /// <summary>Creates the handler.</summary>
    public ReceiveStockHandler(StockPoster poster)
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

        var problem = StockRules.CheckReceipt(quantity.Value);
        return problem != null
            ? HandlerResult.Refuse(problem)
            : _poster.Post(unit, request, payload.Id("itemId"), StockMovementKind.Receipt, quantity.Value, payload.Text("note")?.Trim());
    }
}
