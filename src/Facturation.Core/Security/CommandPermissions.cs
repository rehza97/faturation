using System;
using System.Collections.Generic;
using System.Linq;

namespace Facturation.Core.Security;

/// <summary>
/// Who may run which command (blueprint section 4): from a role upwards (Cashier &lt; Manager &lt; Owner), or with one of some rights.
/// A command that is not listed is refused: forgetting to list a new command can never open a door.
/// </summary>
public sealed class CommandPermissions
{
    private readonly Dictionary<string, Role> _lowestRole = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string[]> _rights = new(StringComparer.Ordinal);

    /// <summary>Allows <paramref name="command"/> for <paramref name="lowestRole"/> and every role above it.</summary>
    public CommandPermissions Allow(string command, Role lowestRole)
    {
        _lowestRole[command] = lowestRole;
        return this;
    }

    /// <summary>Allows <paramref name="command"/> for everybody who has at least one of <paramref name="rights"/>.</summary>
    public CommandPermissions AllowWith(string command, params string[] rights)
    {
        _rights[command] = rights;
        return this;
    }

    /// <summary>
    /// True when a person with this role and these rights may run <paramref name="command"/>. The rights of an inspector are only for seeing:
    /// some of them let other people change things, so for this role they open no command.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="command">The command.</param>
    /// <param name="hasRight">Tells whether the person has a right.</param>
    public bool IsAllowed(Role role, string command, Func<string, bool> hasRight) =>
        role != Role.Inspector && _rights.TryGetValue(command, out var rights) ? rights.Any(hasRight) : IsAllowed(role, command);

    /// <summary>True when a person with <paramref name="role"/> may run <paramref name="command"/>.</summary>
    public bool IsAllowed(Role role, string command) =>
        _lowestRole.TryGetValue(command, out var lowest) && role >= lowest;
}
