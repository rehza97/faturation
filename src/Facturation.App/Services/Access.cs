using System;
using System.Collections.Generic;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;

namespace Facturation.App.Services;

/// <summary>
/// What the person signed in may do, so the screens can leave out what would be refused anyway. It protects nothing by itself: the service
/// checks every request again and does not send what the person may not see. A change of rights shows here at the next sign-in.
/// </summary>
internal static class Access
{
    /// <summary>The rights of the person signed in; every right before the first sign-in.</summary>
    internal static HashSet<string> Current { get; set; } = RightsCatalog.Of("Owner");

    /// <summary>True for a tax inspector, who sees everything and changes nothing.</summary>
    internal static bool IsReadOnly { get; set; }

    /// <summary>Why the licence allows no new sale, or null when it does.</summary>
    internal static string SaleRefusal { get; set; }

    /// <summary>True when the person has the right.</summary>
    internal static bool May(string right) => Current.Contains(right);

    /// <summary>True when the person may sell articles of this family.</summary>
    internal static bool MaySell(string family) => !May(RightsCatalog.RefusedFamily + family);

    /// <summary>What a session gives. The owner always has everything.</summary>
    internal static HashSet<string> Of(SignInInfo info) =>
        info.Role == "Owner" ? RightsCatalog.Of(info.Role) : new HashSet<string>(info.Rights, StringComparer.Ordinal);
}
