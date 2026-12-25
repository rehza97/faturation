using System;
using System.Globalization;
using Facturation.App.Resources;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>Puts the licence into words. The service decides everything; this only says it.</summary>
internal static class LicenceTexts
{
    /// <summary>The full sentence for the licence screen.</summary>
    internal static string State(LicenceInfo info) => info.Phase == "SwitchedOff"
        ? ErrorTexts.For(info.RefusalCode)
        : info.DaysLeft is { } days ? Texts.Format("Licence.State." + info.Phase, days) : Texts.Get("Licence.State." + info.Phase);

    /// <summary>The short note of the bottom bar, or empty. A licence in order says nothing; the first days only concern the owner.</summary>
    internal static string Note(LicenceInfo info, bool isOwner) => info.Phase switch
    {
        "Active" => string.Empty,
        "Trial" or "EndingSoon" when !isOwner => string.Empty,
        _ => info.DaysLeft is { } days ? Texts.Format("Licence.Note." + info.Phase, days) : Texts.Get("Licence.Note." + info.Phase),
    };

    /// <summary>Why no new sale can be opened, or null when one can.</summary>
    internal static string SaleRefusal(LicenceInfo info) => info.Block switch
    {
        "Selling" => ErrorTexts.For(LicenceErrors.BlocksSelling),
        "Writing" => ErrorTexts.For(LicenceErrors.BlocksWriting),
        _ => null,
    };

    /// <summary>A moment written by the service as a day, or a dash.</summary>
    internal static string Day(string moment) =>
        DateTime.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "-";
}
