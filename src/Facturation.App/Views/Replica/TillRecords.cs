using System;

namespace Facturation.App.Views.Replica;

/// <summary>The money a person starts a day with.</summary>
internal sealed class TillFloat
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>The day.</summary>
    public DateTime Day { get; set; }

    /// <summary>Whose till.</summary>
    public string User { get; set; }

    /// <summary>The amount.</summary>
    public decimal Amount { get; set; }
}

/// <summary>The count that closed the till of a person for a day.</summary>
internal sealed class TillClosing
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }

    /// <summary>The day.</summary>
    public DateTime Day { get; set; }

    /// <summary>Whose till.</summary>
    public string User { get; set; }

    /// <summary>The money it started with.</summary>
    public decimal Float { get; set; }

    /// <summary>The cash taken less the cash given, when it was counted.</summary>
    public decimal Cash { get; set; }

    /// <summary>What should have been there.</summary>
    public decimal Expected => Float + Cash;

    /// <summary>What was found.</summary>
    public decimal Counted { get; set; }

    /// <summary>What was found less what should have been there.</summary>
    public decimal Gap => Counted - Expected;

    /// <summary>The cash that moved on this day after the count; zero as it should be.</summary>
    public decimal Since => ShopBook.CashOf(User, Day) - Cash;

    /// <summary>The free remark.</summary>
    public string Remark { get; set; } = string.Empty;

    /// <summary>Who counted.</summary>
    public string ClosedBy { get; set; }

    /// <summary>When it was counted.</summary>
    public DateTime ClosedAt { get; set; }
}
