using System.Collections.Generic;
using System.Linq;
using Facturation.Contracts.Security;
using Facturation.Core.Commands;

namespace Facturation.Service.Security;

/// <summary>Answers "may this person do that?" for the whole service.</summary>
public static class ActorRights
{
    /// <summary>True when the person has the right.</summary>
    /// <param name="actor">The person. Without rights read from the database, the first rights of the role count.</param>
    /// <param name="right">A name from <see cref="RightsCatalog"/>.</param>
    public static bool May(this ActorContext actor, string right) => All(actor).Contains(right);

    /// <summary>True when the person has at least one of the rights.</summary>
    public static bool MayAny(this ActorContext actor, IEnumerable<string> rights) => rights.Any(All(actor).Contains);

    private static IReadOnlyCollection<string> All(ActorContext actor) => actor.Rights ?? RightsCatalog.Of(actor.Role.ToString());
}
