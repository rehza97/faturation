using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>Payload of the command <c>SaveUserRights</c>: everything the person may do from now on.</summary>
public sealed class SaveUserRightsPayload
{
    /// <summary>The person.</summary>
    public string UserId { get; set; }

    /// <summary>The rights the person has; what is not named here is refused.</summary>
    public List<string> Rights { get; set; } = new();

    /// <summary>The article families the person may not sell.</summary>
    public List<string> RefusedFamilies { get; set; } = new();
}

/// <summary>Payload of the commands about one user: <c>UnlockUser</c>, <c>ReactivateUser</c>, <c>DeactivateUser</c> and <c>ResetUserSecret</c>.</summary>
public sealed class UserPayload
{
    /// <summary>The person.</summary>
    public string UserId { get; set; }
}

/// <summary>Request body of <see cref="RpcOperations.RenewRecoveryCode"/>.</summary>
public sealed class RenewRecoveryBody
{
    /// <summary>The owner's own password, typed again.</summary>
    public string Secret { get; set; }
}

/// <summary>Request body of <see cref="RpcOperations.ResetOwnerSecret"/>: the way back for an owner who forgot the password.</summary>
public sealed class ResetOwnerSecretBody
{
    /// <summary>The recovery code from the paper.</summary>
    public string RecoveryCode { get; set; }

    /// <summary>The owner's sign-in name. May stay empty when the shop has one owner: a name can be forgotten too.</summary>
    public string Username { get; set; }

    /// <summary>The new password.</summary>
    public string NewSecret { get; set; }
}

/// <summary>Answer of <see cref="RpcOperations.ResetOwnerSecret"/>.</summary>
public sealed class OwnerResetInfo
{
    /// <summary>The name of the owner whose password was changed.</summary>
    public string Username { get; set; }
}
