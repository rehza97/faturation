using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Service.Security;

namespace Facturation.Service.Shop;

/// <summary>Clients and suppliers.</summary>
internal static class PartyCommands
{
    private const int MostAtOnce = 500;

    /// <summary>
    /// Adds clients or suppliers, or changes existing ones. Whoever may see the clients may write one down, but what is worth money (credit limit, credit
    /// code, opening balance) needs its own right, and so do the suppliers.
    /// </summary>
    internal static string Save(ShopWriter shop, SavePartiesPayload payload, PasswordHasher hasher)
    {
        ShopRefusal.Unless(payload.Items is { Count: > 0 and <= MostAtOnce } && (!payload.HasNewCreditCode || payload.Items.Count == 1), ShopErrors.InvalidField);
        foreach (var item in payload.Items)
        {
            SaveOne(shop, item);
        }

        if (payload.HasNewCreditCode)
        {
            shop.Need(RightsCatalog.ClientTerms);
            ShopRefusal.Unless(!payload.Items[0].IsSupplier, ShopErrors.InvalidField);
            shop.Ledger.SetCreditCode(shop.Unit, shop.ShopId, payload.Items[0].Id, string.IsNullOrEmpty(shop.Secret) ? null : hasher.Hash(shop.Secret));
        }

        shop.Log("PartySaved", payload.Items.Count == 1 ? payload.Items[0].Name : payload.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return payload.Items[0].Id;
    }

    /// <summary>Removes a client or supplier who has no balance and no operation.</summary>
    internal static string Remove(ShopWriter shop, RowPayload payload)
    {
        var party = shop.Party(payload.Id);
        shop.Need(party.IsSupplier ? RightsCatalog.Suppliers : RightsCatalog.ClientTerms);
        var uses = shop.Ledger.Number(
            shop.Unit,
            shop.ShopId,
            "SELECT EXISTS(SELECT 1 FROM trade_document WHERE shop_id=@shop AND party_id=@value) + EXISTS(SELECT 1 FROM money_entry WHERE shop_id=@shop AND party_id=@value)"
            + " + EXISTS(SELECT 1 FROM party WHERE shop_id=@shop AND partner_id=@value AND active=1)",
            party.Id);
        ShopRefusal.Unless(uses == 0 && party.BalanceMinor == 0, ShopErrors.InUse);
        party.Active = false;
        shop.Save(ShopTables.Parties, party);
        shop.Log("PartyRemoved", party.Name);
        return party.Id;
    }

    private static void SaveOne(ShopWriter shop, PartyRow item)
    {
        ShopRefusal.Unless(item != null, ShopErrors.InvalidField);
        var old = item.Id == null ? new PartyRow { IsSupplier = item.IsSupplier } : shop.Party(item.Id);
        ShopRefusal.Unless(old.IsSupplier == item.IsSupplier, ShopErrors.InvalidField);
        CheckFields(item);
        CheckUnique(shop, item);
        CheckPartner(shop, item);
        shop.Need(item.IsSupplier ? RightsCatalog.Suppliers : RightsCatalog.Clients);
        if (!item.IsSupplier && (item.CreditLimitMinor != old.CreditLimitMinor || item.OpeningBalanceMinor != old.OpeningBalanceMinor))
        {
            shop.Need(RightsCatalog.ClientTerms);
        }

        item.Active = true;
        item.BalanceMinor = old.BalanceMinor;
        item.DueDate = old.DueDate;
        item.RegisteredOn = item.Id == null ? shop.Now : old.RegisteredOn;
        if (item.Id == null)
        {
            shop.Add(ShopTables.Parties, item);
        }

        // The balance of today follows a corrected opening balance.
        shop.MoveBalance(item, item.OpeningBalanceMinor - old.OpeningBalanceMinor, "Opening");
    }

    private static void CheckFields(PartyRow item)
    {
        item.Name = ShopWriter.Clean(item.Name);
        item.Code = ShopWriter.Clean(item.Code, 64);
        item.Activity = ShopWriter.Clean(item.Activity);
        item.Category = ShopWriter.Clean(item.Category);
        item.Address = ShopWriter.Clean(item.Address, 400);
        item.City = ShopWriter.Clean(item.City);
        item.Phone = ShopWriter.Clean(item.Phone, 64);
        item.Mobile = ShopWriter.Clean(item.Mobile, 64);
        item.Email = ShopWriter.Clean(item.Email);
        item.Fax = ShopWriter.Clean(item.Fax, 64);
        item.Bank = ShopWriter.Clean(item.Bank);
        item.Swift = ShopWriter.Clean(item.Swift, 64);
        item.TradeRegister = ShopWriter.Clean(item.TradeRegister, 64);
        item.TaxNumber = ShopWriter.Clean(item.TaxNumber, 64);
        item.TaxArticle = ShopWriter.Clean(item.TaxArticle, 64);
        item.StatisticsNumber = ShopWriter.Clean(item.StatisticsNumber, 64);
        ShopWriter.Amount(item.CreditLimitMinor);
        ShopWriter.Amount(System.Math.Abs(System.Math.Max(item.OpeningBalanceMinor, -long.MaxValue)));
        ShopRefusal.Unless(item.Name.Length > 0 && item.Code.Length > 0, ShopErrors.InvalidField);
    }

    private static void CheckUnique(ShopWriter shop, PartyRow item)
    {
        var same = shop.Where(ShopTables.Parties, "is_supplier=@p0 AND active=1 AND (lower(name)=lower(@p1) OR lower(code)=lower(@p2))", item.IsSupplier, item.Name, item.Code);
        ShopRefusal.Unless(same.All(p => p.Id == item.Id), ShopErrors.Taken);
    }

    private static void CheckPartner(ShopWriter shop, PartyRow item)
    {
        if (item.PartnerId != null)
        {
            ShopRefusal.Unless(!item.IsSupplier && shop.Party(item.PartnerId).IsSupplier, ShopErrors.InvalidField);
        }
    }
}
