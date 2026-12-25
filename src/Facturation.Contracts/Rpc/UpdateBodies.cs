namespace Facturation.Contracts.Rpc;

/// <summary>Why an update was not installed. Each has a sentence in the screens' texts (<c>Err.&lt;code&gt;</c>).</summary>
public static class UpdateErrors
{
    /// <summary>There is no update to install.</summary>
    public const string None = "update_none";

    /// <summary>It is already being installed.</summary>
    public const string Running = "update_running";

    /// <summary>The download broke off.</summary>
    public const string DownloadFailed = "update_download_failed";

    /// <summary>The downloaded file is not the one that was announced.</summary>
    public const string FileWrong = "update_file_wrong";

    /// <summary>The backup before the update failed.</summary>
    public const string BackupFailed = "update_backup_failed";

    /// <summary>The installation did not work; the program is as it was.</summary>
    public const string InstallFailed = "update_install_failed";
}

/// <summary>The steps of an update.</summary>
public static class UpdateSteps
{
    /// <summary>The program is up to date, as far as is known.</summary>
    public const string None = "None";

    /// <summary>A newer version waits for the owner.</summary>
    public const string Available = "Available";

    /// <summary>The installer is being downloaded.</summary>
    public const string Downloading = "Downloading";

    /// <summary>The shop is being backed up.</summary>
    public const string BackingUp = "BackingUp";

    /// <summary>The installer runs; the service stops in a moment.</summary>
    public const string Installing = "Installing";
}

/// <summary>What is known about updates.</summary>
public sealed class UpdateInfo
{
    /// <summary>The version of this program.</summary>
    public string CurrentVersion { get; set; }

    /// <summary>The version that can be installed, or null.</summary>
    public string NewVersion { get; set; }

    /// <summary>What is new in it.</summary>
    public string Notes { get; set; }

    /// <summary>True when the update must not be put off for long.</summary>
    public bool IsMandatory { get; set; }

    /// <summary>One of <see cref="UpdateSteps"/>.</summary>
    public string Step { get; set; }

    /// <summary>How much is downloaded, 0 to 100.</summary>
    public int Percent { get; set; }

    /// <summary>Why the last attempt failed, or null.</summary>
    public string ErrorCode { get; set; }
}
