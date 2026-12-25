using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Shop;

namespace Facturation.Service.Shop;

/// <summary>Which later payment pays which note (ADR 0021).</summary>
internal static class PaymentShares
{
    /// <summary>Checks the parts of a payment: notes of this client or purchases from this supplier, never more than what is left on each, and in sum the payment.</summary>
    internal static void Check(ShopWriter shop, PartyRow party, IReadOnlyCollection<PaymentShareRow> shares, long amountMinor)
    {
        if (shares.Count == 0)
        {
            return;
        }

        ShopRefusal.Unless(shares.All(s => s is { AmountMinor: > 0 }) && shares.Select(s => s.DocumentId).Distinct().Count() == shares.Count, ShopErrors.InvalidField);
        ShopRefusal.Unless(shares.Sum(s => (decimal)s.AmountMinor) == amountMinor, ShopErrors.AmountsDiffer);
        foreach (var share in shares)
        {
            var document = shop.Document(share.DocumentId);
            ShopRefusal.Unless(document.Kind == (party.IsSupplier ? "Purchase" : "Sale") && document.PartyId == party.Id, ShopErrors.InvalidField);
            ShopRefusal.Unless(!document.Cancelled, ShopErrors.AlreadyDone);
            ShopRefusal.Unless(share.AmountMinor <= LeftOn(shop, document), ShopErrors.MoreThanLeft);
        }
    }

    /// <summary>Saves the parts of a payment.</summary>
    internal static void Store(ShopWriter shop, string moneyId, IEnumerable<PaymentShareRow> shares)
    {
        foreach (var share in shares)
        {
            share.MoneyId = moneyId;
            shop.Add(ShopTables.Shares, share);
        }
    }

    /// <summary>What is still to pay on a note: its total, less what was paid at once, paid later for this note, and brought back on the account.</summary>
    private static long LeftOn(ShopWriter shop, DocumentRow document)
    {
        var paidLater = shop.Where(ShopTables.Shares, "document_id=@p0", document.Id).Where(s => !shop.Get(ShopTables.Money, s.MoneyId).Cancelled).Sum(s => s.AmountMinor);
        var broughtBack = DocumentCommands.ReturnsOf(shop, document).Where(r => !r.Refunded).Sum(r => DocumentCommands.Gross(shop.WithLines(r)));
        return DocumentCommands.Gross(document) - document.PaidMinor - paidLater - broughtBack;
    }
}
