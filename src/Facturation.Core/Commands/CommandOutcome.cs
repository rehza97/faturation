namespace Facturation.Core.Commands;

/// <summary>The answer to a command. A refusal is a normal answer with an error code, not an exception (docs/CODING_STYLE.md).</summary>
public sealed class CommandOutcome
{
    private CommandOutcome(bool succeeded, string errorCode, string resultRef, bool isReplay)
    {
        Succeeded = succeeded;
        ErrorCode = errorCode;
        ResultRef = resultRef;
        IsReplay = isReplay;
    }

    /// <summary>True when the change was saved (now, or by an earlier identical request).</summary>
    public bool Succeeded { get; }

    /// <summary>Why it was refused, as a short code such as <c>permission_denied</c>. Null on success.</summary>
    public string ErrorCode { get; }

    /// <summary>What the command produced, for example the new invoice number. Null on refusal.</summary>
    public string ResultRef { get; }

    /// <summary>True when this answer was read back from an earlier identical request instead of running it again.</summary>
    public bool IsReplay { get; }

    /// <summary>The change was saved just now.</summary>
    public static CommandOutcome Success(string resultRef) => new(true, null, resultRef, false);

    /// <summary>The change was already saved by an identical earlier request; this is that request's answer.</summary>
    public static CommandOutcome Replay(string resultRef) => new(true, null, resultRef, true);

    /// <summary>Nothing was saved.</summary>
    public static CommandOutcome Refused(string errorCode) => new(false, errorCode, null, false);
}

/// <summary>The error codes the pipeline itself can return. Handlers add their own business codes.</summary>
public static class CommandErrors
{
    /// <summary>No handler is registered for this command name.</summary>
    public const string UnknownCommand = "unknown_command";

    /// <summary>The signed-in role may not run this command.</summary>
    public const string PermissionDenied = "permission_denied";

    /// <summary>The same command id arrived with different content, a different person or a different PC.</summary>
    public const string CommandIdReused = "command_id_reused";

    /// <summary>Something broke while saving; nothing was saved and the problem was reported.</summary>
    public const string InternalError = "internal_error";
}
