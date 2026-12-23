using System;
using System.Security.Cryptography;
using System.Text;

namespace Facturation.Service.Rpc;

/// <summary>
/// Gives this PC a stable identifier for the "origin device" field of commands. It is derived from the installation id, so it does not
/// change between runs and needs no extra file. (With several PCs, v2, each terminal gets its own paired identity instead.)
/// </summary>
public static class DeviceIdentity
{
    /// <summary>The same installation id always gives the same identifier.</summary>
    public static Guid FromInstallationId(string installationId)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes("device:" + installationId));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        return new Guid(bytes);
    }
}
