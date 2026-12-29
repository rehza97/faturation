using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Backup;

namespace Facturation.App.Services;

/// <summary>
/// Asks the service for backups and restores, and carries the files to and from a USB key. The service itself never opens a path a person chose:
/// it works in its own folders, and the copy is made here with the person's own rights.
/// </summary>
internal sealed class BackupDesk
{
    private const int DaysBeforeReminder = 7;
    private readonly IServiceClient _client;

    /// <summary>Creates the desk.</summary>
    public BackupDesk(IServiceClient client) => _client = client;

    /// <summary>The pause between two questions about a running backup. Tests shorten it.</summary>
    internal TimeSpan AskEvery { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Reads the backups kept on this PC.</summary>
    internal Task<ClientResult<BackupsInfo>> DescribeAsync() => _client.GetBackupsAsync();

    /// <summary>The sentence for the bottom bar when the owner should make a copy, or empty.</summary>
    internal async Task<string> ReminderAsync()
    {
        var info = await _client.GetBackupsAsync();
        return info.Ok ? Reminder(info.Value, DateTime.Now) : string.Empty;
    }

    /// <summary>The same, for a given moment.</summary>
    internal static string Reminder(BackupsInfo info, DateTime now)
    {
        if (info.LastError != null)
        {
            return Texts.Get("Backup.ReminderError");
        }

        // A backup on the server is away from this PC too.
        if (new[] { Moment(info.LastCopyAt), Moment(info.LastOnlineAt) }.Max() is not { } last)
        {
            return Texts.Get("Backup.ReminderNever");
        }

        return (now - last).TotalDays > DaysBeforeReminder ? Texts.Format("Backup.Reminder", ScreenDates.Day(last)) : string.Empty;
    }

    /// <summary>Reads a moment written by the service, or null.</summary>
    internal static DateTime? Moment(string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) ? moment : null;

    /// <summary>Where a copy would go: the drive of the settings, or the first USB key found. Null when there is none.</summary>
    internal static string ProposeTarget(string shopName, DateTime now)
    {
        var letter = ShopSettings.Text("BackupDrive").Trim();
        var drive = DriveInfo.GetDrives().FirstOrDefault(d => letter.Length > 0
            ? d.Name.StartsWith(letter.Substring(0, 1), StringComparison.OrdinalIgnoreCase) && d.IsReady
            : d.DriveType == DriveType.Removable && d.IsReady);
        return drive == null ? null : Path.Combine(drive.Name, NameFor(shopName, now));
    }

    /// <summary>The name of a copy: the shop and the moment.</summary>
    internal static string NameFor(string shopName, DateTime now)
    {
        var name = Regex.Replace(shopName ?? string.Empty, @"[\\/:*?""<>|]", "-").Trim();
        return $"{name} {now:yyyy-MM-dd HH-mm}{BackupArchive.Extension}".TrimStart();
    }

    /// <summary>Makes a backup and copies it.</summary>
    /// <param name="target">The file to write, or null to keep the backup on this PC only.</param>
    /// <param name="step">Told what is going on.</param>
    /// <returns>Null when all went well, otherwise the sentence to show.</returns>
    internal async Task<string> BackUpAsync(string target, Action<string> step)
    {
        step(Texts.Get("Backup.Making"));
        var made = await FinishAsync(await _client.StartBackupAsync());
        if (!made.Ok)
        {
            return ErrorTexts.For(made);
        }

        var info = await _client.GetBackupsAsync();
        if (!info.Ok)
        {
            return ErrorTexts.For(info);
        }

        if (target == null)
        {
            return null;
        }

        step(Texts.Get("Backup.Copying"));
        if (!await Task.Run(() => TryCopy(Path.Combine(info.Value.Folder, made.Value.FileName), target)))
        {
            return Texts.Get("Backup.CopyFailed");
        }

        step(Texts.Get("Backup.Checking"));
        if (!await Task.Run(() => IsGoodCopy(target)))
        {
            return Texts.Get("Backup.CopyFailed");
        }

        var noted = await _client.BackupCopiedAsync();
        return noted.Ok ? null : ErrorTexts.For(noted);
    }

    /// <summary>Restores a backup.</summary>
    /// <param name="path">The full path of the backup.</param>
    /// <param name="info">The folders of the service.</param>
    /// <param name="recoveryCode">The code typed, or empty.</param>
    /// <returns>Null when the shop is restored, otherwise the sentence to show.</returns>
    internal async Task<string> RestoreAsync(string path, BackupsInfo info, string recoveryCode)
    {
        var body = new StartRestoreBody { RecoveryCode = recoveryCode.Trim() };
        if (string.Equals(Path.GetDirectoryName(path), info.Folder, StringComparison.OrdinalIgnoreCase))
        {
            body.FileName = Path.GetFileName(path);
        }
        else
        {
            body.IncomingName = Guid.NewGuid().ToString("N");
            if (!await Task.Run(() => TryCopy(path, Path.Combine(info.IncomingFolder, body.IncomingName))))
            {
                return ErrorTexts.For(BackupErrors.Failed);
            }
        }

        var done = await FinishAsync(await _client.StartRestoreAsync(body));
        return done.Ok ? null : ErrorTexts.For(done);
    }

    /// <summary>Asks again until the task is finished. A big shop takes minutes, so nothing here gives up on time.</summary>
    private async Task<ClientResult<BackupProgress>> FinishAsync(ClientResult<BackupTask> started)
    {
        if (!started.Ok)
        {
            return ClientResult<BackupProgress>.Failure(started.ErrorCode);
        }

        while (true)
        {
            var answer = await _client.GetBackupProgressAsync(started.Value);
            if (!answer.Ok)
            {
                return answer;
            }

            if (!answer.Value.IsRunning)
            {
                return answer.Value.ErrorCode == null ? answer : ClientResult<BackupProgress>.Failure(answer.Value.ErrorCode);
            }

            await Task.Delay(AskEvery);
        }
    }

    /// <summary>Copies under another name first, so a key pulled out half-way never leaves something that looks like a backup.</summary>
    private static bool TryCopy(string source, string target)
    {
        var temporary = target + ".tmp";
        try
        {
            File.Copy(source, temporary, overwrite: true);
            File.Delete(target);
            File.Move(temporary, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsGoodCopy(string file)
    {
        try
        {
            return BackupArchive.IsIntact(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
