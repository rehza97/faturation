using Facturation.Core.Commands;
using Facturation.Data.Unit;

namespace Facturation.Service.Handlers;

/// <summary>
/// The code behind one command. It changes data only through the <see cref="UnitOfWork"/> it is given, so the pipeline
/// can undo everything if anything goes wrong. It never commits and never writes the receipt or the audit line itself.
/// </summary>
public interface ICommandHandler
{
    /// <summary>The command this handler answers, for example <c>IssueInvoice</c>.</summary>
    string Name { get; }

    /// <summary>Runs the command. Return <see cref="HandlerResult.Refuse"/> for a business refusal; throw only for broken infrastructure.</summary>
    HandlerResult Handle(UnitOfWork unit, CommandRequest request);
}
