using System;
using System.Collections.Generic;
using System.Text.Json;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;
using Facturation.Core.Commands;
using Facturation.Core.Domain.Licensing;
using Facturation.Platform.Ipc;
using Facturation.Service.Handlers;

namespace Facturation.Service.Licensing;

/// <summary>
/// Says which commands a licence that ran out refuses (ADR 0006). Reading, printing, exporting, backing up and activating are not commands,
/// so no licence can ever block them.
/// </summary>
public static class LicenceGate
{
    private const string Sale = "Sale";

    private static readonly HashSet<string> AlwaysSelling = new(StringComparer.Ordinal) { IssueInvoiceHandler.CommandName, "MakeInvoice" };

    /// <summary>Closing the till ends the day; changing one's own password is asked at the sign-in and must never lock somebody out.</summary>
    private static readonly HashSet<string> NeverBlocked = new(StringComparer.Ordinal) { "CloseTill", ChangePasswordHandler.CommandName };

    /// <summary>The error code of the refusal, or null when the command may run.</summary>
    public static string Refusal(LicenceBlock block, CommandRequest request) => block switch
    {
        LicenceBlock.Selling when IsSelling(request) => LicenceErrors.BlocksSelling,
        LicenceBlock.Writing when !NeverBlocked.Contains(request.Name) => LicenceErrors.BlocksWriting,
        _ => null,
    };

    private static bool IsSelling(CommandRequest request) => AlwaysSelling.Contains(request.Name) || (request.Name == "RecordDocument" && KindOf(request.Payload) == Sale);

    private static string KindOf(string payload)
    {
        try
        {
            return WireJson.Read<RecordDocumentPayload>(payload)?.Document?.Kind;
        }
        catch (JsonException)
        {
            return null; // the command itself refuses it
        }
    }
}
