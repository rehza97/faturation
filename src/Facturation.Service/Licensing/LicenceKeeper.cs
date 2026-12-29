using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Facturation.Contracts.Rpc;
using Facturation.Core.Domain.Licensing;
using Facturation.Data;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Platform.Ipc;
using Facturation.Platform.Time;

namespace Facturation.Service.Licensing;

/// <summary>
/// Keeps the licence of this PC: activates it, has the server confirm it now and then, and says at any moment where it stands (ADR 0026).
/// Being offline is never a refusal: only the server's own "no" switches a licence off, and only the signed terms say for how long this PC may work alone.
/// </summary>
public sealed class LicenceKeeper
{
    private static readonly TimeSpan ConfirmEvery = TimeSpan.FromHours(6);
    private static readonly TimeSpan NoteTimeEvery = TimeSpan.FromHours(1);
    private static readonly string[] FinalRefusals = { LicenceErrors.Suspended, LicenceErrors.Revoked, LicenceErrors.DeviceUnknown, LicenceErrors.DeviceRevoked };

    private readonly LicenceFile _file;
    private readonly ShopDatabase _database;
    private readonly ServerLink _server;
    private readonly ServerAddress _address;
    private readonly IClock _clock;
    private readonly string _installationId;
    private readonly string _builtInKey;
    private readonly DateTimeOffset? _testersUntil;
    private readonly ShopRepository _shops = new();
    private readonly object _oneAtATime = new();
    private volatile Known _known;
    private DateTimeOffset? _confirmedHere;

    /// <summary>Creates the keeper and reads the licence file.</summary>
    /// <param name="file">The licence file.</param>
    /// <param name="database">The shop's database; it knows how old the shop is.</param>
    /// <param name="server">The link to the server.</param>
    /// <param name="address">Where the server is.</param>
    /// <param name="clock">The time.</param>
    /// <param name="installationId">The identity of this installation.</param>
    /// <param name="builtInKey">The only server key to trust, or null to trust the server of the first activation (a build for tests).</param>
    /// <param name="testersUntil">When a build for testers ends, or null in any other build.</param>
    public LicenceKeeper(LicenceFile file, ShopDatabase database, ServerLink server, ServerAddress address, IClock clock, string installationId, string builtInKey = null, DateTimeOffset? testersUntil = null)
    {
        _file = file;
        _database = database;
        _server = server;
        _address = address;
        _clock = clock;
        _installationId = installationId;
        _builtInKey = builtInKey;
        _testersUntil = testersUntil;
        _known = Check(file.Read());
    }

    /// <summary>The server key this release was built with, or null.</summary>
    public static string KeyOfThisBuild => BuiltIn("ServerPublicKey");

    /// <summary>When this build for testers ends, or null when it is not one.</summary>
    public static DateTimeOffset? TestersUntilOfThisBuild =>
        BuiltIn("TestersUntil") is { } day ? DateTimeOffset.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : null;

    /// <summary>Says whether the owner switched the online backup off. The server is told, so nobody calls the shop about it.</summary>
    public Func<bool> IsBackupOff { get; set; } = () => false;

    /// <summary>Raised when this PC was just activated: the server can be told more at once.</summary>
    public event Action Activated;

    /// <summary>What proves this PC to the server, or null when it is not activated.</summary>
    public DeviceProof Device => _known is { } known ? new DeviceProof(_installationId, known.Record.Credential) : null;

    /// <summary>The key that checks the server's signatures, or null when this PC is not activated.</summary>
    public string PublicKey => _known?.Record.PublicKey;

    /// <summary>True when this PC needs a key: it is not activated, and this is no build for testers that still runs.</summary>
    public bool NeedsKey => State().Phase is LicencePhase.Trial or LicencePhase.TrialOver;

    /// <summary>Where the licence stands now.</summary>
    public LicenceState State()
    {
        var known = _known;
        if (known == null && _testersUntil is { } until && LicenceState.ForTesters(until, _clock.UtcNow) is { } tester)
        {
            return tester;
        }

        return known == null ? LicenceState.NotActivated(ShopSince(), _clock.UtcNow) : LicenceState.Activated(known.Terms, known.Record.RefusalCode != null, Now(known));
    }

