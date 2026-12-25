using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>A photo taken for a return or a stock correction that is not recorded yet.</summary>
internal sealed class ProofPhoto
{
    /// <summary>Creates a photo.</summary>
    public ProofPhoto(ShopArticle article, byte[] jpeg)
    {
        Article = article;
        Jpeg = jpeg;
    }

    /// <summary>The article on it.</summary>
    public ShopArticle Article { get; }

    /// <summary>The picture.</summary>
    public byte[] Jpeg { get; }

    /// <summary>The identifier once it was sent; kept so that a second try does not send it again.</summary>
    public string Id { get; set; }
}

/// <summary>The photos taken for some articles, and which articles still need one.</summary>
internal sealed class PhotoBasket
{
    private readonly List<ProofPhoto> _photos = new();

    /// <summary>Creates an empty basket.</summary>
    public PhotoBasket(IEnumerable<ShopArticle> articles) => Articles = articles.Distinct().ToList();

    /// <summary>The articles to take photos of.</summary>
    public IReadOnlyList<ShopArticle> Articles { get; }

    /// <summary>The photos.</summary>
    public IReadOnlyList<ProofPhoto> Photos => _photos;

    /// <summary>How many articles have a photo.</summary>
    public int Covered => Articles.Count(a => Of(a).Any());

    /// <summary>The first article that must have a photo and has none, or null.</summary>
    public ShopArticle Missing => ShopSettings.IsOn(PhotoRules.Setting) ? Articles.FirstOrDefault(a => !Of(a).Any()) : null;

    /// <summary>The photos of one article.</summary>
    public IEnumerable<ProofPhoto> Of(ShopArticle article) => _photos.Where(p => p.Article == article);

    /// <summary>True when one more photo of the article fits.</summary>
    public bool HasRoom(ShopArticle article) => Of(article).Count() < PhotoRules.MostPerArticle;

    /// <summary>Adds a photo when there is room.</summary>
    public bool TryAdd(ShopArticle article, byte[] jpeg)
    {
        if (!HasRoom(article))
        {
            return false;
        }

        _photos.Add(new ProofPhoto(article, jpeg));
        return true;
    }

    /// <summary>Takes a photo out.</summary>
    public void Remove(ProofPhoto photo) => _photos.Remove(photo);
}
