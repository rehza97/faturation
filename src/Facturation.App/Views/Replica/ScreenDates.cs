using System;
using System.Globalization;

namespace Facturation.App.Views.Replica;

/// <summary>Writes dates the way the screens and documents show them.</summary>
internal static class ScreenDates
{
    /// <summary>A day, for example "25/12/2026".</summary>
    internal static string Day(DateTime date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>A day that may be missing.</summary>
    internal static string Day(DateTime? date) => date == null ? string.Empty : Day(date.Value);

    /// <summary>An hour, for example "14:05".</summary>
    internal static string Hour(DateTime date) => date.ToString("HH:mm", CultureInfo.InvariantCulture);
}
