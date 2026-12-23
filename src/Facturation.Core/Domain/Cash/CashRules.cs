namespace Facturation.Core.Domain.Cash;

/// <summary>Rules for the cash drawer. Today only opening a session; closing, counting and expenses come later.</summary>
public static class CashRules
{
    /// <summary>The opening float is negative or absurdly large.</summary>
    public const string InvalidFloat = "invalid_float";

    /// <summary>A drawer session is already open for the shop (only one at a time).</summary>
    public const string SessionAlreadyOpen = "session_already_open";

    /// <summary>A cash payment was taken but no drawer session is open.</summary>
    public const string NoOpenSession = "no_open_session";

    /// <summary>The largest opening float: 10 000 000,00 DA in centimes.</summary>
    public const long MaxFloatMinor = 1_000_000_000;

    /// <summary>Returns <see cref="InvalidFloat"/> or null.</summary>
    public static string CheckFloat(long floatMinor) => floatMinor < 0 || floatMinor > MaxFloatMinor ? InvalidFloat : null;
}
