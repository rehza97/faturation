using System;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Customers;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// Anyone signed in (a cashier too, so a credit sale is not blocked at the till) adds a customer profile. Payload: see <c>CreateCustomerPayload</c>.
/// Without a code the next automatic one ("C-0001") is used. The result is the customer's identifier.
/// </summary>
public sealed class CreateCustomerHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "CreateCustomer";

    /// <summary>Another customer already uses this code.</summary>
    public const string CodeTaken = "code_taken";

    private readonly IClock _clock;
    private readonly CustomerRepository _customers = new();
    private readonly NumberSeriesRepository _numbers = new();

    /// <summary>Creates the handler.</summary>
    public CreateCustomerHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public HandlerResult Handle(UnitOfWork unit, CommandRequest request)
    {
        var payload = CommandPayload.Parse(request.Payload);
        var name = payload?.Text("name");
        if (name == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var code = BlankToNull(payload.Text("code"));
        var phone = BlankToNull(payload.Text("phone"));
        var address = BlankToNull(payload.Text("address"));
        var notes = BlankToNull(payload.Text("notes"));
        var problem = CustomerRules.Check(name, code, phone, address, notes);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        if (code == null)
        {
            // The next number comes from a counter, not from reading every customer (that took half a second at 500 000 customers).
            // The loop only repeats if a code of that form already exists from before the counter was seeded.
            do
            {
                code = CustomerRules.FormatCode(_numbers.Allocate(unit, request.ShopId, NumberSeriesRepository.CustomerKind, string.Empty));
            }
            while (_customers.FindByCode(unit, request.ShopId, code) != null);
        }
        else
        {
            if (_customers.FindByCode(unit, request.ShopId, code) != null)
            {
                return HandlerResult.Refuse(CodeTaken);
            }

            var typedNumber = CustomerRules.NumberOf(code);
            if (typedNumber != null)
            {
                _numbers.RaiseTo(unit, request.ShopId, NumberSeriesRepository.CustomerKind, string.Empty, typedNumber.Value + 1);
            }
        }

        var customer = new CustomerRecord
        {
            Id = Guid.NewGuid(),
            ShopId = request.ShopId,
            Code = code,
            Name = name.Trim(),
            Phone = phone,
            Address = address,
            Notes = notes,
            Active = true,
        };
        _customers.Insert(unit, customer, _clock.UtcNow);
        return HandlerResult.Ok(customer.Id.ToString());
    }

    private static string BlankToNull(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
