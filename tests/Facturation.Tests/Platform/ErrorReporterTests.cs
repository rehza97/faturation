using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Facturation.Platform.Reporting;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Platform;

public class ErrorReporterTests
{
    private readonly FakeClock _clock = new();
    private readonly string _folder = TempFolder.Create();
    private readonly RecordingLog _log = new();
    private readonly BreadcrumbTrail _trail;
    private readonly ErrorReporter _reporter;

    public ErrorReporterTests()
    {
        _trail = new BreadcrumbTrail(_clock);
        _reporter = new ErrorReporter(new ReporterInfo("desktop-app", "1.0.3", "inst-0123456789", "Epicerie Test"), new ReportQueue(_folder, _clock), _trail, _log, _clock);
    }

    private JsonElement OnlyQueuedReport()
    {
        var file = Directory.GetFiles(_folder, "*.json").Single();
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement;
    }

    [Fact]
    public void A_report_has_the_exact_field_names_the_cloud_expects()
    {
        _reporter.Report(new InvalidOperationException("boom"), "ui");
        var json = OnlyQueuedReport();
        foreach (var name in new[] { "fingerprint", "kind", "message", "stack", "breadcrumbs", "context", "app_version", "runtime_version",
                                     "platform", "installation_id", "shop_name", "os_release", "app_uptime_s", "memory_mb", "locale", "occurred_at" })
        {
            Assert.True(json.TryGetProperty(name, out _), "missing field " + name);
        }

        Assert.Equal("ui", json.GetProperty("kind").GetString());
        Assert.Equal("1.0.3", json.GetProperty("app_version").GetString());
        Assert.StartsWith("InvalidOperationException: boom", json.GetProperty("message").GetString());
    }

    [Fact]
    public void Failing_action_values_are_kept_but_secrets_are_blanked()  // ADR 0006, policy 4
    {
        var context = new Dictionary<string, string>
        {
            ["customer"] = "Karim B.", ["phone"] = "0555123456", ["amount"] = "12500",
            ["password"] = "hunter2", ["pairing_code"] = "123456", ["note"] = "retry with token=abc",
        };
        _reporter.Report(new InvalidOperationException("failed password=hunter2"), "service", context);

        var json = OnlyQueuedReport();
        var stored = json.GetProperty("context");
        Assert.Equal("Karim B.", stored.GetProperty("customer").GetString());
        Assert.Equal("0555123456", stored.GetProperty("phone").GetString());
        Assert.Equal("[redacted]", stored.GetProperty("password").GetString());
        Assert.Equal("[redacted]", stored.GetProperty("pairing_code").GetString());
        Assert.DoesNotContain("hunter2", json.ToString());
        Assert.DoesNotContain("token=abc", json.ToString());
    }

    [Fact]
    public void The_recent_user_steps_travel_with_the_report()
    {
        _trail.Add("screen", "Invoices");
        _trail.Add("command", "IssueInvoice");
        _reporter.Report(new InvalidOperationException("x"), "ui");
        var steps = OnlyQueuedReport().GetProperty("breadcrumbs").EnumerateArray().Select(s => s.GetProperty("name").GetString()).ToArray();
        Assert.Equal(new[] { "Invoices", "IssueInvoice" }, steps);
    }

    [Fact]
    public void Oversized_fields_are_cut_so_the_cloud_never_rejects_the_report()
    {
        var context = Enumerable.Range(0, 100).ToDictionary(i => "field" + i, i => new string('v', 5000));
        _reporter.Report(new InvalidOperationException(new string('m', 10000)), "ui", context);
        _reporter.ReportUserProblem(new string('n', 5000));

        foreach (var file in Directory.GetFiles(_folder, "*.json"))
        {
            var json = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            Assert.True(json.GetProperty("message").GetString().Length <= ErrorReport.Limits.Message);
            Assert.True(json.GetProperty("stack").GetString().Length <= ErrorReport.Limits.Stack);
            Assert.True(json.GetProperty("user_note").GetString().Length <= ErrorReport.Limits.UserNote);
            var stored = json.GetProperty("context");
            Assert.True(stored.EnumerateObject().Count() <= ErrorReport.Limits.ContextEntries);
            Assert.All(stored.EnumerateObject(), p => Assert.True(p.Value.GetString().Length <= ErrorReport.Limits.ContextValue));
        }
    }

    [Fact]
    public void A_user_problem_report_carries_the_note_and_groups_with_other_user_reports()
    {
        _reporter.ReportUserProblem("Le bouton Valider ne répond pas", new Dictionary<string, string> { ["screen"] = "Invoices" });
        var json = OnlyQueuedReport();
        Assert.Equal("user_report", json.GetProperty("kind").GetString());
        Assert.Equal("Le bouton Valider ne répond pas", json.GetProperty("user_note").GetString());
        Assert.Equal(Fingerprint.ForUserReport(), json.GetProperty("fingerprint").GetString());
    }

    [Fact]
    public void The_same_error_in_a_loop_cannot_fill_the_queue_but_recovers_after_a_minute()
    {
        var error = new InvalidOperationException("loop");
        for (var i = 0; i < 50; i++)
        {
            _reporter.Report(error, "ui");
        }

        Assert.Equal(5, Directory.GetFiles(_folder, "*.json").Length);
        _clock.Advance(TimeSpan.FromMinutes(2));
        _reporter.Report(error, "ui");
        Assert.Equal(6, Directory.GetFiles(_folder, "*.json").Length);
    }

    [Fact]
    public void Reporting_never_throws_even_when_the_queue_cannot_be_written()
    {
        Directory.Delete(_folder, true);
        File.WriteAllText(_folder, "a file where the folder should be"); // writing into it must fail
        var failure = Record.Exception(() => _reporter.Report(new InvalidOperationException("x"), "crash"));
        Assert.Null(failure);
        Assert.Contains(_log.Lines, l => l.StartsWith("ERROR Could not record"));
    }
}
