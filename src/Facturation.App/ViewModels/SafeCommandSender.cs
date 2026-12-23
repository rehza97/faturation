using System;
using System.Threading.Tasks;
using Facturation.App.Services.Client;
using Facturation.Contracts.Rpc;

namespace Facturation.App.ViewModels;

/// <summary>
/// Sends changes the safe way (tests E121 E122). It creates the command id once, when the person acts, and keeps it until the service
/// has given a real answer. If the answer was lost, <see cref="HasUnresolved"/> stays true and the next <see cref="SendAsync"/> re-sends
/// the SAME command (same id, same content): the service then answers from what it already saved, so nothing is done twice. A different
/// change cannot be sent until the unresolved one is settled.
/// </summary>
public sealed class SafeCommandSender
{
    private readonly IServiceClient _client;
    private Pending _pending;

    /// <summary>Creates the sender.</summary>
    public SafeCommandSender(IServiceClient client)
    {
        _client = client;
    }

    /// <summary>True when a change was sent but the outcome is still not known.</summary>
    public bool HasUnresolved => _pending != null && _pending.MaybeSaved;

    /// <summary>Sends a new change, or re-sends the unresolved one (the arguments must then match it).</summary>
    public async Task<ClientResult<CommandInfo>> SendAsync(string name, string payload, string secret = null)
    {
        if (_pending == null)
        {
            _pending = new Pending { Id = Guid.NewGuid(), Name = name, Payload = payload, Secret = secret };
        }
        else if (_pending.Name != name || _pending.Payload != payload)
        {
            throw new InvalidOperationException("Another change is still waiting for its outcome; settle it first.");
        }

        var result = await _client.SendCommandAsync(_pending.Id, _pending.Name, _pending.Payload, _pending.Secret);
        if (result.ErrorCode == ClientErrors.OutcomeUnknown)
        {
            _pending.MaybeSaved = true;
        }
        else if (result.ErrorCode != ClientErrors.ServiceUnreachable || !_pending.MaybeSaved)
        {
            _pending = null; // a real answer, or it never left this PC: settled
        }

        return result;
    }

    /// <summary>The unresolved change, for re-sending without asking the person to type it again. Null when nothing is unresolved.</summary>
    public (string Name, string Payload)? UnresolvedChange => HasUnresolved ? (_pending.Name, _pending.Payload) : null;

    private sealed class Pending
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string Payload { get; set; }

        public string Secret { get; set; }

        public bool MaybeSaved { get; set; }
    }
}
