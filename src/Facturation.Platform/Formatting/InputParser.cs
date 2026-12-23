using System.Globalization;
using System.Text;

namespace Facturation.Platform.Formatting;

/// <summary>
/// Turns what a person types ("1 250,50", "2,5", "19") into the whole numbers the service stores, and back into text for the screen.
/// Both a comma and a dot are accepted as the decimal mark; spaces (including non-breaking ones) are ignored, so "1 250,50" works.
/// There is never a floating-point number: the text is read digit by digit, so nothing is rounded and nothing can overflow silently.
/// </summary>
public static class InputParser
{
    /// <summary>Money has 2 decimals (centimes).</summary>
    public const int MoneyDecimals = 2;

    /// <summary>Quantities have 3 decimals.</summary>
    public const int QuantityDecimals = 3;

    /// <summary>A percentage has 2 decimals (19,25 % is 1925).</summary>
    public const int PercentDecimals = 2;

    private const int MaxDigits = 15;

    /// <summary>Reads an amount in dinars, for example "1 250,50" gives 125050 centimes. Not negative.</summary>
    public static bool TryParseMoney(string text, out long minor) => TryParseScaled(text, MoneyDecimals, false, out minor);

    /// <summary>Reads a quantity, for example "2,5" gives 2500. A leading minus is allowed only when <paramref name="allowNegative"/> is true.</summary>
    public static bool TryParseQuantity(string text, bool allowNegative, out long scaled) => TryParseScaled(text, QuantityDecimals, allowNegative, out scaled);

    /// <summary>Reads a percentage, for example "19" gives 1900. Not negative.</summary>
    public static bool TryParsePercent(string text, out long scaled) => TryParseScaled(text, PercentDecimals, false, out scaled);

    /// <summary>
    /// Reads a decimal number with at most <paramref name="decimals"/> digits after the mark and returns it times 10 to the power <paramref name="decimals"/>.
    /// Returns false (and 0) for anything else: letters, two marks, too many decimals, an empty text, a number with more than 15 digits.
    /// </summary>
    public static bool TryParseScaled(string text, int decimals, bool allowNegative, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var cleaned = new StringBuilder();
        foreach (var c in text)
        {
            if (c != ' ' && c != '\u00A0' && c != '\u202F')
            {
                cleaned.Append(c);
            }
        }

        var s = cleaned.ToString();
        var negative = false;
        if (s.Length > 0 && (s[0] == '-' || s[0] == '\u2212'))
        {
            if (!allowNegative)
            {
                return false;
            }

            negative = true;
            s = s.Substring(1);
        }

        var whole = new StringBuilder();
        var fraction = new StringBuilder();
        var sawMark = false;
        foreach (var c in s)
        {
            if (c == ',' || c == '.')
            {
                if (sawMark)
                {
                    return false;
                }

                sawMark = true;
            }
            else if (c >= '0' && c <= '9')
            {
                (sawMark ? fraction : whole).Append(c);
            }
            else
            {
                return false;
            }
        }

        if ((whole.Length == 0 && fraction.Length == 0) || fraction.Length > decimals || whole.Length + decimals > MaxDigits)
        {
            return false;
        }

        var digits = whole.ToString() + fraction.ToString().PadRight(decimals, '0');
        var number = long.Parse(digits, CultureInfo.InvariantCulture); // at most 15 digits: cannot overflow
        value = negative ? -number : number;
        return true;
    }

    /// <summary>Shows a scaled number with exactly <paramref name="decimals"/> decimals and a comma, for example 125050 gives "1250,50" (no grouping, so it can be edited and re-read).</summary>
    public static string FormatPlain(long scaled, int decimals)
    {
        var negative = scaled < 0;
        var digits = (negative ? -(decimal)scaled : scaled).ToString("0", CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
        var text = digits.Substring(0, digits.Length - decimals) + (decimals > 0 ? "," + digits.Substring(digits.Length - decimals) : string.Empty);
        return negative ? "-" + text : text;
    }

    /// <summary>Shows a quantity without useless zeros: 2500 gives "2,5", 10000 gives "10", -125 gives "-0,125".</summary>
    public static string FormatQuantity(long scaled)
    {
        var text = FormatPlain(scaled, QuantityDecimals).TrimEnd('0');
        return text.EndsWith(",") ? text.Substring(0, text.Length - 1) : text;
    }

    /// <summary>Shows a tax rate without useless zeros: 1900 gives "19", 550 gives "5,5".</summary>
    public static string FormatPercent(long scaled)
    {
        var text = FormatPlain(scaled, PercentDecimals).TrimEnd('0');
        return text.EndsWith(",") ? text.Substring(0, text.Length - 1) : text;
    }
}
