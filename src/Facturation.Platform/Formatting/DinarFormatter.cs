using System.Globalization;

namespace Facturation.Platform.Formatting;

/// <summary>
/// Shows amounts the way the shop expects: <c>1 000,50 DA</c> (non-breaking space between thousands, comma for decimals).
/// Independent of the PC's regional settings so every screen and printout agrees.
/// </summary>
public static class DinarFormatter
{
    private static readonly NumberFormatInfo NumberStyle = new()
    {
        NumberGroupSeparator = "\u00A0",
        NumberDecimalSeparator = ",",
        NumberGroupSizes = new[] { 3 },
        NumberNegativePattern = 1, // -n
    };

    /// <summary>Formats an amount held in centimes, e.g. 100050 gives "1 000,50 DA".</summary>
    public static string Format(long minorUnits) => (minorUnits / 100m).ToString("N2", NumberStyle) + "\u00A0DA";
}
