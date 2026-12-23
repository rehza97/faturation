namespace Facturation.Core.Domain.Stock;

/// <summary>The stock policies the owner chose, in one place so changing one is one edit (ADR 0014).</summary>
public sealed class StockSettings
{
    /// <summary>The normal values used by the real service.</summary>
    public static StockSettings Default { get; } = new();

    /// <summary>
    /// True (chosen by the owner on 2026-12-23): stock may go below zero, for example when goods are sold before the delivery is entered.
    /// The screens show negative stock with a warning. When false, a movement that would go below zero is refused.
    /// </summary>
    public bool AllowNegativeStock { get; set; } = true;
}
