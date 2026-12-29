using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Security;
using Facturation.Platform.Ipc;

namespace Facturation.App.Services;

/// <summary>Reads what each person may do and saves it. Only the owner may; the service enforces it.</summary>
internal sealed class RightsDesk
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;

    /// <summary>Creates the desk.</summary>
    public RightsDesk(IServiceClient client)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
    }

    /// <summary>The desk of the person signed in now, or null before the first sign-in.</summary>
    internal static RightsDesk Current { get; set; }

    /// <summary>The active people whose rights can be changed: everybody but the owners and the inspector.</summary>
    /// <returns>The people, and the sentence to show when they cannot be read.</returns>
    internal async Task<(IReadOnlyList<UserSummary> People, string Problem)> ReadAsync()
    {
        var result = await _client.ListUsersAsync();
        return result.Ok
            ? (result.Value.Users.Where(u => u.Active && u.Role is not ("Owner" or RightsCatalog.InspectorRole)).ToList(), null)
            : (new List<UserSummary>(), ErrorTexts.For(result));
    }

    /// <summary>Saves what a person may do. It counts at once in the service, and on that person's screens from the next sign-in.</summary>
    /// <returns>Null when all is well, otherwise the sentence to show.</returns>
    internal async Task<string> SaveAsync(string userId, IEnumerable<string> rights, IEnumerable<string> refusedFamilies)
    {
        var payload = new SaveUserRightsPayload { UserId = userId, Rights = rights.ToList(), RefusedFamilies = refusedFamilies.ToList() };
        if (_sender.UnresolvedChange is { } waiting)
        {
            // The earlier try comes first; this one then replaces it whole.
            var settled = await _sender.SendAsync(waiting.Name, waiting.Payload);
            if (_sender.HasUnresolved)
            {
                return ErrorTexts.For(settled);
            }
        }

        var result = await _sender.SendAsync("SaveUserRights", WireJson.Write(payload));
        return result.Ok ? null : ErrorTexts.For(result);
    }
}
