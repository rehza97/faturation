using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Facturation.Platform.Reporting;

/// <summary>
/// One error report, exactly as the cloud expects it (<c>POST /api/v1/telemetry/errors</c>, see cloud/api/app/schemas/telemetry.py).
/// Field names are snake_case on the wire. Every text field is cleaned and cut to the server's limit by
/// <see cref="ErrorReporter"/> BEFORE it is stored, because the server rejects a report with any over-long field.
/// </summary>
public sealed class ErrorReport
{
    /// <summary>Maximum lengths the server accepts. Keep in step with cloud/api/app/schemas/telemetry.py.</summary>
    public static class Limits
    {
        /// <summary>Message length.</summary>
        public const int Message = 2000;

        /// <summary>Stack trace length.</summary>
        public const int Stack = 8000;

        /// <summary>User note length.</summary>
        public const int UserNote = 1500;

        /// <summary>Number of context entries.</summary>
        public const int ContextEntries = 40;

        /// <summary>Length of a context value.</summary>
        public const int ContextValue = 500;

        /// <summary>Length of a context field name.</summary>
        public const int ContextName = 60;
    }

    /// <summary>Stable hash that groups the same bug together (see <see cref="Fingerprint"/>).</summary>
    [JsonPropertyName("fingerprint")]
    public string Fingerprint { get; set; } = string.Empty;

    /// <summary>One of: ui, service, rpc, http, crash, server, user_report.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    /// <summary>"ExceptionType: message".</summary>
    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    /// <summary>The stack trace.</summary>
    [JsonPropertyName("stack")]
    public string Stack { get; set; } = string.Empty;

    /// <summary>The last user steps before the error.</summary>
    [JsonPropertyName("breadcrumbs")]
    public List<Breadcrumb> Breadcrumbs { get; set; } = new();

    /// <summary>The values involved in the failing action (customer, amount, ...). Secrets are already blanked.</summary>
    [JsonPropertyName("context")]
    public Dictionary<string, string> Context { get; set; } = new();

    /// <summary>Software version.</summary>
    [JsonPropertyName("app_version")]
    public string AppVersion { get; set; } = string.Empty;

    /// <summary>.NET runtime version.</summary>
    [JsonPropertyName("runtime_version")]
    public string RuntimeVersion { get; set; } = string.Empty;

    /// <summary>Which program produced it: "desktop-app" or "service".</summary>
    [JsonPropertyName("platform")]
    public string Platform { get; set; } = string.Empty;

    /// <summary>Identity of this installation (<see cref="Settings.InstallationId"/>).</summary>
    [JsonPropertyName("installation_id")]
    public string InstallationId { get; set; } = string.Empty;

    /// <summary>Shop name, so support knows who to call.</summary>
    [JsonPropertyName("shop_name")]
    public string ShopName { get; set; } = string.Empty;

    /// <summary>Windows version.</summary>
    [JsonPropertyName("os_release")]
    public string OsRelease { get; set; } = string.Empty;

    /// <summary>Seconds since the program started.</summary>
    [JsonPropertyName("app_uptime_s")]
    public int? UptimeSeconds { get; set; }

    /// <summary>Memory in use, in megabytes.</summary>
    [JsonPropertyName("memory_mb")]
    public int? MemoryMegabytes { get; set; }

    /// <summary>Language of the interface.</summary>
    [JsonPropertyName("locale")]
    public string Locale { get; set; } = string.Empty;

    /// <summary>Database structure version, when known.</summary>
    [JsonPropertyName("db_schema_version")]
    public int? DatabaseSchemaVersion { get; set; }

    /// <summary>Free text typed by the user in "Signaler un problème".</summary>
    [JsonPropertyName("user_note")]
    public string UserNote { get; set; } = string.Empty;

    /// <summary>When the error happened (UTC).</summary>
    [JsonPropertyName("occurred_at")]
    public DateTimeOffset OccurredAt { get; set; }
}
