using System;
using System.Security.Cryptography;
using System.Text;

namespace Facturation.Core.Commands;

/// <summary>
/// One request to change something ("issue this invoice", "record this payment").
/// The <see cref="CommandId"/> is created once by the screen and re-sent unchanged on every retry: that is what makes retrying safe
/// (blueprint section 7, tests E16 E18 E19 E122).
/// </summary>
public sealed class CommandRequest
{
    /// <summary>Creates a request.</summary>
    public CommandRequest(Guid commandId, Guid shopId, Guid originDeviceId, ActorContext actor, string name, string payload, string secret = null)
    {
        CommandId = commandId;
        ShopId = shopId;
        OriginDeviceId = originDeviceId;
        Actor = actor ?? throw new ArgumentNullException(nameof(actor));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Payload = payload ?? string.Empty;
        Secret = secret;
    }

    /// <summary>Identifies this one intention. A retry carries the same value.</summary>
    public Guid CommandId { get; }

    /// <summary>The shop this change belongs to.</summary>
    public Guid ShopId { get; }

    /// <summary>The PC (terminal) that sent the request.</summary>
    public Guid OriginDeviceId { get; }

    /// <summary>The signed-in person.</summary>
    public ActorContext Actor { get; }

    /// <summary>The command's name, for example <c>IssueInvoice</c>.</summary>
    public string Name { get; }

    /// <summary>The command's data as text. The sender must write it in one stable form so the same request always has the same text.</summary>
    public string Payload { get; }

    /// <summary>
    /// A password or PIN that travels with the command (for example the new PIN of a new cashier). It is NOT part of the fingerprint and is
    /// never stored, audited or reported: otherwise the retry receipt would keep a fast hash of the secret, which is easy to guess against.
    /// The pipeline treats it as opaque text; its meaning belongs to the handler. Consequence: a retry with the same id but another
    /// secret is not noticed as a changed request.
    /// </summary>
    public string Secret { get; }

    /// <summary>A fingerprint of the name and data. The same id with a different fingerprint is a mistake or an attack and is refused (E18).</summary>
    public string RequestHash()
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(Name + "\n" + Payload));
        return BitConverter.ToString(bytes).Replace("-", string.Empty);
    }
}
