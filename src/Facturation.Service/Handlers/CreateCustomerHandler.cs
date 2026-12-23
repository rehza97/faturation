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

        code ??= CustomerRules.NextCode(_customers.AllCodes(unit));
        if (_customers.FindByCode(unit, code) != null)
        {
            return HandlerResult.Refuse(CodeTaken);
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
