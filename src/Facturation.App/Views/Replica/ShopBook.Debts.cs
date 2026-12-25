using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.App.Views.Replica.Screens;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica;

/// <summary>Which payment pays which note, and the till of each person day by day.</summary>
internal static partial class ShopBook
{
    private static readonly Dictionary<string, PaymentShareRow> SharesById = new();
    private static readonly Dictionary<string, TillFloat> FloatsById = new();
    private static readonly Dictionary<string, TillClosing> ClosingsById = new();
    private static ILookup<string, PaymentShareRow> _sharesByDocument;
    private static ILookup<string, PaymentShareRow> _sharesByPayment;

    /// <summary>The money each till started with.</summary>
    internal static List<TillFloat> Floats { get; } = new();

    /// <summary>The closed tills. One that was opened again is not in the list.</summary>
    internal static List<TillClosing> Closings { get; } = new();

    /// <summary>The names that appear on what was recorded, and the person signed in.</summary>
    internal static IReadOnlyList<string> UserNames =>
        Money.Select(m => m.User).Concat(Documents.Select(d => d.User)).Concat(Floats.Select(f => f.User)).Append(User)
            .Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n, StringComparer.CurrentCulture).ToList();

    /// <summary>The notes a payment pays, with the part of each.</summary>
    internal static IReadOnlyDictionary<TradeDocument, decimal> NotesPaidBy(MoneyEntry payment) =>
        (_sharesByPayment ??= SharesById.Values.ToLookup(s => s.MoneyId ?? string.Empty))[payment.Id ?? string.Empty]
            .ToDictionary(s => DocumentsById[s.DocumentId], s => ShopUnits.FromCentimes(s.AmountMinor));

    /// <summary>What was paid on a note: at once, and by later payments made for it.</summary>
    internal static decimal PaidOn(TradeDocument document) => document.Id == null ? document.Paid : document.Paid + ShopUnits.FromCentimes(
        (_sharesByDocument ??= SharesById.Values.Where(s => Known(MoneyById, s.MoneyId) is { Cancelled: false }).ToLookup(s => s.DocumentId))[document.Id].Sum(s => s.AmountMinor));

    /// <summary>What is still to pay on a note, after the payments made for it and the goods brought back on the account.</summary>
    internal static decimal LeftOn(TradeDocument document) =>
        document.Cancelled ? 0m : Math.Max(0m, document.Gross - PaidOn(document) - ReturnsOf(document).Where(r => !r.Refunded).Sum(r => r.Gross));

    /// <summary>The money a person started the day with; zero when none was written down.</summary>
    internal static decimal FloatOf(string user, DateTime day) => Floats.Where(f => f.User == user && f.Day == day.Date).Sum(f => f.Amount);

    /// <summary>The cash a person took less the cash given on a day. The differences found when closing are left out.</summary>
    internal static decimal CashOf(string user, DateTime day) =>
        Money.Where(m => m.User == user && m.Date.Date == day.Date && m.Mode == MoneyLists.Modes[0] && m.Kind != MoneyKind.TillGap).Sum(m => m.Amount);

    /// <summary>The balance of an account at the end of a day.</summary>
    internal static decimal BalanceAt(ShopParty party, bool isClient, DateTime day) =>
        Statement(party, isClient).Skip(1).LastOrDefault(l => l.Date.Date <= day.Date)?.Balance ?? party.OpeningBalance;

    private static void Take(TillFloatRow row)
    {
        var isNew = !FloatsById.ContainsKey(row.Id);
        var opening = KnownOrNew(FloatsById, row.Id, () => new TillFloat { Id = row.Id });
        (opening.Day, opening.User, opening.Amount) = (ReadMoment(row.Date), row.UserName, ShopUnits.FromCentimes(row.AmountMinor));
        Show(Floats, opening, isNew, row.Active);
    }

    private static void Take(TillClosingRow row)
    {
        var isNew = !ClosingsById.ContainsKey(row.Id);
        var closing = KnownOrNew(ClosingsById, row.Id, () => new TillClosing { Id = row.Id });
        closing.Day = ReadMoment(row.Date);
        closing.User = row.UserName;
        closing.Float = ShopUnits.FromCentimes(row.FloatMinor);
        closing.Cash = ShopUnits.FromCentimes(row.CashMinor);
        closing.Counted = ShopUnits.FromCentimes(row.CountedMinor);
        closing.Remark = row.Remark;
        closing.ClosedBy = row.ClosedBy;
        closing.ClosedAt = ReadMoment(row.ClosedAt);
        Show(Closings, closing, isNew, !row.Cancelled);
    }
}
