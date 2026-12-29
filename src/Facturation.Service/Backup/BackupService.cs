using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Core.Commands;
using Facturation.Data;
using Facturation.Data.Keys;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Backup;
using Facturation.Platform.Paths;
using Facturation.Platform.Reporting;
using Facturation.Platform.Time;
using Facturation.Service.Security;
using Microsoft.Data.Sqlite;

namespace Facturation.Service.Backup;

/// <summary>
/// Makes and restores backups (ADR 0022).
/// <list type="bullet">
/// <item>A backup is made while the shop works. It is opened and checked before it counts.</item>
/// <item>A restore first checks the file, brings it to this program's structure, and backs up the present shop. Only then the shop is replaced, in one
/// transaction, with nobody else at work. Whatever fails before leaves the shop as it was.</item>
/// <item>One backup or restore runs at a time. The long ones run in the background and the screens ask how far they are.</item>
/// </list>
/// </summary>
public sealed class BackupService
{
    private const string CopyMarkName = "last-copy.txt";

    private readonly AppPaths _paths;
    private readonly ShopDatabase _database;
    private readonly string _key;
    private readonly DatabaseKeyStore _keys;
    private readonly SessionStore _sessions;
    private readonly IClock _clock;
    private readonly ErrorReporter _reporter;
    private readonly BackupFolder _folder;
    private readonly ShopRepository _shops = new();
    private readonly AuditRepository _audit = new();
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private volatile Running _last;
    private volatile string _dailyError;

    /// <summary>Raised when a backup has just replaced the shop's data. A backup of an older version may lack what a new shop gets.</summary>
    public event Action Restored;

    /// <summary>Creates the service.</summary>
    /// <param name="paths">The folders; they must exist.</param>
    /// <param name="database">The shop's database.</param>
    /// <param name="key">Its key.</param>
    /// <param name="keys">The key store, for the key locked with the recovery code.</param>
    /// <param name="sessions">The signed-in people; a restore signs them out.</param>
    /// <param name="clock">The time.</param>
    /// <param name="reporter">Where unexpected errors go; may be null.</param>
    public BackupService(AppPaths paths, ShopDatabase database, string key, DatabaseKeyStore keys, SessionStore sessions, IClock clock, ErrorReporter reporter)
    {
        _paths = paths;
        _database = database;
        _key = key;
        _keys = keys;
        _sessions = sessions;
        _clock = clock;
        _reporter = reporter;
        _folder = new BackupFolder(paths.BackupsFolder);
        RemoveLeftovers();
    }

    /// <summary>Every request of a screen passes here, so a restore can work alone.</summary>
    public ActivityGate Gate { get; } = new();

    private DateTime Now => _clock.UtcNow.LocalDateTime;

    private string CopyMark => Path.Combine(_paths.DataFolder, CopyMarkName);

    /// <summary>The backups of this PC and when one was last copied elsewhere.</summary>
    public BackupsInfo Describe() => new()
    {
        Folder = _paths.BackupsFolder,
        IncomingFolder = _paths.IncomingBackupsFolder,
        LastCopyAt = File.Exists(CopyMark) ? File.ReadAllText(CopyMark) : null,
        LastError = _dailyError,
        Files = _folder.List(),
    };

    /// <summary>Remembers that a backup was copied to a USB key or another folder.</summary>
    public void MarkCopied() => File.WriteAllText(CopyMark, Now.ToString("s", CultureInfo.InvariantCulture));

    /// <summary>Starts a backup asked by the owner.</summary>
    /// <returns>The task, or null when another one is running.</returns>
    public BackupTask StartBackup() => Start(BackupErrors.Failed, () => Create(BackupKinds.Manual));

    /// <summary>Starts to restore a backup.</summary>
    /// <returns>The task, or null when another one is running.</returns>
    public BackupTask StartRestore(StartRestoreBody body) => Start(BackupErrors.RestoreFailed, () =>
    {
        Restore(body);
        return null;
    });

    /// <summary>How far a task is, or null when it is not the last one started.</summary>
    public BackupProgress ProgressOf(string id)
    {
        var last = _last;
        return last != null && last.Id == id ? last.Progress : null;
    }

