using System;

namespace Facturation.Data.Repositories;

/// <summary>One customer profile as stored.</summary>
public sealed class CustomerRecord
{
    /// <summary>Identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>The shop.</summary>
    public Guid ShopId { get; set; }

    /// <summary>The code people quote, for example "C-0001". Never changes.</summary>
    public string Code { get; set; }

    /// <summary>The name shown to people.</summary>
    public string Name { get; set; }

    /// <summary>The phone number, or null.</summary>
    public string Phone { get; set; }

    /// <summary>The address, or null.</summary>
    public string Address { get; set; }

    /// <summary>Private notes for managers, or null.</summary>
    public string Notes { get; set; }

    /// <summary>False once switched off (never deleted).</summary>
    public bool Active { get; set; }
}
