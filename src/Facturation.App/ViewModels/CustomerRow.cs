using Facturation.App.Resources;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>One line of the customers list, with everything already turned into the text shown on screen.</summary>
public sealed class CustomerRow
{
    /// <summary>Creates a row from the service's answer.</summary>
    public CustomerRow(CustomerSummary customer)
    {
        Customer = customer;
        StatusText = Texts.Get(customer.Active ? "Users.Active" : "Users.Inactive");
    }

    /// <summary>The service's data for this customer.</summary>
    public CustomerSummary Customer { get; }

    /// <summary>The identifier.</summary>
    public string Id => Customer.Id;

    /// <summary>The code, for example "C-0001".</summary>
    public string Code => Customer.Code;

    /// <summary>The name.</summary>
    public string Name => Customer.Name;

    /// <summary>The phone number, or empty.</summary>
    public string Phone => Customer.Phone ?? string.Empty;

    /// <summary>"Actif" or "Désactivé".</summary>
    public string StatusText { get; }
}
