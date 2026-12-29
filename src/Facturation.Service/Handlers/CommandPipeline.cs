using System;
using System.Collections.Generic;
using System.Linq;
using Facturation.Core.Commands;
using Facturation.Core.Security;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;
using Facturation.Service.Security;

namespace Facturation.Service.Handlers;

/// <summary>
/// The one gate every change to shop data passes through. For each request it checks the right to do it, makes retries safe,
/// runs the handler inside ONE transaction, and saves the change, the audit line and the receipt together or not at all.
/// See docs/adr/0011-command-pipeline.md and blueprint section 7 (tests E16 E18 E19 E29 E42 E122 E03).
/// </summary>
public sealed class CommandPipeline
{
    private readonly ShopDatabase _database;
    private readonly CommandPermissions _permissions;
    private readonly Dictionary<string, ICommandHandler> _handlers;
    private readonly IClock _clock;
    private readonly ErrorReporter _reporter;
    private readonly Func<CommandRequest, string> _licence;
    private readonly CommandReceiptRepository _receipts = new();
    private readonly AuditRepository _audit = new();

    // The service is the single writer: one command at a time, so a double click or a retry can never run beside the original (E29).
    private readonly object _writerLock = new();

    /// <summary>
    /// Creates the pipeline. Two handlers for the same command name is a programming mistake and throws. <paramref name="licence"/> gives the
    /// error code when the licence refuses a command, or null; without it no licence is asked.
    /// </summary>
    public CommandPipeline(ShopDatabase database, CommandPermissions permissions, IEnumerable<ICommandHandler> handlers, IClock clock, ErrorReporter reporter, Func<CommandRequest, string> licence = null)
    {
        _database = database;
        _permissions = permissions;
        _clock = clock;
        _reporter = reporter;
        _licence = licence ?? (_ => null);
        _handlers = handlers.ToDictionary(handler => handler.Name, StringComparer.Ordinal);
    }

    /// <summary>The names of every command.</summary>
    internal IReadOnlyCollection<string> CommandNames => _handlers.Keys.ToList();

    /// <summary>Runs one command and returns its outcome. Never throws for a refusal or for a failure inside a handler.</summary>
    public CommandOutcome Execute(CommandRequest request)
    {
        // Unknown commands and missing rights are refused before anything else runs (fail closed, tests E03 E117).
        if (!_handlers.TryGetValue(request.Name, out var handler))
        {
            return Refuse(request, CommandErrors.UnknownCommand);
        }

        if (!_permissions.IsAllowed(request.Actor.Role, request.Name, right => request.Actor.May(right)))
        {
            return Refuse(request, CommandErrors.PermissionDenied);
        }

        lock (_writerLock)
        {
            CommandOutcome outcome;
            try
            {
                outcome = RunInOneTransaction(handler, request);
            }
            catch (Exception ex)
            {
                // Broken infrastructure: the transaction was rolled back, so nothing was saved. Report it, tell the caller.
                _reporter.Report(ex, "command", new Dictionary<string, string> { ["command"] = request.Name });
                outcome = CommandOutcome.Refused(CommandErrors.InternalError);
            }

            // The transaction is finished here, so this separate write cannot collide with it.
            return outcome.Succeeded ? outcome : Refuse(request, outcome.ErrorCode);
        }
    }

    private CommandOutcome RunInOneTransaction(ICommandHandler handler, CommandRequest request)
    {
        using var unit = new UnitOfWork(_database);

        var prior = _receipts.FindPrior(unit, request.CommandId);
        if (prior != null)
        {
            // Same id again: either an honest retry (answer from memory, do nothing) or a mistake/attack (refuse), tests E16 E18 E19 E122.
            return prior.IsSameRequest(request)
                ? CommandOutcome.Replay(prior.ResultRef)
                : CommandOutcome.Refused(CommandErrors.CommandIdReused);
        }

        // After the check for a retry: a sale that was saved stays saved, even if the licence ran out before its answer arrived.
        if (_licence(request) is { } refusal)
        {
            return CommandOutcome.Refused(refusal);
        }

        var result = handler.Handle(unit, request);
        if (!result.Succeeded)
        {
            return CommandOutcome.Refused(result.Text); // disposing the unit undoes whatever the handler wrote
        }

        var now = _clock.UtcNow;
        _audit.Append(unit, Entry(request, "succeeded", null), now);
        _receipts.Record(unit, request, result.Text, now);
        unit.Commit();
        return CommandOutcome.Success(result.Text);
    }

    /// <summary>Records a refusal in the audit trail (in its own small transaction) and builds the answer.</summary>
    private CommandOutcome Refuse(CommandRequest request, string errorCode)
    {
        try
        {
            using var unit = new UnitOfWork(_database);
            _audit.Append(unit, Entry(request, "rejected", errorCode), _clock.UtcNow);
            unit.Commit();
        }
        catch (Exception ex)
        {
            // Failing to write the audit line must not hide the refusal, but it must not stay silent either.
            _reporter.Report(ex, "audit", new Dictionary<string, string> { ["command"] = request.Name });
        }

        return CommandOutcome.Refused(errorCode);
    }

    private static AuditEntry Entry(CommandRequest request, string outcome, string reason) =>
        new(request.ShopId, request.Actor.Id, request.Name, "command", request.CommandId.ToString(), outcome, reason, request.CommandId);
}
