using System;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// The part receiving stock and correcting stock have in common: find the product, check it can hold stock, check the new total, then
/// write the ledger row and the balance together. Returns the new stock on hand (times 1000) as the answer to remember.
/// </summary>
public sealed class StockPoster
{
    /// <summary>The product identifier matches no product.</summary>
    public const string ProductNotFound = "product_not_found";

    /// <summary>The product is switched off.</summary>
    public const string ProductInactive = "product_inactive";

    private readonly IClock _clock;
    private readonly StockSettings _settings;
    private readonly CatalogRepository _catalog = new();
    private readonly StockRepository _stock = new();

    /// <summary>Creates the poster.</summary>
    public StockPoster(IClock clock, StockSettings settings)
    {
        _clock = clock;
        _settings = settings;
    }

    /// <summary>Posts one movement. The quantity and reason must already have been checked by <see cref="StockRules"/>.</summary>
    public HandlerResult Post(UnitOfWork unit, CommandRequest request, Guid? itemId, StockMovementKind kind, long signedQuantityScaled, string reason)
    {
        var product = itemId == null ? null : _catalog.FindById(unit, itemId.Value);
        if (product == null || product.ShopId != request.ShopId)
        {
            return HandlerResult.Refuse(ProductNotFound);
        }

        if (!product.StockTracked)
        {
            return HandlerResult.Refuse(StockRules.ItemNotTracked);
        }

        if (!product.Active)
        {
            return HandlerResult.Refuse(ProductInactive);
        }

        var location = _stock.EnsureDefaultLocation(unit, request.ShopId);
        var problem = StockRules.Apply(_stock.OnHand(unit, product.Id, location), signedQuantityScaled, _settings, out var newBalance);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        _stock.Post(unit, request.ShopId, product.Id, location, request.Actor.Id, kind, signedQuantityScaled, reason, request.CommandId, _clock.UtcNow);
        return HandlerResult.Ok(newBalance.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
