using System.Collections.Generic;

namespace Facturation.App.Views.Replica.Baskets;

/// <summary>The baskets of one person as they are written on the disk: only identifiers and numbers, never a name.</summary>
public sealed class SavedBaskets
{
    /// <summary>The basket on the screen, from 0.</summary>
    public int Current { get; set; }

    /// <summary>The baskets in the order of the screen.</summary>
    public List<SavedBasket> Baskets { get; set; } = new();
}

/// <summary>One basket.</summary>
public sealed class SavedBasket
{
    /// <summary>The client, or null for an anonymous one.</summary>
    public string ClientId { get; set; }

    /// <summary>The discount on the whole sale.</summary>
    public decimal Discount { get; set; }

    /// <summary>The moment of the sale when its confirmation was started, otherwise null. It tells later whether that sale was saved.</summary>
    public string SaleMoment { get; set; }

    /// <summary>The lines.</summary>
    public List<SavedLine> Lines { get; set; } = new();
}

/// <summary>One line of a basket.</summary>
public sealed class SavedLine
{
    /// <summary>The article.</summary>
    public string ArticleId { get; set; }

    /// <summary>The quantity.</summary>
    public decimal Quantity { get; set; }

    /// <summary>The price asked.</summary>
    public decimal Price { get; set; }

    /// <summary>The list price at that time. When both are the same, nobody typed a price, so the line follows the list.</summary>
    public decimal ListPrice { get; set; }

    /// <summary>True when the goods leave with the client.</summary>
    public bool Delivered { get; set; } = true;
}
