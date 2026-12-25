using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;
using Facturation.Platform.Reporting;
using Facturation.Service.Licensing;

namespace Facturation.Service.Updating;

/// <summary>
/// Finds new versions and installs them when the owner says so (ADR 0006, ADR 0026). The order never changes: signed announcement, download,
/// check of the file, backup of the shop, start of the installer. Whatever fails before the last step leaves the program as it was.
/// The installer stops this service, so whether it worked is only known at the next start.
/// </summary>
public sealed class UpdateService
{
    private const string MarkName = "pending.json";

    private readonly string _folder;
    private readonly LicenceKeeper _licence;
    private readonly ServerLink _server;
    private readonly Action _backUp;
    private readonly IInstallerRunner _runner;
    private readonly ErrorReporter _reporter;
    private readonly Version _current;
    private readonly string _installationId;
    private readonly object _lock = new();
    private UpdateManifest _found;
    private string _announced;
    private string _step = UpdateSteps.None;
    private string _error;
    private volatile int _percent;

    /// <summary>Creates the service.</summary>
    /// <param name="folder">Where installers are kept; only administrators may write there.</param>
    /// <param name="installationId">The identity of this installation.</param>
    /// <param name="licence">The licence; only an activated PC gets updates.</param>
    /// <param name="server">The link to the server.</param>
    /// <param name="backUp">Backs the shop up, or throws.</param>
    /// <param name="runner">Runs the installer.</param>
    /// <param name="reporter">Where unexpected errors go; may be null.</param>
    /// <param name="current">The version of this program; tests give their own.</param>
    public UpdateService(string folder, string installationId, LicenceKeeper licence, ServerLink server, Action backUp, IInstallerRunner runner, ErrorReporter reporter, Version current = null)
    {
        _folder = folder;
        _installationId = installationId;
        _licence = licence;
        _server = server;
        _backUp = backUp;
        _runner = runner;
        _reporter = reporter;
        _current = current ?? VersionOfThisBuild;
    }

    /// <summary>The version of this program, in three numbers as the server writes it.</summary>
    public static Version VersionOfThisBuild => new(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

    private string MarkFile => Path.Combine(_folder, MarkName);

    private bool IsBusy => _step is UpdateSteps.Downloading or UpdateSteps.BackingUp or UpdateSteps.Installing;

    /// <summary>Called when the service starts: finds out how the last installation ended, and tidies up.</summary>
    public void FinishLast()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        var mark = ReadMark();
        foreach (var file in Directory.GetFiles(_folder))
        {
            TryDelete(file); // the installer that just started this service may still be open; it goes at the next start
        }

        if (mark != null)
        {
            var isInstalled = mark.To == _current.ToString();
            _error = isInstalled ? null : UpdateErrors.InstallFailed;
            Tell(isInstalled ? "installed" : "install_failed", mark.From, mark.To);
        }
    }

    /// <summary>What is known now.</summary>
    public UpdateInfo Describe()
    {
        lock (_lock)
        {
            return new UpdateInfo
            {
                CurrentVersion = _current.ToString(),
                NewVersion = _found?.Version,
                Notes = _found?.Notes,
                IsMandatory = _found?.IsMandatory ?? false,
                Step = _step,
                Percent = _percent,
                ErrorCode = _error,
            };
        }
    }

    /// <summary>Asks the server for a newer version.</summary>
    /// <returns>Null when the server answered, otherwise why not.</returns>
    public string Check()
    {
        if (_licence.Device is not { } device)
        {
            return LicenceErrors.NotActivated;
        }

        var answer = _server.Get("/updates/check?version=" + _current, device);
        if (!answer.Ok)
        {
            return answer.ErrorCode;
        }

        var offer = Read<Offer>(answer.Body);
        var found = offer?.Manifest == null ? null : UpdateManifest.Read(offer.Manifest, offer.Signature, _licence.PublicKey, _current);
        lock (_lock)
        {
            if (IsBusy)
            {
                return null;
            }

            _found = found;
            _step = found == null ? UpdateSteps.None : UpdateSteps.Available;
        }

        if (found != null && _announced != found.Version)
        {
            _announced = found.Version;
            Tell("notified", _current.ToString(), found.Version);
        }

        return offer?.Manifest != null && found == null ? LicenceErrors.AnswerInvalid : null;
    }

