using System;
using Facturation.App.Resources;

namespace Facturation.App.ViewModels;

/// <summary>
/// Keeps track of which page of a long list a screen is showing, and of which answer from the service is the newest
/// (a slow answer to an old search must never replace the answer to the latest one).
/// </summary>
public sealed class PageState
{
    /// <summary>How many rows a screen asks for at a time.</summary>
    public const int PageSize = 100;

    private int _version;

    /// <summary>The position of the first row of the page among all matching rows.</summary>
    public int Offset { get; private set; }

    /// <summary>How many rows match in all.</summary>
    public int Total { get; private set; }

    /// <summary>True when there is an earlier page.</summary>
    public bool HasPrevious => Offset > 0;

    /// <summary>True when there is a later page.</summary>
    public bool HasNext => Offset + PageSize < Total;

    /// <summary>Starts a new request and returns its number. Only the answer carrying the latest number may be used.</summary>
    public int Begin() => ++_version;

    /// <summary>True when <paramref name="version"/> is still the latest request.</summary>
    public bool IsCurrent(int version) => version == _version;

    /// <summary>Goes back to the first page (after the search words change).</summary>
    public void Reset() => Offset = 0;

    /// <summary>Moves to the next page if there is one.</summary>
    public void Next()
    {
        if (HasNext)
        {
            Offset += PageSize;
        }
    }

    /// <summary>Moves to the previous page if there is one.</summary>
    public void Previous()
    {
        Offset = Math.Max(0, Offset - PageSize);
    }

    /// <summary>Records what the service answered (its total may have changed since the last page).</summary>
    public void Received(int total, int offset)
    {
        Total = total;
        Offset = offset;
    }

    /// <summary>The text "1–100 sur 4 321", or the "nothing" text when no row matches.</summary>
    public string Describe(string emptyKey, string rangeKey) =>
        Total == 0 ? Texts.Get(emptyKey) : Texts.Format(rangeKey, Offset + 1, Math.Min(Offset + PageSize, Total), Total);
}
