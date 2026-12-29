using System;
using System.IO;

namespace Facturation.Platform.Paths;

/// <summary>
/// Every folder and file the software uses, in one place. Nothing else builds a path by hand.
/// The App and the Service share one machine-wide folder so they share one error queue and one installation identity.
/// Who may write where (set by the installer, installer/facturation.iss):
/// <list type="bullet">
/// <item><see cref="LogsFolder"/>, <see cref="ErrorQueueFolder"/> and <see cref="BasketsFolder"/>: the Users group may write (the App runs as the cashier).</item>
/// <item><see cref="IncomingBackupsFolder"/>: the Users group may write; <see cref="BackupsFolder"/>: it may only read.</item>
/// <item><see cref="DataFolder"/> (the database): SYSTEM and Administrators only.</item>
/// <item>The root, <see cref="SettingsFile"/> and <see cref="InstallationIdFile"/>: Users may only read. The installer writes the last two.</item>
/// </list>
/// </summary>
public sealed class AppPaths
{
    /// <summary>Uses <paramref name="rootFolder"/> as the data folder (tests pass a temporary folder).</summary>
    public AppPaths(string rootFolder)
    {
        RootFolder = rootFolder ?? throw new ArgumentNullException(nameof(rootFolder));
    }

    /// <summary>The folder that holds everything: <c>C:\ProgramData\Facturation</c> in production.</summary>
    public string RootFolder { get; }

    /// <summary>Folder holding the database. Locked down to SYSTEM and Administrators by the installer.</summary>
    public string DataFolder => Path.Combine(RootFolder, "data");

    /// <summary>The encrypted shop database (only the Service opens it).</summary>
    public string DatabaseFile => Path.Combine(DataFolder, "shop.db");

    /// <summary>The licence of this PC, locked for this PC.</summary>
    public string LicenceFile => Path.Combine(DataFolder, "licence.dat");

    /// <summary>Downloaded installers. Inside the locked folder, so nobody can change a file between its check and its start.</summary>
    public string UpdatesFolder => Path.Combine(DataFolder, "updates");

    /// <summary>Rotating log files.</summary>
    public string LogsFolder => Path.Combine(RootFolder, "logs");

    /// <summary>Error reports waiting to be uploaded. Survives restarts and being offline.</summary>
    public string ErrorQueueFolder => Path.Combine(RootFolder, "error-queue");

    /// <summary>The backups the service makes. The Users group may read them (they are encrypted) and copy them to a USB key.</summary>
    public string BackupsFolder => Path.Combine(RootFolder, "backups");

    /// <summary>Where the App puts a backup from elsewhere for the service to read. The Users group may write.</summary>
    public string IncomingBackupsFolder => Path.Combine(RootFolder, "backups-incoming");

    /// <summary>The unfinished baskets of each cashier. The Users group may write (the App runs as the cashier).</summary>
    public string BasketsFolder => Path.Combine(RootFolder, "baskets");

    /// <summary>Machine settings (cloud address, shop name).</summary>
    public string SettingsFile => Path.Combine(RootFolder, "settings.json");

    /// <summary>The random identity of this installation, created on first start.</summary>
    public string InstallationIdFile => Path.Combine(RootFolder, "installation.id");

    /// <summary>The standard production location.</summary>
    public static AppPaths ForMachine() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Facturation"));

    /// <summary>
    /// The folder of FACTURATION_DATA_ROOT when a developer set it, so a test run never touches real shop data; otherwise the machine folder.
    /// For the App and the console service. The Windows service must not use it: it always works on the machine folder.
    /// </summary>
    public static AppPaths FromEnvironmentOrMachine()
    {
        var root = Environment.GetEnvironmentVariable("FACTURATION_DATA_ROOT");
        return string.IsNullOrWhiteSpace(root) ? ForMachine() : new AppPaths(root);
    }

    /// <summary>Creates the folders if they do not exist yet. Safe to call on every start.</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootFolder);
        Directory.CreateDirectory(DataFolder);
        Directory.CreateDirectory(LogsFolder);
        Directory.CreateDirectory(ErrorQueueFolder);
        Directory.CreateDirectory(BackupsFolder);
        Directory.CreateDirectory(IncomingBackupsFolder);
        Directory.CreateDirectory(BasketsFolder);
    }
}
