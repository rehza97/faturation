using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

namespace Facturation.App.Services.Phone;

/// <summary>
/// Windows blocks phones that call this PC until a rule lets them reach this program. The installer adds the rule; where it is missing, the
/// photo window offers to add it, and Windows then asks for an administrator.
/// </summary>
internal static class PhoneFirewall
{
    /// <summary>The name of the rule. The installer uses the same one.</summary>
    internal const string RuleName = "Facturation - photos par telephone";

    private static string Program => Assembly.GetExecutingAssembly().Location;

    /// <summary>True when the rule for this program is there.</summary>
    internal static Task<bool> IsOpenAsync() => Task.Run(() =>
    {
        using var process = Process.Start(new ProcessStartInfo(NetShell, $"advfirewall firewall show rule name=\"{RuleName}\" verbose") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
        return process.StandardOutput.ReadToEnd().IndexOf(Program, StringComparison.OrdinalIgnoreCase) >= 0;
    });

    /// <summary>Adds the rule. Windows asks for an administrator first.</summary>
    /// <returns>False when the person said no or the rule was not added.</returns>
    internal static Task<bool> OpenAsync() => Task.Run(async () =>
    {
        try
        {
            using (var process = Process.Start(new ProcessStartInfo(NetShell, AddRule(Program)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
            {
                process.WaitForExit();
            }

            return await IsOpenAsync().ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            return false; // the person said no
        }
    });

    /// <summary>Only this program, only from devices on the same network.</summary>
    internal static string AddRule(string program) =>
        $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP program=\"{program}\" remoteip=localsubnet profile=any";

    private static string NetShell => Path.Combine(Environment.SystemDirectory, "netsh.exe");
}