    /// <summary>Starts to install what was found. The work goes on in the background; <see cref="Describe"/> tells how far it is.</summary>
    /// <returns>Null, or why not.</returns>
    public string Install()
    {
        UpdateManifest found;
        lock (_lock)
        {
            if (IsBusy)
            {
                return UpdateErrors.Running;
            }

            if (_found == null)
            {
                return UpdateErrors.None;
            }

            found = _found;
            _error = null;
            _percent = 0;
            _step = UpdateSteps.Downloading;
        }

        LastRun = Task.Factory.StartNew(() => Run(found), TaskCreationOptions.LongRunning);
        return null;
    }

    /// <summary>The work in the background, for the tests.</summary>
    internal Task LastRun { get; private set; } = Task.CompletedTask;

    private void Run(UpdateManifest found)
    {
        string error;
        try
        {
            error = InstallNow(found);
        }
        catch (Exception e)
        {
            _reporter?.Report(e, "update");
            error = UpdateErrors.InstallFailed;
        }

        // Normally the installer has ended this program by now. Still being here means that nothing was installed.
        TryDelete(MarkFile);
        lock (_lock)
        {
            _error = error;
            _step = UpdateSteps.Available;
        }
    }

    private string InstallNow(UpdateManifest found)
    {
        var installer = found.Installer;
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, installer.Name);
        Tell("download_started", _current.ToString(), found.Version);
        if (!_server.Download($"/updates/download/{found.Version}/{installer.Name}", _licence.Device, file, installer.Size, percent => _percent = percent))
        {
            Tell("download_failed", _current.ToString(), found.Version);
            return UpdateErrors.DownloadFailed;
        }

        // From the check to the start the file stays open, so it cannot be exchanged in between.
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!string.Equals(HashOf(held), installer.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            Tell("download_failed", _current.ToString(), found.Version, "hash");
            return UpdateErrors.FileWrong;
        }

        Tell("downloaded", _current.ToString(), found.Version);
        SetStep(UpdateSteps.BackingUp);
        try
        {
            _backUp();
        }
        catch (Exception e)
        {
            _reporter?.Report(e, "update");
            return UpdateErrors.BackupFailed;
        }

        File.WriteAllText(MarkFile, WireJson.Write(new Mark { From = _current.ToString(), To = found.Version }));
        SetStep(UpdateSteps.Installing);
        _runner.RunAndWait(file);
        Tell("install_failed", _current.ToString(), found.Version);
        return UpdateErrors.InstallFailed;
    }

    private void SetStep(string step)
    {
        lock (_lock)
        {
            _step = step;
        }
    }

    /// <summary>Tells the server how it goes, so a bad version is noticed early. Not being able to is no reason to stop.</summary>
    private void Tell(string what, string from, string to, string detail = "") => Task.Run(() =>
        _server.Post("/updates/events", new UpdateEvent { InstallationId = _installationId, From = from, To = to, What = what, Detail = detail }));

    private Mark ReadMark()
    {
        try
        {
            return File.Exists(MarkFile) ? Read<Mark>(File.ReadAllText(MarkFile)) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file that stays does no harm: it is only used after a new check, and removed at the next start.
        }
    }

    private static string HashOf(Stream file)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", string.Empty);
    }

    private static T Read<T>(string json)
        where T : class
    {
        try
        {
            return WireJson.Read<T>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class Offer
    {
        public string Manifest { get; set; }

        public string Signature { get; set; }
    }

    private sealed class Mark
    {
        public string From { get; set; }

        public string To { get; set; }
    }

    private sealed class UpdateEvent
    {
        [JsonPropertyName("installation_id")]
        public string InstallationId { get; set; }

        [JsonPropertyName("from_version")]
        public string From { get; set; }

        [JsonPropertyName("to_version")]
        public string To { get; set; }

        [JsonPropertyName("event")]
        public string What { get; set; }

        [JsonPropertyName("detail")]
        public string Detail { get; set; }
    }
}
