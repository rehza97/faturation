using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;
using Facturation.Data.Repositories;

namespace Facturation.Service.Shop;

/// <summary>
/// Photos of returned and damaged goods (ADR 0023). A photo is sent first, on its own, because one message cannot hold many pictures. It waits
/// until the return or the count that names it is recorded, and becomes part of it in the same transaction.
/// </summary>
internal static class PhotoCommands
{
    private static readonly ProofPhotoRepository Contents = new();

    /// <summary>Takes in one photo of an article. Photos that nothing used for two days are cleared on the way.</summary>
    internal static string Add(ShopWriter shop, AddPhotoPayload payload)
    {
        var article = shop.Get(ShopTables.Articles, payload.ArticleId);
        var picture = Read(payload.Jpeg);
        Contents.RemoveUnused(shop.Unit, shop.ShopId, shop.DaysAgo(2));
        var photo = shop.Add(ShopTables.Photos, new PhotoRow { ArticleId = article.Id, Date = shop.Now, UserName = shop.UserName });
        Contents.Put(shop.Unit, photo.Id, picture);
        return photo.Id;
    }

    /// <summary>Joins the photos to a recorded return. Every article on it needs one when the settings say so.</summary>
    internal static void JoinReturn(ShopWriter shop, DocumentRow back, List<string> photoIds)
    {
        var photos = Waiting(shop, photoIds);
        var articles = back.Lines.Select(l => l.ArticleId).Distinct().ToList();
        Check(shop, photos, articles, articles);
        foreach (var photo in photos)
        {
            photo.DocumentId = back.Id;
            shop.Save(ShopTables.Photos, photo);
        }
    }

    /// <summary>Joins the photos to recorded stock corrections. An article that was damaged needs one when the settings say so.</summary>
    internal static void JoinCounts(ShopWriter shop, List<CountRow> counts, List<string> photoIds)
    {
        var photos = Waiting(shop, photoIds);
        Check(shop, photos, counts.Select(c => c.ArticleId).ToList(), counts.Where(c => c.AfterScaled < c.BeforeScaled && PhotoRules.IsDamage(c.Reason)).Select(c => c.ArticleId));
        foreach (var photo in photos)
        {
            photo.CountId = counts.First(c => c.ArticleId == photo.ArticleId).Id;
            shop.Save(ShopTables.Photos, photo);
        }
    }

    private static void Check(ShopWriter shop, List<PhotoRow> photos, List<string> articles, IEnumerable<string> needed)
    {
        var byArticle = photos.ToLookup(p => p.ArticleId);
        ShopRefusal.Unless(byArticle.All(g => articles.Contains(g.Key) && g.Count() <= PhotoRules.MostPerArticle), ShopErrors.InvalidField);
        ShopRefusal.Unless(!shop.IsOn(PhotoRules.Setting) || needed.All(byArticle.Contains), ShopErrors.PhotoNeeded);
    }

    private static List<PhotoRow> Waiting(ShopWriter shop, List<string> ids)
    {
        var photos = (ids ?? new List<string>()).Distinct().Select(id => shop.Get(ShopTables.Photos, id)).ToList();
        ShopRefusal.Unless(photos.TrueForAll(p => p.DocumentId == null && p.CountId == null), ShopErrors.AlreadyDone);
        return photos;
    }

    private static byte[] Read(string text)
    {
        try
        {
            var picture = Convert.FromBase64String(text ?? string.Empty);
            ShopRefusal.Unless(picture.Length <= PhotoRules.LargestPhoto && PhotoRules.LooksLikeJpeg(picture), ShopErrors.InvalidField);
            return picture;
        }
        catch (FormatException)
        {
            throw new ShopRefusal(ShopErrors.InvalidField);
        }
    }
}
