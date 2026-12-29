using System.Text;

namespace Facturation.App.Views.Replica;

/// <summary>
/// Tells a barcode scanner from a person. A scanner is a keyboard that types a whole code in a moment; nobody types four signs that fast.
/// Times are in milliseconds, those of the keys themselves, so a busy PC does not make slow typing look fast.
/// </summary>
internal sealed class ScanBurst
{
    /// <summary>The longest time between two signs of one scan, and how long to wait for one more.</summary>
    internal const int LongestGap = 60;

    private const int ShortestCode = 4;
    private readonly StringBuilder _signs = new();
    private int _last;

    /// <summary>What was typed quickly, one sign after the other.</summary>
    internal string Code => _signs.ToString().Trim();

    /// <summary>True when it can only come from a scanner.</summary>
    internal bool IsScan => Code.Length >= ShortestCode;

    /// <summary>Takes in one sign.</summary>
    /// <param name="sign">The sign typed.</param>
    /// <param name="time">When its key went down.</param>
    /// <returns>True when it may be the first of a scan.</returns>
    internal bool Add(string sign, int time)
    {
        var isFirst = _signs.Length == 0 || !Follows(time);
        if (isFirst)
        {
            _signs.Clear();
        }

        _signs.Append(sign);
        _last = time;
        return isFirst;
    }

    /// <summary>True when a key went down soon enough after the last sign to belong to it.</summary>
    internal bool Follows(int time) => unchecked(time - _last) <= LongestGap;

    /// <summary>Forgets what was typed.</summary>
    internal void Clear() => _signs.Clear();
}
