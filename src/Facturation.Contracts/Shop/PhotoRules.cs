using System;
using System.Linq;

namespace Facturation.Contracts.Shop;

/// <summary>What the screens and the service must agree on about photos of returned and damaged goods.</summary>
public static class PhotoRules
{
    /// <summary>The setting that makes the photos compulsory.</summary>
    public const string Setting = "ProofPhotos";

    /// <summary>The largest picture accepted, in bytes. As text in a message it stays under the message limit.</summary>
    public const int LargestPhoto = 450 * 1024;

    /// <summary>The most photos of one article on one return or count.</summary>
    public const int MostPerArticle = 6;

    /// <summary>The reasons, as they are saved, that say goods were damaged.</summary>
    private static readonly string[] Damaged = { "Casse", "Abîmé", "Périmé" };

    /// <summary>True when a stock correction for this reason needs a photo.</summary>
    public static bool IsDamage(string reason) => reason != null && Damaged.Contains(reason.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the bytes start as a JPEG picture does.</summary>
    public static bool LooksLikeJpeg(byte[] bytes) => bytes is { Length: > 3 } && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
}
