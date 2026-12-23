using System;

namespace Facturation.Service.Security;

/// <summary>The answer to the first-run setup.</summary>
public sealed class FirstRunResult
{
    private FirstRunResult()
    {
    }

    /// <summary>True when the shop and its owner were created.</summary>
    public bool Succeeded => ErrorCode == null;

    /// <summary>Why nothing was created, or null on success.</summary>
    public string ErrorCode { get; private set; }

    /// <summary>The new shop.</summary>
    public Guid ShopId { get; private set; }

    /// <summary>The new owner.</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>The shop and owner were created.</summary>
    public static FirstRunResult Success(Guid shopId, Guid ownerId) => new() { ShopId = shopId, OwnerId = ownerId };

    /// <summary>Nothing was created.</summary>
    public static FirstRunResult Refused(string errorCode) => new() { ErrorCode = errorCode };
}
