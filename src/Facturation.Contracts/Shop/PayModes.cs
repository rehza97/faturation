namespace Facturation.Contracts.Shop;

/// <summary>The ways to pay, in the order the screens show them. A row stores the place in this list.</summary>
public static class PayModes
{
    /// <summary>Cash.</summary>
    public const int Cash = 0;

    /// <summary>"A terme": nothing is paid now.</summary>
    public const int Later = 6;

    /// <summary>True for a mode where money moves: everything from cash to "other".</summary>
    public static bool IsPaid(int mode) => mode >= Cash && mode < Later;

    /// <summary>True for a mode that can go through one of the shop's bank accounts.</summary>
    public static bool UsesBank(int mode) => mode > Cash && mode < Later;
}
