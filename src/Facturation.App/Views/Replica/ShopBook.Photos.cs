using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica;

/// <summary>The photos kept with returns and stock corrections. The pictures stay in the service until someone looks at them.</summary>
internal static partial class ShopBook
{
    private static readonly Dictionary<string, PhotoRow> PhotosById = new();
    private static ILookup<string, PhotoRow> _photosByOwner;

    /// <summary>The photos of a return or of a stock correction, by its identifier.</summary>
    internal static IReadOnlyList<PhotoRow> PhotosOf(string ownerId) =>
        (_photosByOwner ??= PhotosById.Values.Where(p => (p.DocumentId ?? p.CountId) != null).OrderBy(p => p.Date, StringComparer.Ordinal).ToLookup(p => p.DocumentId ?? p.CountId))[ownerId].ToList();

    /// <summary>The words under a photo: the article, when and by whom.</summary>
    internal static string CaptionOf(PhotoRow photo)
    {
        var date = ReadMoment(photo.Date);
        return ArticlesById[photo.ArticleId].Name + "\n" + ScreenDates.Day(date) + "  " + ScreenDates.Hour(date) + "  " + photo.UserName;
    }
}
