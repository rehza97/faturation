using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>The content of the <c>CreateCustomer</c> command. Leave <see cref="Code"/> empty to get the next automatic code ("C-0001").</summary>
public sealed class CreateCustomerPayload
{
    /// <summary>The code people quote, or null for an automatic one.</summary>
    public string Code { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Name { get; set; }

    /// <summary>The phone number, or null.</summary>
    public string Phone { get; set; }

    /// <summary>The address, or null.</summary>
    public string Address { get; set; }

    /// <summary>Private notes for managers, or null.</summary>
    public string Notes { get; set; }
}

/// <summary>The content of the <c>UpdateCustomer</c> command. The code cannot be changed.</summary>
public sealed class UpdateCustomerPayload
{
    /// <summary>The customer to change.</summary>
    public string Id { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Name { get; set; }

    /// <summary>The phone number, or null.</summary>
    public string Phone { get; set; }

    /// <summary>The address, or null.</summary>
    public string Address { get; set; }

    /// <summary>Private notes for managers, or null.</summary>
    public string Notes { get; set; }

    /// <summary>False to switch the customer off.</summary>
    public bool Active { get; set; }
}

/// <summary>One customer in the list.</summary>
public sealed class CustomerSummary
{
    /// <summary>Identifier.</summary>
    public string Id { get; set; }

    /// <summary>The code people quote.</summary>
    public string Code { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Name { get; set; }

    /// <summary>The phone number, or null.</summary>
    public string Phone { get; set; }

    /// <summary>The address, or null.</summary>
    public string Address { get; set; }

    /// <summary>Private notes. Filled only for a manager or the owner; always null for a cashier.</summary>
    public string Notes { get; set; }

    /// <summary>False once switched off.</summary>
    public bool Active { get; set; }
}

/// <summary>Answer to <see cref="RpcOperations.ListCustomers"/>.</summary>
public sealed class CustomersInfo
{
    /// <summary>One page of the matching customers, by name.</summary>
    public List<CustomerSummary> Customers { get; set; } = new();

    /// <summary>How many customers match in all (not only this page).</summary>
    public int Total { get; set; }

    /// <summary>The position of the first customer of this page among the matching ones.</summary>
    public int Offset { get; set; }
}