    /// <summary>The same with its details, for the screens.</summary>
    public LicenceInfo Describe()
    {
        var known = _known;
        var state = State();
        return new LicenceInfo
        {
            Phase = state.Phase.ToString(),
            Block = state.Block.ToString(),
            DaysLeft = state.DaysLeft,
            IsActivated = known != null,
            PlanName = known?.Terms.PlanName,
            EndsAt = Local(known?.Terms.EndsAt),
            ConfirmedAt = Local(known?.Terms.ConfirmedAt),
            RefusalCode = known?.Record.RefusalCode,
            ServerAddress = _address.Value,
        };
    }

    /// <summary>Activates this PC. Doing it again is safe: it keeps its one place.</summary>
    /// <returns>Null, or why not.</returns>
    public string Activate(ActivateLicenceBody body)
    {
        var error = TryActivate(body);
        if (error == null)
        {
            Activated?.Invoke();
        }

        return error;
    }

    private string TryActivate(ActivateLicenceBody body)
    {
        lock (_oneAtATime)
        {
            var isNewAddress = _address.Value == null;
            if (isNewAddress)
            {
                if (string.IsNullOrWhiteSpace(body.ServerAddress))
                {
                    return LicenceErrors.AddressMissing;
                }

                if (ServerAddress.Clean(body.ServerAddress) is not { } typed)
                {
                    return LicenceErrors.AddressInvalid;
                }

                _address.Try(typed);
            }

            var error = Activate(body.Key?.Trim() ?? string.Empty);
            if (isNewAddress && error == null)
            {
                _address.Save();
            }
            else if (isNewAddress)
            {
                _address.Try(null); // a mistyped address must not stay
            }

            return error;
        }
    }

    /// <summary>Has the server confirm the licence.</summary>
    /// <returns>Null when it did, otherwise why not.</returns>
    public string Confirm()
    {
        lock (_oneAtATime)
        {
            var known = _known;
            if (known == null)
            {
                return LicenceErrors.NotActivated;
            }

            var answer = _server.Post("/licenses/validate", new PcNews { Name = Environment.MachineName, IsBackupOff = IsBackupOff() }, Device);
            if (!answer.Ok)
            {
                if (FinalRefusals.Contains(answer.ErrorCode))
                {
                    Keep(new LicenceRecord
                    {
                        Credential = known.Record.Credential,
                        Statement = known.Record.Statement,
                        Signature = known.Record.Signature,
                        PublicKey = known.Record.PublicKey,
                        LastSeen = Now(known),
                        RefusalCode = answer.ErrorCode,
                    });
                }

                return answer.ErrorCode;
            }

            return Take(answer.Body, known.Record.Credential, known.Record.PublicKey);
        }
    }

    /// <summary>Gives the place of this PC back. Needs the server, or the place would stay taken.</summary>
    /// <returns>Null, or why not.</returns>
    public string Release()
    {
        lock (_oneAtATime)
        {
            if (_known == null)
            {
                return LicenceErrors.NotActivated;
            }

            var answer = _server.Post("/licenses/deactivate", null, Device);
            if (!answer.Ok && answer.ErrorCode is not (LicenceErrors.DeviceRevoked or LicenceErrors.DeviceUnknown))
            {
                return answer.ErrorCode;
            }

            _file.Delete();
            _known = null;
            return null;
        }
    }

    /// <summary>
    /// Called every few minutes: asks for a confirmation when one is due, and notes the time. While something is wrong it asks every time, so a
    /// renewed licence or a corrected date works again within minutes.
    /// </summary>
    /// <returns>True when the server was reached.</returns>
    public bool Tend()
    {
        if (_known == null)
        {
            return false;
        }

        if (State().Phase is LicencePhase.Active or LicencePhase.EndingSoon && _confirmedHere is { } last && last <= _clock.UtcNow && _clock.UtcNow - last < ConfirmEvery)
        {
            NoteTime();
            return true;
        }

        if (Confirm() == null)
        {
            return true;
        }

        NoteTime();
        return false;
    }

