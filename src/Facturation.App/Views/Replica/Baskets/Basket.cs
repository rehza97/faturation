using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.App.Resources;
using Facturation.App.Services;

namespace Facturation.App.Views.Replica.Baskets;

/// <summary>One of the baskets of the sale screen: a client being served, and what they buy.</summary>
internal sealed class Basket
{
    private const string MomentFormat = "yyyy-MM-ddTHH:mm:ss.fff";

    /// <summary>The lines.</summary>
    internal List<SaleLine> Lines { get; } = new();

    /// <summary>The client.</summary>
    internal ShopParty Client { get; set; } = ShopParty.Anonymous;

    /// <summary>The discount on the whole sale.</summary>
    internal decimal Discount { get; set; }

    /// <summary>The moment of the sale once its confirmation was started, otherwise null.</summary>
    internal DateTime? SaleMoment { get; set; }

    /// <summary>The basket as it is written on the disk.</summary>
    internal SavedBasket ToSaved() => new()
    {
        ClientId = Client.Id,
        Discount = Discount,
        SaleMoment = SaleMoment?.ToString(MomentFormat, CultureInfo.InvariantCulture),
        Lines = Lines.Select(l => new SavedLine { ArticleId = l.Article.Id, Quantity = l.Quantity, Price = l.UnitPrice, ListPrice = l.Article.NetPrice, Delivered = l.Delivered }).ToList(),
    };

    /// <summary>
    /// Fills an empty basket again from the disk. A sale that was saved just before the program stopped is not offered a second time. An article
    /// that can no longer be sold is left out, and a price nobody typed follows the price list of today.
    /// </summary>
    /// <param name="saved">What was written.</param>
    /// <returns>What the cashier must know, one sentence each.</returns>
    internal IReadOnlyList<string> Restore(SavedBasket saved)
    {
        if (saved.SaleMoment != null && ShopBook.Of(TradeKind.Sale).FirstOrDefault(d => d.User == ShopBook.User && d.Date.ToString(MomentFormat, CultureInfo.InvariantCulture) == saved.SaleMoment) is { } done)
        {
            return new[] { Texts.Format("Basket.AlreadySold", done.Number) };
        }

        var notes = new List<string>();
        Client = ShopParty.Clients.FirstOrDefault(c => c.Id == saved.ClientId) ?? ShopParty.Anonymous;
        Discount = Access.May(Contracts.Security.RightsCatalog.Discount) ? saved.Discount : 0m;
        foreach (var line in saved.Lines)
        {
            var article = ShopArticle.All.FirstOrDefault(a => a.Id == line.ArticleId);
            if (article == null || !Access.MaySell(article.Family))
            {
                notes.Add(article == null ? Texts.Get("Basket.ArticleGone") : Texts.Format("Basket.ArticleRefused", article.Name));
                continue;
            }

            var followsList = line.Price == line.ListPrice;
            if (followsList && article.NetPrice != line.Price)
            {
                notes.Add(Texts.Format("Basket.PriceChanged", article.Name, ScreenAmounts.WithSymbol(line.Price), ScreenAmounts.WithSymbol(article.NetPrice)));
            }

            Lines.Add(new SaleLine(article, false) { Quantity = line.Quantity, UnitPrice = followsList ? article.NetPrice : line.Price, Delivered = line.Delivered });
        }

        return notes;
    }
}
