using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Facturation.Service.Rpc;

/// <summary>
/// Decides which Windows accounts may even open the pipe (test E04). Sign-in is still required after that: this is the first door, not the only one.
/// <list type="bullet">
/// <item>SYSTEM and Administrators: full control (the service itself runs as SYSTEM).</item>
/// <item>The account the service itself runs as: full control. It must be allowed to create further pipe instances (several wait at once);
/// under the real Windows service this is SYSTEM again, in a console run by a developer it is that developer.</item>
/// <item>Local users: read and write, so a cashier's screen can talk to the service. They may NOT create pipe instances, so nobody else can
/// start a fake server on the same name.</item>
/// <item>Network: explicitly DENIED, so nobody on another PC can reach it. (Another PC uses the TLS LAN server in v2.)</item>
/// <item>No "Everyone" entry.</item>
/// </list>
/// </summary>
public static class PipeSecurityFactory
{
    /// <summary>Builds the access list for a new pipe.</summary>
    public static PipeSecurity Create()
    {
        var security = new PipeSecurity();
        Allow(security, WellKnownSidType.LocalSystemSid, PipeAccessRights.FullControl);
        Allow(security, WellKnownSidType.BuiltinAdministratorsSid, PipeAccessRights.FullControl);
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
        Allow(security, WellKnownSidType.BuiltinUsersSid, PipeAccessRights.ReadWrite);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return security;
    }

    private static void Allow(PipeSecurity security, WellKnownSidType account, PipeAccessRights rights)
    {
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(account, null), rights, AccessControlType.Allow));
    }
}