    /// <summary>Makes a backup now and waits for it.</summary>
    /// <returns>The file name.</returns>
    public string CreateNow(string kind)
    {
        _oneAtATime.Wait();
        try
        {
            return Create(kind);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>Makes the backup of the day if it is missing. Called now and then; a failure is kept for the owner's screen and tried again at the next call.</summary>
    public void MakeDailyBackup()
    {
        var today = Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (_folder.List().Any(b => b.Kind == BackupKinds.Daily && b.MadeAt.StartsWith(today, StringComparison.Ordinal)) || ShopName() == null || !_oneAtATime.Wait(0))
        {
            return;
        }

        try
        {
            Create(BackupKinds.Daily);
            _dailyError = null;
        }
        catch (Exception e) when (IsExpected(e) || e is BackupException)
        {
            _dailyError = BackupErrors.Failed;
            _reporter?.Report(e, "backup");
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or SqliteException or TimeoutException or InvalidOperationException;

    private BackupTask Start(string failure, Func<string> work)
    {
        if (!_oneAtATime.Wait(0))
        {
            return null;
        }

        var running = new Running();
        _last = running;
        Task.Factory.StartNew(() => Run(running, failure, work), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return new BackupTask { Id = running.Id };
    }

    private void Run(Running running, string failure, Func<string> work)
    {
        var progress = new BackupProgress();
        try
        {
            progress.FileName = work();
        }
        catch (BackupException e)
        {
            progress.ErrorCode = e.Code;
        }
        catch (Exception e)
        {
            // The person gets a plain sentence whatever happened; the details go to the report.
            progress.ErrorCode = failure;
            _reporter?.Report(e, "backup");
        }

        _oneAtATime.Release();
        running.Progress = progress;
    }

    /// <summary>Copies the database, checks the copy, and packs it.</summary>
    private string Create(string kind)
    {
        using var work = new WorkFolder(_paths.DataFolder);
        var file = work.File("snapshot.db");
        var copy = new ShopDatabase(file, _key, pooled: false);
        _database.CopyTo(copy);
        copy.FoldIntoOneFile();
        if (!copy.IsSound())
        {
            throw new BackupException(BackupErrors.Failed);
        }

        copy.FoldIntoOneFile(); // the check opened the copy again
        var target = _folder.NewPath(Now, kind);
        BackupArchive.Pack(target, file, _keys.ReadLockedKey(), new BackupInfo
        {
            ShopName = ShopName(),
            MadeAt = Now.ToString("s", CultureInfo.InvariantCulture),
            SchemaVersion = _database.SchemaVersion(),
        });
        _folder.RemoveOld(Now);
        return Path.GetFileName(target);
    }

    private void Restore(StartRestoreBody body)
    {
        using var work = new WorkFolder(_paths.DataFolder);
        var restored = OpenBackup(work, TakeFile(work, body), body.RecoveryCode);
        restored.Migrate();
        restored.FoldIntoOneFile();
        Gate.RunAlone(() =>
        {
            if (ShopName() != null)
            {
                Create(BackupKinds.BeforeRestore);
            }

            restored.CopyTo(_database);
            _sessions.Clear();
            Restored?.Invoke();
            WriteAudit(body.FileName ?? "file");
        });
    }

    /// <summary>Copies the chosen backup to the private folder, so nobody can change it while it is read. An incoming file is then removed.</summary>
    private string TakeFile(WorkFolder work, StartRestoreBody body)
    {
        var isIncoming = body.IncomingName != null;
        var source = isIncoming
            ? Guid.TryParseExact(body.IncomingName, "N", out _) ? Path.Combine(_paths.IncomingBackupsFolder, body.IncomingName) : null
            : _folder.Find(body.FileName);
        if (source == null || !File.Exists(source))
        {
            throw new BackupException(BackupErrors.NotFound);
        }

        var copy = work.File("chosen");
        File.Copy(source, copy);
        if (isIncoming)
        {
            File.Delete(source);
        }

        return copy;
    }

    /// <summary>Checks a backup and opens its database: with this shop's key, or else with the key that the recovery code opens.</summary>
    private ShopDatabase OpenBackup(WorkFolder work, string file, string recoveryCode)
    {
        var databaseFile = work.File("restored.db");
        var info = BackupArchive.Unpack(file, databaseFile, out var lockedKey) ?? throw new BackupException(BackupErrors.Unreadable);
        if (info.SchemaVersion > ShopDatabase.KnownScripts)
        {
            throw new BackupException(BackupErrors.Newer);
        }

        var database = new ShopDatabase(databaseFile, _key, pooled: false);
        if (!database.IsSound())
        {
            database = new ShopDatabase(databaseFile, KeyFrom(lockedKey, recoveryCode), pooled: false);
        }

        return database.IsSound() ? database : throw new BackupException(BackupErrors.Unreadable);
    }

    private static string KeyFrom(byte[] lockedKey, string recoveryCode)
    {
        if (string.IsNullOrWhiteSpace(recoveryCode))
        {
            throw new BackupException(BackupErrors.CodeNeeded);
        }

        try
        {
            return DatabaseKeyStore.UnlockKey(lockedKey, recoveryCode);
        }
        catch (KeyUnavailableException)
        {
            throw new BackupException(BackupErrors.CodeWrong);
        }
    }

    private string ShopName()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return _shops.FindShopId(unit) is { } shop ? _shops.LegalName(unit, shop) : null;
    }

    private void WriteAudit(string source)
    {
        using var unit = new UnitOfWork(_database);
        if (_shops.FindShopId(unit) is { } shop)
        {
            _audit.Append(unit, new AuditEntry(shop, null, "RestoreBackup", "backup", source, "succeeded", null, Guid.NewGuid()), _clock.UtcNow);
            unit.Commit();
        }
    }

    /// <summary>A power cut can leave a work folder or an unfinished file behind.</summary>
    private void RemoveLeftovers()
    {
        WorkFolder.RemoveAll(_paths.DataFolder);
        foreach (var file in Directory.GetFiles(_paths.BackupsFolder, "*.tmp"))
        {
            File.Delete(file);
        }
    }

    private sealed class Running
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");

        public volatile BackupProgress Progress = new() { IsRunning = true };
    }
}
