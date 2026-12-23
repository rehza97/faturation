using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Billing;
using Facturation.Core.Domain.Cash;
using Facturation.Core.Domain.Stock;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// The sale. One command carries every line and every payment, and everything it does happens in ONE transaction (tests E16 E17 E18 E19):
/// the next invoice number, the invoice and its frozen lines, the stock taken out, the payments, the customer's account and the cash in the drawer.
/// Any refusal happens BEFORE the first row is written, so a refused sale leaves nothing behind. Payload: see <c>IssueInvoicePayload</c>.
/// The result is the invoice identifier. Prices include tax; the service reads each product's tax rate and works out every amount itself.
/// </summary>
public sealed class IssueInvoiceHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "IssueInvoice";

    /// <summary>A product on the invoice is unknown, belongs to another shop, or is switched off.</summary>
    public const string ProductNotFound = "product_not_found";

    /// <summary>A product on the invoice is switched off.</summary>
    public const string ProductInactive = "product_inactive";

    /// <summary>The catalogue price is not the price the screen showed.</summary>
    public const string PriceChanged = "price_changed";

    /// <summary>The named customer does not exist in this shop.</summary>
    public const string CustomerNotFound = "customer_not_found";

    /// <summary>The named customer is switched off.</summary>
    public const string CustomerInactive = "customer_inactive";

    /// <summary>The clock shows an earlier year than the last invoice (test E22): numbers never go backwards.</summary>
    public const string ClockRollback = "clock_rollback";

    private readonly IClock _clock;
    private readonly StockSettings _stockSettings;
    private readonly CatalogRepository _catalog = new();
    private readonly CustomerRepository _customers = new();
    private readonly StockRepository _stock = new();
    private readonly NumberSeriesRepository _numbers = new();
    private readonly DocumentRepository _documents = new();
    private readonly PaymentRepository _payments = new();
    private readonly CustomerAccountRepository _accounts = new();
    private readonly CashSessionRepository _sessions = new();

    /// <summary>Creates the handler.</summary>
    public IssueInvoiceHandler(IClock clock, StockSettings stockSettings)
    {
        _clock = clock;
        _stockSettings = stockSettings;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var payload = CommandPayload.Parse(request.Payload);
        if (payload == null || !ReadLines(payload, out var lines, out var itemIds) || !ReadPayments(payload, out var payments, out var customerId))
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        // 1. Check everything. Nothing is written until the last check has passed.
        var products = new List<ProductRecord>();
        for (var i = 0; i < lines.Count; i++)
        {
            var product = _catalog.FindById(unit, itemIds[i]);
            if (product == null || product.ShopId != request.ShopId)
            {
                return HandlerResult.Refuse(ProductNotFound);
            }

            if (!product.Active)
            {
                return HandlerResult.Refuse(ProductInactive);
            }

            if (product.PriceMinor != lines[i].UnitPriceMinor)
            {
                return HandlerResult.Refuse(PriceChanged);
            }

            lines[i].TaxRateScaled = product.TaxRateScaled;
            products.Add(product);
        }

        var totals = InvoiceCalculator.Calculate(lines, out var problem);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        CustomerRecord customer = null;
        if (customerId != null)
        {
            customer = _customers.FindById(unit, customerId.Value);
            if (customer == null || customer.ShopId != request.ShopId)
            {
                return HandlerResult.Refuse(CustomerNotFound);
            }

            if (!customer.Active)
            {
                return HandlerResult.Refuse(CustomerInactive);
            }
        }

        problem = InvoiceRules.CheckPayments(totals.TotalMinor, payments, customer != null, out var paidMinor);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        var session = _sessions.FindOpen(unit, request.ShopId);
        if (session == null && payments.Any(p => p.Method == PaymentMethod.Cash))
        {
            return HandlerResult.Refuse(CashRules.NoOpenSession);
        }

        var now = _clock.UtcNow;
        var local = now.ToLocalTime();
        var seriesKey = local.Year.ToString("D4", CultureInfo.InvariantCulture);
        var latest = _numbers.LatestKey(unit, request.ShopId, NumberSeriesRepository.InvoiceKind);
        if (latest != null && string.CompareOrdinal(latest, seriesKey) > 0)
        {
            return HandlerResult.Refuse(ClockRollback);
        }

        var stockLines = StockToTake(unit, request.ShopId, lines, products, out var stockProblem);
        if (stockProblem != null)
        {
            return HandlerResult.Refuse(stockProblem);
        }

        // 2. Write everything.
        var number = _numbers.Allocate(unit, request.ShopId, NumberSeriesRepository.InvoiceKind, seriesKey);
        var document = new DocumentRecord
        {
            Id = Guid.NewGuid(),
            ShopId = request.ShopId,
            Kind = DocumentRepository.InvoiceKind,
            SeriesKey = seriesKey,
            Number = number,
            NumberText = InvoiceRules.FormatNumber(local.Year, number),
            CustomerId = customer?.Id,
            BuyerName = customer?.Name,
            BuyerCode = customer?.Code,
            SellerName = _documents.SellerName(unit, request.ShopId),
            BusinessDate = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IssuedAt = now,
            IssuerId = request.Actor.Id,
            SubtotalMinor = totals.SubtotalMinor,
            TaxMinor = totals.TaxMinor,
            TotalMinor = totals.TotalMinor,
        };
        for (var i = 0; i < lines.Count; i++)
        {
            document.Lines.Add(new DocumentLineRecord
            {
                LineNo = i + 1,
                ItemId = products[i].Id,
                Label = products[i].Label,
                Sku = products[i].Sku,
                QuantityScaled = lines[i].QuantityScaled,
                UnitPriceMinor = lines[i].UnitPriceMinor,
                TaxRateScaled = lines[i].TaxRateScaled,
                TaxMinor = totals.Lines[i].TaxMinor,
                TotalMinor = totals.Lines[i].TotalMinor,
            });
        }

        _documents.Insert(unit, document, request.CommandId);
        foreach (var stockLine in stockLines)
        {
            _stock.Post(unit, request.ShopId, stockLine.ItemId, stockLine.LocationId, request.Actor.Id, StockMovementKind.Sale, -stockLine.QuantityScaled, null, request.CommandId, now, document.Id);
        }

        if (customer != null && totals.TotalMinor > 0)
        {
            _accounts.Add(unit, request.ShopId, customer.Id, CustomerAccountRepository.SaleKind, totals.TotalMinor, document.Id, null, request.Actor.Id, request.CommandId, now);
        }

        foreach (var payment in payments)
        {
            var isCash = payment.Method == PaymentMethod.Cash;
            var paymentId = _payments.Insert(unit, request.ShopId, customer?.Id, payment.Method.ToString(), payment.AmountMinor, request.Actor.Id, isCash ? session.Id : null, request.CommandId, now);
            _payments.Allocate(unit, paymentId, document.Id, payment.AmountMinor);
            if (customer != null)
            {
                _accounts.Add(unit, request.ShopId, customer.Id, CustomerAccountRepository.PaymentKind, -payment.AmountMinor, document.Id, paymentId, request.Actor.Id, request.CommandId, now);
            }

            if (isCash)
            {
                _sessions.AddMovement(unit, request.ShopId, session.Id, CashSessionRepository.SaleCashKind, payment.AmountMinor, paymentId, request.Actor.Id, request.CommandId, now);
            }
        }

        return HandlerResult.Ok(document.Id.ToString());
    }

    /// <summary>Adds up the quantity of each stock-tracked product (the same product on two lines counts once) and checks the new balance of each.</summary>
    private List<StockLine> StockToTake(UnitOfWork unit, Guid shopId, List<InvoiceLineInput> lines, List<ProductRecord> products, out string problem)
    {
        problem = null;
        var location = _stock.EnsureDefaultLocation(unit, shopId);
        var quantities = new Dictionary<Guid, long>();
        var order = new List<Guid>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (!products[i].StockTracked)
            {
                continue;
            }

            if (!quantities.ContainsKey(products[i].Id))
            {
                quantities[products[i].Id] = 0;
                order.Add(products[i].Id);
            }

            quantities[products[i].Id] += lines[i].QuantityScaled; // at most 200 lines of at most 1e9: cannot overflow
        }

        var result = new List<StockLine>();
        foreach (var itemId in order)
        {
            problem = StockRules.Apply(_stock.OnHand(unit, itemId, location), -quantities[itemId], _stockSettings, out _);
            if (problem != null)
            {
                return null;
            }

            result.Add(new StockLine { ItemId = itemId, LocationId = location, QuantityScaled = quantities[itemId] });
        }

        return result;
    }

    private static bool ReadLines(CommandPayload payload, out List<InvoiceLineInput> lines, out List<Guid> itemIds)
    {
        lines = new List<InvoiceLineInput>();
        itemIds = new List<Guid>();
        var items = payload.Items("lines");
        if (items == null)
        {
            return false;
        }

        foreach (var item in items)
        {
            var itemId = item.Id("itemId");
            var quantity = item.Integer("quantityScaled");
            var price = item.Integer("unitPriceMinor");
            if (itemId == null || quantity == null || price == null)
            {
                return false;
            }

            itemIds.Add(itemId.Value);
            lines.Add(new InvoiceLineInput { ItemId = itemId.Value, QuantityScaled = quantity.Value, UnitPriceMinor = price.Value });
        }

        return true;
    }

    private static bool ReadPayments(CommandPayload payload, out List<PaymentInput> payments, out Guid? customerId)
    {
        payments = new List<PaymentInput>();
        customerId = null;
        var text = payload.Text("customerId");
        if (!string.IsNullOrEmpty(text))
        {
            customerId = payload.Id("customerId");
            if (customerId == null)
            {
                return false;
            }
        }

        var items = payload.Has("payments") ? payload.Items("payments") : new List<CommandPayload>();
        if (items == null)
        {
            return false;
        }

        foreach (var item in items)
        {
            var amount = item.Integer("amountMinor");
            if (amount == null || !Enum.TryParse<PaymentMethod>(item.Text("method"), false, out var method) || !Enum.IsDefined(typeof(PaymentMethod), method))
            {
                return false;
            }

            payments.Add(new PaymentInput { Method = method, AmountMinor = amount.Value });
        }

        return true;
    }

    private sealed class StockLine
    {
        public Guid ItemId { get; set; }

        public Guid LocationId { get; set; }

        public long QuantityScaled { get; set; }
    }
}
