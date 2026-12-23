namespace Facturation.Service.Handlers;

/// <summary>What a handler says when it is done: it worked (with an answer to remember) or it refuses (with a reason).</summary>
public sealed class HandlerResult
{
    private HandlerResult(bool succeeded, string text)
    {
        Succeeded = succeeded;
        Text = text;
    }

    /// <summary>True when the change should be saved.</summary>
    public bool Succeeded { get; }

    /// <summary>The answer to remember (on success) or the error code (on refusal).</summary>
    public string Text { get; }

    /// <summary>The command worked. <paramref name="resultRef"/> is returned to the screen and again on every identical retry.</summary>
    public static HandlerResult Ok(string resultRef) => new(true, resultRef);

    /// <summary>The command is refused by a business rule. Nothing is saved.</summary>
    public static HandlerResult Refuse(string errorCode) => new(false, errorCode);
}
