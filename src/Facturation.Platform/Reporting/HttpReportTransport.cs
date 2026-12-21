using System;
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

    /// <summary>Uses a shared <paramref name="http"/> client and the cloud address (e.g. <c>https://cloud.example.com</c>).</summary>
    public HttpReportTransport(HttpClient http, string cloudBaseUrl)
    {
        _http = http;
        _endpoint = new Uri(cloudBaseUrl.TrimEnd('/') + "/api/v1/telemetry/errors");
    }

    /// <inheritdoc />
    public async Task<SendResult> SendAsync(string json, CancellationToken cancellation)
    {
        try
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(_endpoint, content, cancellation).ConfigureAwait(false);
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