    private string Activate(string key)
    {
        var answer = _server.Post("/licenses/activate", new ActivationRequest { Key = key, InstallationId = _installationId, PublicIdentity = Fingerprint(), Name = Environment.MachineName });
        if (!answer.Ok)
        {
            // The server refuses a text that cannot be a key at all without a code.
            return answer.ErrorCode == LicenceErrors.Refused ? LicenceErrors.KeyInvalid : answer.ErrorCode;
        }

        var given = Read<ActivationAnswer>(answer.Body);
        var isKnownServer = _builtInKey == null || given?.PublicKey == _builtInKey;
        return isKnownServer && given?.Credential != null ? Take(answer.Body, given.Credential, given.PublicKey) : LicenceErrors.AnswerInvalid;
    }

    /// <summary>Checks and saves the terms in an answer.</summary>
    private string Take(string body, string credential, string publicKey)
    {
        var signed = Read<ActivationAnswer>(body)?.Entitlement;
        var record = new LicenceRecord { Credential = credential, Statement = signed?.Statement, Signature = signed?.Signature, PublicKey = publicKey };
        if (Check(record) is not { } known)
        {
            return LicenceErrors.AnswerInvalid;
        }

        record.LastSeen = known.Terms.ConfirmedAt; // the server's clock puts a wrong note right
        Keep(record);
        _confirmedHere = _clock.UtcNow;
        return null;
    }

    private void Keep(LicenceRecord record)
    {
        _file.Write(record);
        _known = Check(record);
    }

    private void NoteTime()
    {
        lock (_oneAtATime)
        {
            if (_known is { } known && _clock.UtcNow - known.Record.LastSeen > NoteTimeEvery)
            {
                known.Record.LastSeen = _clock.UtcNow;
                _file.Write(known.Record);
            }
        }
    }

    /// <summary>The signature is checked each time a record is read: an edited file is worth nothing.</summary>
    private Known Check(LicenceRecord record) =>
        record != null && (_builtInKey == null || record.PublicKey == _builtInKey)
        && LicenceStatement.Read(record.Statement, record.Signature, record.PublicKey, _installationId) is { } terms ? new Known(record, terms) : null;

    private DateTimeOffset Now(Known known) => known.Record.LastSeen > _clock.UtcNow ? known.Record.LastSeen : _clock.UtcNow;

    private DateTimeOffset? ShopSince()
    {
        using var unit = new UnitOfWork(_database, forReadingOnly: true);
        return _shops.CreatedAt(unit);
    }

    private static string BuiltIn(string name) =>
        typeof(LicenceKeeper).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == name)?.Value;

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

    private static string Local(DateTimeOffset? moment) => moment?.LocalDateTime.ToString("s", CultureInfo.InvariantCulture);

    /// <summary>Lets the support notice that two installations stand on the same PC.</summary>
    private static string Fingerprint()
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("pc:" + Environment.MachineName))).Replace("-", string.Empty).Substring(0, 32);
    }

    private sealed class Known
    {
        public Known(LicenceRecord record, LicenceTerms terms)
        {
            Record = record;
            Terms = terms;
        }

        public LicenceRecord Record { get; }

        public LicenceTerms Terms { get; }
    }

    private sealed class ActivationRequest
    {
        [JsonPropertyName("activation_key")]
        public string Key { get; set; }

        [JsonPropertyName("installation_id")]
        public string InstallationId { get; set; }

        [JsonPropertyName("public_identity")]
        public string PublicIdentity { get; set; }

        [JsonPropertyName("pc_name")]
        public string Name { get; set; }
    }

    /// <summary>What the server learns at each confirmation: the Windows name of the PC, so the support can say "the PC COMPTOIR".</summary>
    private sealed class PcNews
    {
        [JsonPropertyName("pc_name")]
        public string Name { get; set; }

        [JsonPropertyName("backup_is_off")]
        public bool IsBackupOff { get; set; }
    }

    private sealed class ActivationAnswer
    {
        [JsonPropertyName("device_credential")]
        public string Credential { get; set; }

        [JsonPropertyName("public_key")]
        public string PublicKey { get; set; }

        [JsonPropertyName("entitlement")]
        public SignedAnswer Entitlement { get; set; }
    }

    private sealed class SignedAnswer
    {
        public string Statement { get; set; }

        public string Signature { get; set; }
    }
}
