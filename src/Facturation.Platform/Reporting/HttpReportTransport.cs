using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Facturation.Platform.Reporting;

/// <summary>Posts reports to <c>{cloud}/api/v1/telemetry/errors</c>. The endpoint needs no login (a locked-out PC must still be able to report).</summary>
public sealed class HttpReportTransport : IReportTransport
{
    private readonly HttpClient _http;
    private readonly Uri _endpoint;
    private readonly Func<IReadOnlyDictionary<string, string>> _proof;

    /// <summary>Creates the transport.</summary>
    /// <param name="http">A shared client.</param>
    /// <param name="cloudBaseUrl">The server, for example <c>https://cloud.example.com</c>.</param>
    /// <param name="proof">Gives the headers that prove which PC is reporting, or null while it is not activated. Only proven reports can stop a bad version.</param>
    public HttpReportTransport(HttpClient http, string cloudBaseUrl, Func<IReadOnlyDictionary<string, string>> proof = null)
    {
        _proof = proof;
        _http = http;
        _endpoint = new Uri(cloudBaseUrl.TrimEnd('/') + "/api/v1/telemetry/errors");
    }

    /// <inheritdoc />
    public async Task<SendResult> SendAsync(string json, CancellationToken cancellation)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            foreach (var header in _proof?.Invoke() ?? new Dictionary<string, string>())
            {
                request.Headers.Add(header.Key, header.Value);
            }

            using var response = await _http.SendAsync(request, cancellation).ConfigureAwait(false);
            var code = (int)response.StatusCode;
            if (code == 202 || code == 200)
            {
                return SendResult.Accepted;
            }

            // 429 (rate limited) and any 5xx are temporary. Other 4xx mean this exact report will never be accepted.
            return code == 429 || code >= 500 ? SendResult.RetryLater : SendResult.Rejected;
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
        {
            return SendResult.RetryLater; // offline, DNS failure, timeout, shutting down
        }
    }
}
