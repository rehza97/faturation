using System;
using System.Windows;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Lists;

/// <summary>The periods offered on the lists.</summary>
internal enum PeriodKind
{
    /// <summary>Today.</summary>
    Day,

    /// <summary>This month.</summary>
    Month,

    /// <summary>This year.</summary>
    Year,

    /// <summary>Everything.</summary>
    All,

    /// <summary>From one day to another.</summary>
    Range,
}

/// <summary>A chosen period: which days it holds and how it is written next to the title.</summary>
internal sealed class ScreenPeriod
{
    private readonly DateTime _from;
    private readonly DateTime _to;

    /// <summary>Creates a period.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="today">The day it is counted from.</param>
    /// <param name="from">The first day of a free period.</param>
    /// <param name="to">The last day of a free period.</param>
    public ScreenPeriod(PeriodKind kind, DateTime today, DateTime from = default, DateTime to = default)
    {
        Kind = kind;
        var day = today.Date;
        (_from, _to) = kind switch
        {
            PeriodKind.Day => (day, day),
            PeriodKind.Month => (new DateTime(day.Year, day.Month, 1), new DateTime(day.Year, day.Month, 1).AddMonths(1).AddDays(-1)),
            PeriodKind.Year => (new DateTime(day.Year, 1, 1), new DateTime(day.Year, 12, 31)),
            PeriodKind.All => (DateTime.MinValue, DateTime.MaxValue.Date),
            _ => from <= to ? (from.Date, to.Date) : (to.Date, from.Date),
        };
    }

    /// <summary>The kind.</summary>
    public PeriodKind Kind { get; }

    /// <summary>The last day.</summary>
    public DateTime LastDay => _to;

    /// <summary>The words shown next to the title.</summary>
    public string Text => Kind switch
    {
        PeriodKind.Day => Texts.Get("Label.DuJour"),
        PeriodKind.Month => Texts.Get("Label.DuMois"),
        PeriodKind.Year => Texts.Get("Label.DeLAnnee"),
        PeriodKind.All => Texts.Get("Label.PeriodeTotale"),
        _ => Texts.Format("Label.DuP0AuP1", ScreenDates.Day(_from), ScreenDates.Day(_to)),
    };

    /// <summary>True when the moment falls in the period; the first and last day count.</summary>
    public bool Contains(DateTime moment) => moment.Date >= _from && moment.Date <= _to;

    /// <summary>Asks for another period; gives null when the person cancels.</summary>
    public static ScreenPeriod Ask(Window owner, ScreenPeriod now)
    {
        var today = DateTime.Today;
        var values = FormDialog.Ask(
            owner,
            Texts.Get("Label.Periode"),
            new[]
            {
                FormField.Radio("Kind", Texts.Get("Label.Afficher"), Texts.Get("Label.DuJourDuMoisDeLAnneePeriodeTotaleDuAu"), (int)now.Kind).Wide(),
                FormField.Date("From", Texts.Get("Label.Du"), now.Kind == PeriodKind.Range ? now._from : today),
                FormField.Date("To", Texts.Get("Label.Au"), now.Kind == PeriodKind.Range ? now._to : today),
            },
            2,
            520,
            300);
        return values == null ? null : new ScreenPeriod((PeriodKind)values.Option("Kind"), today, values.Date("From"), values.Date("To"));
    }
}
