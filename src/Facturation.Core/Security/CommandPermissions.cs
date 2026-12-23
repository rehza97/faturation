using System;
using System.Collections.Generic;

namespace Facturation.Core.Security;

/// <summary>
/// Which role may run which command (blueprint section 4). A role also holds every right of the roles below it
/// (Cashier &lt; Manager &lt; Owner). A command that is not listed is refused: forgetting to list a new command can never open a door.
/// </summary>
public sealed class CommandPermissions
{
    private readonly Dictionary<string, Role> _lowestRole = new(StringComparer.Ordinal);

    /// <summary>Allows <paramref name="command"/> for <paramref name="lowestRole"/> and every role above it.</summary>
    public CommandPermissions Allow(string command, Role lowestRole)
    {
        _lowestRole[command] = lowestRole;
        return this;
    }

    /// <summary>True when a person with <paramref name="role"/> may run <paramref name="command"/>.</summary>
    public bool IsAllowed(Role role, string command) =>
        _lowestRole.TryGetValue(command, out var lowest) && role >= lowest;
}
