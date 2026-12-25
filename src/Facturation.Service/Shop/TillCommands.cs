using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Contracts.Shop;
using Facturation.Data.Repositories;

namespace Facturation.Service.Shop;

/// <summary>The till of one person on one day: the money it starts with, and the count that closes it (ADR 0021).</summary>
internal static class TillCommands
{
    /// <summary>The kind of money that brings the books in line with the count.</summary>
    internal const string Gap = "TillGap";

    /// <summary>Writes down the opening money of a person for a day, or changes it.</summary>
    internal static string SaveFloat(ShopWriter shop, TillFloatRow opening)
    {
        opening.Date = DayOf(opening.Date);
        opening.UserName = PersonOf(shop, opening.UserName);
        opening.Active = true;
        ShopRefusal.Unless(ShopWriter.Amount(opening.AmountMinor) > 0, ShopErrors.InvalidField);
        ShopRefusal.Unless(FloatsOf(shop, opening.Date, opening.UserName).All(f => f.Id == opening.Id), ShopErrors.Taken);
        CheckOpen(shop, opening.Date, opening.UserName);
        if (opening.Id == null)
        {
            shop.Add(ShopTables.Floats, opening);
        }
        else
        {
            var old = shop.Get(ShopTables.Floats, opening.Id);
            ShopRefusal.Unless(old.Active, ShopErrors.NotFound);
            CheckOpen(shop, old.Date, old.UserName);
            shop.Save(ShopTables.Floats, opening);
        }

        shop.Log("TillFloat", opening.UserName);
        return opening.Id;
    }

    /// <summary>Removes the opening money of a till that is not closed.</summary>
    internal static string RemoveFloat(ShopWriter shop, RowPayload payload)
    {
        var opening = shop.Get(ShopTables.Floats, payload.Id);
        ShopRefusal.Unless(opening.Active, ShopErrors.NotFound);
        CheckOpen(shop, opening.Date, opening.UserName);
        opening.Active = false;
        shop.Save(ShopTables.Floats, opening);
        shop.Log("TillFloatRemoved", opening.UserName);
        return opening.Id;
    }

    /// <summary>
    /// Closes a till: keeps what should be there and what was counted, and writes the difference as money lost or found.
    /// A cashier closes only the own till.
    /// </summary>
    internal static string Close(ShopWriter shop, TillClosingRow closing)
    {
        closing.Date = DayOf(closing.Date);
        closing.UserName = PersonOf(shop, closing.UserName);
        if (closing.UserName != shop.UserName)
        {
            shop.Need(RightsCatalog.ManageTill);
        }

        CheckOpen(shop, closing.Date, closing.UserName);
        ShopWriter.Amount(closing.CountedMinor);

        // What the person saw while counting must still be true: a sale may have been made meanwhile on another screen.
        ShopRefusal.Unless(
            closing.FloatMinor == FloatsOf(shop, closing.Date, closing.UserName).Sum(f => f.AmountMinor) && closing.CashMinor == CashOf(shop, closing.Date, closing.UserName),
            ShopErrors.AmountsDiffer);
        closing.Remark = ShopWriter.Clean(closing.Remark, 1000);
        closing.ClosedBy = shop.UserName;
        closing.ClosedAt = shop.Now;
        closing.Cancelled = false;
        shop.Add(ShopTables.Closings, closing);
        var gap = closing.CountedMinor - closing.FloatMinor - closing.CashMinor;
        shop.AddMoney(new MoneyRow { Kind = Gap, Date = closing.Date + "T23:59:59.000", Name = closing.UserName, AmountMinor = gap, Remark = closing.Remark, ClosingId = closing.Id }, null, string.Empty);
        shop.Log("TillClosed", closing.UserName);
        return closing.Id;
    }

    /// <summary>Opens a closed till again: the difference is taken back.</summary>
    internal static string CancelClosing(ShopWriter shop, RowPayload payload)
    {
        var closing = shop.Get(ShopTables.Closings, payload.Id);
        ShopRefusal.Unless(!closing.Cancelled, ShopErrors.AlreadyDone);
        closing.Cancelled = true;
        shop.Save(ShopTables.Closings, closing);
        shop.CancelMoney(shop.Where(ShopTables.Money, "date>=@p0 AND date<@p1 AND closing_id=@p2", closing.Date, After(closing.Date), closing.Id));
        shop.Log("TillClosingCancelled", closing.UserName);
        return closing.Id;
    }

    /// <summary>The cash a person took and gave on a day, without the differences found when closing.</summary>
    private static long CashOf(ShopWriter shop, string day, string userName) =>
        shop.Where(ShopTables.Money, "date>=@p0 AND date<@p1 AND user_name=@p2 AND mode=0 AND cancelled=0 AND kind<>@p3", day, After(day), userName, Gap).Sum(m => m.AmountMinor);

    private static List<TillFloatRow> FloatsOf(ShopWriter shop, string day, string userName) =>
        shop.Where(ShopTables.Floats, "date=@p0 AND user_name=@p1 AND active=1", day, userName);

    private static void CheckOpen(ShopWriter shop, string day, string userName) =>
        ShopRefusal.Unless(shop.Where(ShopTables.Closings, "date=@p0 AND user_name=@p1 AND cancelled=0", day, userName).Count == 0, ShopErrors.TillClosed);

    /// <summary>A day as "2026-12-25". A moment of that day starts with it, so days and moments compare as texts.</summary>
    private static string DayOf(string text) => ShopWriter.ReadMoment(text).Substring(0, 10);

    private static string After(string day) => DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The name of someone who works in this shop, or a refusal.</summary>
    private static string PersonOf(ShopWriter shop, string userName)
    {
        var user = new UserRepository().FindByUsername(shop.Unit, ShopWriter.Clean(userName));
        ShopRefusal.Unless(user != null, ShopErrors.NotFound);
        return user.Username;
    }
}
