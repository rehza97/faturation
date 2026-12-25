using System;
using System.Diagnostics;
using System.IO;

namespace Facturation.Service.Updating;

/// <summary>Runs a downloaded installer. Tests put another one in its place.</summary>
public interface IInstallerRunner
{
    /// <summary>Starts the installer and waits. The real one ends this program before it returns.</summary>
    void RunAndWait(string file);
}

/// <summary>Runs the real installer without any window: the service has no screen, and the owner has already agreed.</summary>
public sealed class InstallerRunner : IInstallerRunner
{
    private static readonly TimeSpan LongestInstallation = TimeSpan.FromMinutes(15);

    private readonly string _logFolder;

    /// <summary>Creates the runner; the installer writes its own log in <paramref name="logFolder"/>.</summary>
    public InstallerRunner(string logFolder) => _logFolder = logFolder;

    /// <inheritdoc />
    public void RunAndWait(string file)
    {
        var log = Path.Combine(_logFolder, "update.log");
        using var installer = Process.Start(new ProcessStartInfo(file, $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=\"{log}\"") { UseShellExecute = false, CreateNoWindow = true });
        installer.WaitForExit((int)LongestInstallation.TotalMilliseconds);
    }
}
