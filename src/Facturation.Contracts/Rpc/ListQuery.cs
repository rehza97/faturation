namespace Facturation.Contracts.Rpc;

/// <summary>
/// What a screen asks when it lists products or customers: one page of the matching rows, in name order. The service does the searching,
/// so a shop with a hundred thousand products never sends them all (one message may not exceed 1 MB).
/// </summary>
public sealed class ListQuery
{
    /// <summary>The page size used when none is asked.</summary>
    public const int DefaultLimit = 100;

    /// <summary>The largest page the service will send, whatever is asked.</summary>
    public const int MaxLimit = 200;

    /// <summary>The longest search text accepted.</summary>
    public const int MaxSearchLength = 100;

    /// <summary>Words to look for (name, code, barcode or phone), ignoring letter case and accents. Empty or null for everything.</summary>
    public string Search { get; set; }

    /// <summary>How many matching rows to skip (the start of the page). Not negative.</summary>
    public int Offset { get; set; }

    /// <summary>How many rows to send at most; 0 means <see cref="DefaultLimit"/>; larger than <see cref="MaxLimit"/> is cut to it.</summary>
    public int Limit { get; set; }

    /// <summary>When set, the answer is only that one row (or none), ignoring the other fields. Used to refresh the selected row after a change.</summary>
    public string Id { get; set; }
}
