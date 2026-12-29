using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Facturation.Contracts.Rpc;
using Facturation.Platform.Ipc;

namespace Facturation.Service.Licensing;

/// <summary>What proves to the server which PC is asking.</summary>
public sealed class DeviceProof
{
    /// <summary>Creates the proof.</summary>
    public DeviceProof(string installationId, string credential)
    {
        InstallationId = installationId;
        Credential = credential;
    }

    /// <summary>The identity of this installation.</summary>
    public string InstallationId { get; }

    /// <summary>The secret the server gave at the activation.</summary>
    public string Credential { get; }

    /// <summary>The headers that carry the proof.</summary>
    public IReadOnlyDictionary<string, string> Headers => new Dictionary<string, string> { ["X-Installation-Id"] = InstallationId, ["X-Device-Credential"] = Credential };
}

/// <summary>One answer of the server.</summary>
public sealed class ServerAnswer
{
    /// <summary>Creates the answer.</summary>
    public ServerAnswer(string errorCode, string body)
    {
        ErrorCode = errorCode;
        Body = body;
    }

    /// <summary>Why it failed, or null.</summary>
    public string ErrorCode { get; }

    /// <summary>The answer text when it succeeded.</summary>
    public string Body { get; }

    /// <summary>True when the server did what was asked.</summary>
    public bool Ok => ErrorCode == null;
}

/// <summary>Speaks to the online server (docs/LICENSING_API.md). Never throws for a server that is away or refuses: that is an answer with a code.</summary>
public sealed class ServerLink
{
    private const int BufferSize = 81920;
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;
    private readonly ServerAddress _address;

    /// <summary>Creates the link.</summary>
    /// <param name="http">The connection; its time limit is the longest a person waits for one answer.</param>
    /// <param name="address">Where the server is.</param>
    public ServerLink(HttpClient http, ServerAddress address)
    {
        _http = http;
        _address = address;
    }

    /// <summary>Reads something.</summary>
    public ServerAnswer Get(string path, DeviceProof device) => Send(HttpMethod.Get, path, null, device);

    /// <summary>Sends something.</summary>
    public ServerAnswer Post(string path, object body, DeviceProof device = null) => Send(HttpMethod.Post, path, body, device);

    /// <summary>Sends a file as it is. Give this link a connection with a long time limit: a slow line needs many minutes.</summary>
    /// <param name="path">The path on the server.</param>
    /// <param name="device">This PC.</param>
    /// <param name="file">The open file; it is closed afterwards.</param>
    /// <param name="headers">What the server must know about the file.</param>
    public ServerAnswer Upload(string path, DeviceProof device, Stream file, IReadOnlyDictionary<string, string> headers) => _address.Value == null
        ? new ServerAnswer(LicenceErrors.AddressMissing, null)
        : Task.Run(() => AnswerAsync(() =>
        {
            var request = Request(HttpMethod.Post, path, device);
            request.Headers.ExpectContinue = true; // a refusal comes before the file is sent
            foreach (var header in headers)
            {
                request.Headers.Add(header.Key, header.Value);
            }

            request.Content = new StreamContent(file);
            return request;
        })).GetAwaiter().GetResult();

    /// <summary>Downloads a file. It stops as soon as more arrives than was announced.</summary>
    /// <param name="path">The path on the server.</param>
    /// <param name="device">This PC.</param>
    /// <param name="target">The file to write.</param>
    /// <param name="size">The announced size.</param>
    /// <param name="progress">Told how much has arrived, in percent.</param>
    /// <returns>True when exactly the announced size arrived.</returns>
    public bool Download(string path, DeviceProof device, string target, long size, Action<int> progress) =>
        Task.Run(() => DownloadAsync(path, device, target, size, progress)).GetAwaiter().GetResult();

    private async Task<bool> DownloadAsync(string path, DeviceProof device, string target, long size, Action<int> progress)
    {
        try
        {
            using var request = Request(HttpMethod.Get, path, device);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var file = File.Create(target);
            var buffer = new byte[BufferSize];
            long done = 0;
            while (done <= size)
            {
                var reading = source.ReadAsync(buffer, 0, buffer.Length);
                if (await Task.WhenAny(reading, Task.Delay(LongestPause)).ConfigureAwait(false) != reading)
                {
                    _ = reading.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    return false; // the line is dead; leaving closes it
                }

                var count = await reading.ConfigureAwait(false);
                if (count == 0)
                {
                    return done == size;
                }

                file.Write(buffer, 0, count);
                done += count;
                progress((int)Math.Min(100, done * 100 / Math.Max(1, size)));
            }

            return false;
        }
        catch (Exception e) when (IsAway(e))
        {
            return false;
        }
    }

    private ServerAnswer Send(HttpMethod method, string path, object body, DeviceProof device) =>
        _address.Value == null ? new ServerAnswer(LicenceErrors.AddressMissing, null) : Task.Run(() => AnswerAsync(() =>
        {
            var request = Request(method, path, device);
            if (body != null)
            {
                request.Content = new StringContent(WireJson.Write(body), Encoding.UTF8, "application/json");
            }

            return request;
        })).GetAwaiter().GetResult();

    private async Task<ServerAnswer> AnswerAsync(Func<HttpRequestMessage> build)
    {
        try
        {
            using var request = build();
            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var status = (int)response.StatusCode;
            return response.IsSuccessStatusCode ? new ServerAnswer(null, text)
                : status == 429 || status >= 500 ? new ServerAnswer(LicenceErrors.Unreachable, null) // busy or broken: try again later
                : new ServerAnswer(CodeIn(text) ?? LicenceErrors.Refused, null);
        }
        catch (Exception e) when (IsAway(e))
        {
            return new ServerAnswer(LicenceErrors.Unreachable, null);
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path, DeviceProof device)
    {
        var request = new HttpRequestMessage(method, _address.Value + "/api/v1" + path);
        if (device != null)
        {
            foreach (var header in device.Headers)
            {
                request.Headers.Add(header.Key, header.Value);
            }
        }

        return request;
    }

    private static bool IsAway(Exception e) => e is HttpRequestException or OperationCanceledException or IOException;

    /// <summary>The server refuses with <c>{"detail": {"code": "..."}}</c>; anything else has no code.</summary>
    private static string CodeIn(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.Object
                && detail.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
