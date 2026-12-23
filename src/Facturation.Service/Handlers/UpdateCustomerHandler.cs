using Facturation.Core.Commands;
using Facturation.Core.Domain.Customers;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Time;

namespace Facturation.Service.Handlers;

/// <summary>
/// A manager or the owner changes a customer's name, phone, address or notes, or switches the customer off or on again.
/// The code never changes. Customers are never deleted, so old documents keep pointing at them. The result is the customer's identifier.
/// </summary>
public sealed class UpdateCustomerHandler : ICommandHandler
{
    /// <summary>The command name.</summary>
    public const string CommandName = "UpdateCustomer";

    /// <summary>The identifier in the payload matches no customer.</summary>
    public const string CustomerNotFound = "customer_not_found";

    private readonly IClock _clock;
    private readonly CustomerRepository _customers = new();

    /// <summary>Creates the handler.</summary>
    public UpdateCustomerHandler(IClock clock)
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
        var active = payload?.Bool("active");
        if (name == null || active == null || payload.Text("id") == null)
        {
            return HandlerResult.Refuse(CommandPayload.Invalid);
        }

        var phone = BlankToNull(payload.Text("phone"));
        var address = BlankToNull(payload.Text("address"));
        var notes = BlankToNull(payload.Text("notes"));
        var problem = CustomerRules.Check(name, null, phone, address, notes);
        if (problem != null)
        {
            return HandlerResult.Refuse(problem);
        }

        var id = payload.Id("id");
        var customer = id == null ? null : _customers.FindById(unit, id.Value);
        if (customer == null || customer.ShopId != request.ShopId)
        {
            return HandlerResult.Refuse(CustomerNotFound);
        }

        customer.Name = name.Trim();
        customer.Phone = phone;
        customer.Address = address;
        customer.Notes = notes;
        customer.Active = active.Value;
        _customers.Update(unit, customer, _clock.UtcNow);
        return HandlerResult.Ok(customer.Id.ToString());
    }

    private static string BlankToNull(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
