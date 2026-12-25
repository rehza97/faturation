using System.Collections.Generic;
using System.Linq;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>
/// The bars of a Code 128 barcode (set B), which every shop scanner reads. The answer is a row of widths: bar, space, bar, space...
/// </summary>
internal static class Code128
{
    private const int StartB = 104;

    /// <summary>The six widths of each of the 106 signs, then the closing one with seven.</summary>
    private static readonly string[] Signs = (
        "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 223211 221132 221231 " +
        "213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 " +
        "112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 431111 " +
        "111224 111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 111242 121142 121241 114212 " +
        "124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 " +
        "211232 2331112").Split(' ');

    /// <summary>True when the text can be written: plain letters, digits and signs.</summary>
    internal static bool CanWrite(string text) => !string.IsNullOrEmpty(text) && text.All(c => c is >= ' ' and <= '~');

    /// <summary>The widths of the bars and spaces, in units of the narrowest bar.</summary>
    internal static IReadOnlyList<int> Widths(string text)
    {
        var signs = new List<int> { StartB };
        signs.AddRange(text.Select(c => c - ' '));
        signs.Add((StartB + text.Select((c, i) => (i + 1) * (c - ' ')).Sum()) % 103);
        signs.Add(Signs.Length - 1);
        return signs.SelectMany(s => Signs[s]).Select(w => w - '0').ToList();
    }
}
