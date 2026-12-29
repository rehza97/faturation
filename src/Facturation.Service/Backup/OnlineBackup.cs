using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Settings;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Paths;
using Facturation.Platform.Time;
using Facturation.Service.Licensing;

namespace Facturation.Service.Backup;

/// <summary>
/// Sends the backup of the day, and one the owner makes in between, to the server, so a stolen or burnt PC does not take the shop with it (ADR 0030). The file is locked with the
/// shop's own key: the server keeps it but cannot open it. Being offline is normal; the newest backup goes as soon as there is a connection.
/// </summary>
public sealed class OnlineBackup
{
    /// <summary>The answers that no second try can change. A file damaged on the way is not one of them.</summary>
    private static readonly string[] FinalRefusals = { "backup_too_large", "backup_unreadable" };

    private const string MarkName = "last-online.json";
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromHours(1);

    private readonly AppPaths _paths;
    private readonly BackupService _backups;
    private readonly ShopDatabase _database;
    private readonly LicenceKeeper _licence;
    private readonly ServerLink _server;
    private readonly IClock _clock;
    private readonly ShopRepository _shops = new();
    private readonly SettingsRepository _settings = new();
    private int _isSending;
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;
    private volatile string _refused;

    /// <summary>Creates it.</summary>
    /// <param name="paths">The folders.</param>
    /// <param name="backups">The backups of this PC.</param>
    /// <param name="database">The shop's database; it holds the setting.</param>
    /// <param name="licence">The licence; only an activated PC has a place on the server.</param>
    /// <param name="server">A link that may take long.</param>
    /// <param name="clock">The time.</param>
    public OnlineBackup(AppPaths paths, BackupService backups, ShopDatabase database, LicenceKeeper licence, ServerLink server, IClock clock)
    {
        _paths = paths;
        _backups = backups;
        _database = database;
        _licence = licence;
        _server = server;
        _clock = clock;
    }

    private string MarkFile => Path.Combine(_paths.DataFolder, MarkName);

    /// <summary>The backups of this PC, and how the online one stands.</summary>
    public BackupsInfo Describe()
    {
        var info = _backups.Describe();
        var mark = ReadMark();
        var newest = Newest(info);
        info.LastOnlineAt = mark?.SentAt;
        info.OnlineState = !IsWanted() ? OnlineBackupStates.Off
            : _licence.Device == null ? OnlineBackupStates.NotActivated
            : newest != null && newest == _refused ? OnlineBackupStates.Refused
            : newest == null || newest != mark?.FileName ? OnlineBackupStates.Waiting
            : OnlineBackupStates.Sent;
        return info;
    }

    /// <summary>True unless the owner switched it off.</summary>
    public bool IsWanted()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return _shops.FindShopId(unit) is not { } shop || !_settings.All(unit, shop).TryGetValue(SettingsCatalog.OnlineBackup, out var value) || value != "0";
    }

    /// <summary>Sends the newest backup when it is not on the server yet. Called now and then; does nothing while an earlier call still sends.</summary>
    /// <returns>True when a backup arrived.</returns>
    public bool Send()
    {
        if (Interlocked.Exchange(ref _isSending, 1) == 1)
        {
            return false;
        }

        try
        {
            return SendNewest();
        }
        finally
        {
            Volatile.Write(ref _isSending, 0);
        }
    }

    private static string Newest(BackupsInfo info) => info.Files.FirstOrDefault(f => f.Kind is BackupKinds.Daily or BackupKinds.Manual)?.FileName;

    private bool SendNewest()
    {
        if (_licence.Device is not { } device || !IsWanted() || Newest(_backups.Describe()) is not { } name
            || name == ReadMark()?.FileName || name == _refused || IsPausing())
        {
            return false;
        }

        ServerAnswer answer;
        using (var file = new FileStream(Path.Combine(_paths.BackupsFolder, name), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            var hash = HashOf(file);
            file.Position = 0;
            answer = _server.Upload("/backups", device, file, new Dictionary<string, string> { ["X-Backup-Sha256"] = hash });
        }

        if (answer.Ok)
        {
            File.WriteAllText(MarkFile, WireJson.Write(new Mark { FileName = name, SentAt = _clock.UtcNow.LocalDateTime.ToString("s", CultureInfo.InvariantCulture) }));
            return true;
        }

        _notBefore = _clock.UtcNow + PauseAfterFailure;
        _refused = FinalRefusals.Contains(answer.ErrorCode) ? name : null; // only the next backup can help
        return false;
    }

    /// <summary>A clock that was turned back must not stop the backups for long.</summary>
    private bool IsPausing() => _clock.UtcNow < _notBefore && _notBefore - _clock.UtcNow <= PauseAfterFailure;

    private Mark ReadMark()
    {
        try
        {
            return File.Exists(MarkFile) ? WireJson.Read<Mark>(File.ReadAllText(MarkFile)) : null;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null; // at worst the same backup is sent twice, and the server keeps it once
        }
    }

    private static string HashOf(Stream file)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", string.Empty).ToLowerInvariant();
    }

    private sealed class Mark
    {
        public string FileName { get; set; }

        public string SentAt { get; set; }
    }
}
