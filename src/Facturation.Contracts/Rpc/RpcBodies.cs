using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>Answer to <see cref="RpcOperations.Hello"/>.</summary>
public sealed class HelloInfo
{
    /// <summary>The version the service speaks.</summary>
    public int RpcVersion { get; set; }

    /// <summary>The oldest screen version the service accepts.</summary>
    public int MinimumClientVersion { get; set; }

    /// <summary>How many database upgrade scripts were applied (the structure version).</summary>
    public int SchemaVersion { get; set; }

    /// <summary>True on a brand-new installation: the first-run screen must be shown.</summary>
    public bool FirstRunNeeded { get; set; }

    /// <summary>True when a brand-new installation must be activated before its shop can be created or restored.</summary>
    public bool ActivationNeeded { get; set; }
}

/// <summary>Request body of <see cref="RpcOperations.FirstRun"/>.</summary>
public sealed class FirstRunBody
{
    /// <summary>The shop's name.</summary>
    public string ShopName { get; set; }

    /// <summary>The owner's sign-in name.</summary>
    public string OwnerUsername { get; set; }

    /// <summary>The owner's password.</summary>
    public string OwnerPassword { get; set; }

    /// <summary>True for a small shop: it starts with the values of <see cref="Settings.SmallShop"/>.</summary>
    public bool IsSmallShop { get; set; }
}

/// <summary>Request body of <see cref="RpcOperations.SignIn"/>.</summary>
public sealed class SignInBody
{
    /// <summary>The typed name.</summary>
    public string Username { get; set; }

    /// <summary>The typed password or PIN.</summary>
    public string Secret { get; set; }
}

/// <summary>Answer to a successful <see cref="RpcOperations.SignIn"/>.</summary>
public sealed class SignInInfo
{
    /// <summary>The session token to send with every later request.</summary>
    public string Token { get; set; }

    /// <summary>The user's identifier.</summary>
    public string UserId { get; set; }

    /// <summary>The user's name as stored.</summary>
    public string Username { get; set; }

    /// <summary>The role as text: <c>Cashier</c>, <c>Manager</c> or <c>Owner</c>. Used only to decide what to show; the service decides what is allowed.</summary>
    public string Role { get; set; }

    /// <summary>True for an owner when the recovery code has not been confirmed as saved yet: show the recovery screen before anything else.</summary>
    public bool RecoveryCodePending { get; set; }

    /// <summary>What the person may do: names from <see cref="Security.RightsCatalog"/>. Used only to decide what to show; the service checks again.</summary>
    public List<string> Rights { get; set; } = new();

    /// <summary>True when the person must choose an own password or PIN before anything else.</summary>
    public bool MustChangeSecret { get; set; }
}

/// <summary>Request body of <see cref="RpcOperations.Command"/>.</summary>
public sealed class CommandBody
{
    /// <summary>The command's identifier (a GUID as text), created once and re-sent unchanged on every retry.</summary>
    public string CommandId { get; set; }

    /// <summary>The command's name, for example <c>CreateUser</c>.</summary>
    public string Name { get; set; }

    /// <summary>The command's data as JSON text, always written in one stable form.</summary>
    public string Payload { get; set; }

    /// <summary>A password or PIN that travels with the command; never stored or logged by the service.</summary>
    public string Secret { get; set; }
}

/// <summary>Answer to a successful <see cref="RpcOperations.Command"/>.</summary>
public sealed class CommandInfo
{
    /// <summary>What the command produced (for example the new user's id).</summary>
    public string ResultRef { get; set; }

    /// <summary>True when this answer was read back from an earlier identical request (a retry), not produced again.</summary>
    public bool IsReplay { get; set; }
}

/// <summary>One user in the list shown to the owner.</summary>
public sealed class UserSummary
{
    /// <summary>The user's identifier.</summary>
    public string Id { get; set; }

    /// <summary>The user's name.</summary>
    public string Username { get; set; }

    /// <summary>The role as text.</summary>
    public string Role { get; set; }

    /// <summary>False once the user was deactivated.</summary>
    public bool Active { get; set; }

    /// <summary>How many minutes the account stays locked after too many wrong answers; 0 when it is not locked.</summary>
    public int LockedMinutes { get; set; }

    /// <summary>True until the person has chosen an own password or PIN.</summary>
    public bool MustChangeSecret { get; set; }

    /// <summary>What the person may do: names from <see cref="Security.RightsCatalog"/>.</summary>
    public List<string> Rights { get; set; } = new();
}

/// <summary>Answer to <see cref="RpcOperations.ListSignInNames"/>. Names only: neither the role nor a lockout is told to somebody who is not signed in.</summary>
public sealed class SignInNamesInfo
{
    /// <summary>The names of the active users, in alphabetical order.</summary>
    public List<string> Names { get; set; } = new();
}

/// <summary>Answer to <see cref="RpcOperations.ListUsers"/>.</summary>
public sealed class UsersInfo
{
    /// <summary>All users of the shop.</summary>
    public List<UserSummary> Users { get; set; } = new();
}

/// <summary>Answer to <see cref="RpcOperations.GetRecoveryCode"/>.</summary>
public sealed class RecoveryCodeInfo
{
    /// <summary>The recovery code, to be shown once and written down by the owner.</summary>
    public string Code { get; set; }

    /// <summary>True when it takes the place of an earlier code, which older backups still need.</summary>
    public bool IsRenewal { get; set; }
}
