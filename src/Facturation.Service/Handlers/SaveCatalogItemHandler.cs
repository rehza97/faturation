using System;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Catalog;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;
using Facturation.Service.Shop;

namespace Facturation.Service.Handlers;

/// <summary>
/// A manager adds a product or service, or changes one (including switching it off). Payload: see <c>SaveCatalogItemPayload</c>.
/// Products are never deleted. The result is the product's identifier.
/// </summary>
public sealed class SaveCatalogItemHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "SaveCatalogItem";

    /// <summary>The identifier in the payload matches no product.</summary>
    public const string ProductNotFound = "product_not_found";

    /// <summary>Another product already uses this SKU.</summary>
    public const string SkuTaken = "sku_taken";

    /// <summary>Another product already uses this barcode.</summary>
    public const string BarcodeTaken = "barcode_taken";

    /// <summary>A product that already has stock movements cannot change between "counted" and "service".</summary>
    public const string TrackingLocked = "tracking_locked";

    private readonly IClock _clock;
    private readonly CatalogRepository _catalog = new();
    private readonly StockRepository _stock = new();

    /// <summary>Creates the handler.</summary>
    public SaveCatalogItemHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var payload = CommandPayload.Parse(request.Payload);
        var label = payload?.Text("label");
        var price = payload?.Integer("priceMinor");
        var tax = payload?.Integer("taxRateScaled");
        var tracked = payload?.Bool("stockTracked");
        var active = payload?.Bool("active");
        if (label == null || price == null || tax == null || tracked == null || active == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var sku = payload.Text("sku")?.Trim();
        var barcode = payload.Text("barcode")?.Trim();
        var problem = CatalogRules.Check(label, sku, barcode, price.Value, tax.Value);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        ProductRecord product;
        var hasId = payload.Text("id") != null;
        if (hasId)
        {
            var id = payload.Id("id");
            product = id == null ? null : _catalog.FindById(unit, id.Value);
            if (product == null || product.ShopId != request.ShopId)
            {
                return HandlerResult.Refuse(ProductNotFound);
            }
        }
        else
        {
            product = new ProductRecord { Id = Guid.NewGuid(), ShopId = request.ShopId };
        }

        if (sku != null && _catalog.FindBySku(unit, request.ShopId, sku) is { } sameSku && sameSku.Id != product.Id)
        {
            return HandlerResult.Refuse(SkuTaken);
        }

        if (barcode != null && _catalog.FindByBarcode(unit, request.ShopId, barcode) is { } sameBarcode && sameBarcode.Id != product.Id)
        {
            return HandlerResult.Refuse(BarcodeTaken);
        }

        if (hasId && product.StockTracked != tracked.Value && _stock.HasMovements(unit, product.Id))
        {
            return HandlerResult.Refuse(TrackingLocked);
        }

        product.Label = label.Trim();
        product.Sku = sku;
        product.Barcode = barcode;
        product.PriceMinor = price.Value;
        product.TaxRateScaled = tax.Value;
        product.StockTracked = tracked.Value;
        product.Active = active.Value;
        if (hasId)
        {
            var shop = new ShopWriter(unit, request, _clock);
            shop.Prices.Note(shop, product.Id.ToString());
            _catalog.Update(unit, product, _clock.UtcNow);
            shop.Prices.Write(shop);
        }
        else
        {
            _catalog.Insert(unit, product, _clock.UtcNow);
        }

        return HandlerResult.Ok(product.Id.ToString());
    }
}
