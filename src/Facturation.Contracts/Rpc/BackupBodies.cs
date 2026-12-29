using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>Why a backup or a restore was refused. Each has a sentence in the screens' texts (<c>Err.&lt;code&gt;</c>).</summary>
public static class BackupErrors
{
    /// <summary>The file could not be written, for example because the disk is full.</summary>
    public const string Failed = "backup_failed";

    /// <summary>Another backup or restore is running.</summary>
    public const string Running = "backup_running";

    /// <summary>The chosen backup is no longer there.</summary>
    public const string NotFound = "backup_not_found";

    /// <summary>The file is damaged or is not a backup.</summary>
    public const string Unreadable = "backup_unreadable";

    /// <summary>The backup comes from a newer version of the program.</summary>
    public const string Newer = "backup_newer";

    /// <summary>The backup comes from another installation: its recovery code is needed.</summary>
    public const string CodeNeeded = "backup_code_needed";

    /// <summary>The recovery code does not open this backup.</summary>
    public const string CodeWrong = "backup_code_wrong";

    /// <summary>The restore could not be finished; the shop is as it was before.</summary>
    public const string RestoreFailed = "restore_failed";

    /// <summary>A restore is running: nothing else is answered until it is finished.</summary>
    public const string Busy = "service_busy";
}

/// <summary>Where the backup on the server stands. Each has a sentence in the screens' texts (<c>Backup.Online.&lt;state&gt;</c>).</summary>
public static class OnlineBackupStates
{
    /// <summary>The owner switched it off in the settings.</summary>
    public const string Off = "off";

    /// <summary>This PC has no licence yet, so no place on the server.</summary>
    public const string NotActivated = "not_activated";

    /// <summary>The last backup of the day is on the server.</summary>
    public const string Sent = "sent";

    /// <summary>It will be sent, or tried again, when there is a connection.</summary>
    public const string Waiting = "waiting";

    /// <summary>The server does not take this backup.</summary>
    public const string Refused = "refused";
}

/// <summary>One backup kept on this PC.</summary>
public sealed class BackupSummary
{
    /// <summary>The file name inside the backups folder.</summary>
    public string FileName { get; set; }

    /// <summary>When it was made, local time.</summary>
    public string MadeAt { get; set; }

    /// <summary>Why it was made: <c>manuel</c>, <c>auto</c>, <c>avant-restauration</c> or <c>avant-mise-a-jour</c>.</summary>
    public string Kind { get; set; }

    /// <summary>The size of the file.</summary>
    public long Bytes { get; set; }
}

/// <summary>The backups of this PC.</summary>
public sealed class BackupsInfo
{
    /// <summary>The folder where the service keeps them. The people of this PC can read it.</summary>
    public string Folder { get; set; }

    /// <summary>The folder where a screen puts a backup that comes from elsewhere.</summary>
    public string IncomingFolder { get; set; }

    /// <summary>When a backup was last copied to a USB key or another folder, local time, or null.</summary>
    public string LastCopyAt { get; set; }

    /// <summary>Where the online backup stands: <see cref="OnlineBackupStates"/>.</summary>
    public string OnlineState { get; set; }

    /// <summary>When a backup last reached the server, local time, or null.</summary>
    public string LastOnlineAt { get; set; }

    /// <summary>Why the last automatic backup failed, or null.</summary>
    public string LastError { get; set; }

    /// <summary>The backups, newest first.</summary>
    public List<BackupSummary> Files { get; set; } = new();
}

/// <summary>Asks to put the shop back as it was in a backup. Exactly one of the two names is given.</summary>
public sealed class StartRestoreBody
{
    /// <summary>A backup of the service's own folder.</summary>
    public string FileName { get; set; }

    /// <summary>A file the screen placed in the incoming folder.</summary>
    public string IncomingName { get; set; }

    /// <summary>The recovery code that belongs to the backup; needed only when it comes from another installation.</summary>
    public string RecoveryCode { get; set; }
}

/// <summary>Names a backup or restore that was started.</summary>
public sealed class BackupTask
{
    /// <summary>The identifier.</summary>
    public string Id { get; set; }
}

/// <summary>How far a backup or restore is.</summary>
public sealed class BackupProgress
{
    /// <summary>True until it is finished.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Why it failed, or null.</summary>
    public string ErrorCode { get; set; }

    /// <summary>The name of the backup that was made.</summary>
    public string FileName { get; set; }
}
