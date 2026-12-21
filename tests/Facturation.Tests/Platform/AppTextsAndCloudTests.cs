using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.Platform.Reporting;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Platform;

public class AppTextsTests
{
    [Fact]
    public void French_texts_load_from_the_resource_file_and_a_missing_key_is_visible_not_fatal()
    {
        Assert.Equal("Une erreur est survenue", Texts.Get("Error.Unexpected.Title"));
        Assert.Contains("enregistré", Texts.Get("Error.Unexpected.Body"));
        Assert.Equal("[No.Such.Key]", Texts.Get("No.Such.Key"));
    }
}

/// <summary>
/// Sends one real report to a running cloud API. Skipped unless FACTURATION_CLOUD_URL is set, e.g.
/// <c>$env:FACTURATION_CLOUD_URL="http://localhost:8000"; dotnet test --filter Live_cloud</c>.
/// It proves the desktop report format is accepted by the real server (the unit tests cannot).
/// </summary>
public class LiveCloudTests
{
    [Fact]
    public async Task Live_cloud_accepts_a_report_built_by_the_real_reporter()
    {
        var url = Environment.GetEnvironmentVariable("FACTURATION_CLOUD_URL");
        if (string.IsNullOrEmpty(url))
        {
            return; // not asked to run against a live server
        }

        var clock = new FakeClock();
        var folder = TempFolder.Create();
        var queue = new ReportQueue(folder, clock);
        var reporter = new ErrorReporter(new ReporterInfo("desktop-app", "9.9.9-livetest", "inst-live-test-0001", "Live Test Shop"), queue, new BreadcrumbTrail(clock), new RecordingLog(), clock);
        reporter.Report(new InvalidOperationException("live test password=hunter2"), "ui", new System.Collections.Generic.Dictionary<string, string> { ["customer"] = "Karim B.", ["password"] = "hunter2" });
        reporter.ReportUserProblem("live test note");

        using var http = new HttpClient();
        var uploader = new ReportUploader(queue, new HttpReportTransport(http, url), new RecordingLog());
        Assert.Equal(2, await uploader.UploadPendingAsync(CancellationToken.None));
        Assert.Equal(0, queue.Count);
    }
}
