using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Service.Updating;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Facturation.Tests.Support;

/// <summary>An online server for tests. It signs like the real one; each test says what the licence is and what goes wrong.</summary>
public sealed class FakeCloud : HttpMessageHandler
{
    public const string InstallationId = "inst-0123456789";
    public const string Address = "https://cloud.test";
    public const string Key = "good-key";

    private readonly Ed25519PrivateKeyParameters _key = new(new Org.BouncyCastle.Security.SecureRandom());

    /// <summary>The server's own clock.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    public bool IsAway { get; set; }

    /// <summary>When set, every call about the licence is refused with this code.</summary>
    public string Refuses { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public string ExpiryMode { get; set; } = "block_selling";

    /// <summary>The PC the licence is written for; another one than asked imitates a copied answer.</summary>
    public string SignedFor { get; set; } = InstallationId;

    public string NewVersion { get; set; }

    public byte[] Installer { get; set; } = Encoding.ASCII.GetBytes("the new installer");

    /// <summary>What is really sent when the installer is downloaded; the announced one unless a test changes it.</summary>
    public byte[] Sent { get; set; }

    /// <summary>Changes the signed announcement on its way.</summary>
    public Func<string, string> OnTheWay { get; set; } = text => text;

    /// <summary>The backups that arrived, with the hash that was announced for each.</summary>
    public List<(string Sha256, byte[] Content)> Backups { get; } = new();

    public List<string> Calls { get; } = new();

    public string PublicKey => Convert.ToBase64String(_key.GeneratePublicKey().GetEncoded());

    public string Sign(string text)
    {
        var signer = new Ed25519Signer();
        signer.Init(true, _key);
        var bytes = Encoding.UTF8.GetBytes(text);
        signer.BlockUpdate(bytes, 0, bytes.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri.AbsolutePath.Replace("/api/v1", string.Empty);
        var isBackup = path == "/backups";
        var body = request.Content == null || isBackup ? string.Empty : await request.Content.ReadAsStringAsync();
        lock (Calls)
        {
            Calls.Add(path + " " + body);
        }

        if (IsAway)
        {
            throw new HttpRequestException("away");
        }

        if (path == "/updates/events")
        {
            return Answer(new { accepted = true }, HttpStatusCode.Accepted);
        }

        if (path == "/licenses/activate" && !body.Contains("\"" + Key + "\""))
        {
            return Refusal("invalid_activation");
        }

        if (path != "/licenses/activate" && (!request.Headers.TryGetValues("X-Device-Credential", out var sent) || sent.Single() != "device-secret"))
        {
            return Refusal("invalid_device");
        }

        if (Refuses != null)
        {
            return Refusal(Refuses);
        }

        if (isBackup)
        {
            Backups.Add((request.Headers.GetValues("X-Backup-Sha256").Single(), await request.Content.ReadAsByteArrayAsync()));
        }

        return path switch
        {
            "/backups" => Answer(new { known = false }),
            "/licenses/activate" => Answer(new { device_credential = "device-secret", public_key = PublicKey, entitlement = Entitlement() }),
            "/licenses/validate" => Answer(new { entitlement = Entitlement() }),
            "/licenses/deactivate" => new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new StringContent(string.Empty) },
            "/updates/check" => Announcement(),
            _ when path.StartsWith("/updates/download/") => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Sent ?? Installer) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"detail\":\"Not Found\"}") },
        };
    }

    private object Entitlement()
    {
        var statement = JsonSerializer.Serialize(new
        {
            v = 2, install = SignedFor, plan = "Pro", expires_at = EndsAt, expiry_mode = ExpiryMode, post_expiry_grace_days = 7, offline_grace_days = 14, issued_at = Now,
        });
        return new { statement, signature = Sign(statement) };
    }

    private HttpResponseMessage Announcement()
    {
        if (NewVersion == null)
        {
            return Answer(new { update = (object)null });
        }

        using var sha = SHA256.Create();
        var hash = BitConverter.ToString(sha.ComputeHash(Installer)).Replace("-", string.Empty).ToLowerInvariant();
        var text = JsonSerializer.Serialize(new { version = NewVersion, notes = "Corrigé", is_mandatory = false, files = new[] { new { name = "Setup.exe", kind = "installer", sha256 = hash, size = Installer.Length } } });
        return Answer(new { update = new { }, manifest = OnTheWay(text), signature = Sign(text) });
    }

    private static HttpResponseMessage Refusal(string code) => Answer(new { detail = new { code } }, HttpStatusCode.Forbidden);

    private static HttpResponseMessage Answer(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(JsonSerializer.Serialize(body)) };
}

/// <summary>Remembers which installer was started instead of running it.</summary>
public sealed class FakeInstaller : IInstallerRunner
{
    public List<string> Started { get; } = new();

    public Action<string> OnRun { get; set; }

    public void RunAndWait(string file)
    {
        Started.Add(file);
        OnRun?.Invoke(file);
    }
}
