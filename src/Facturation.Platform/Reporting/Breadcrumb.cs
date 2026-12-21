using System;
using System.Text.Json.Serialization;

namespace Facturation.Platform.Reporting;

/// <summary>One recent user step, kept so support can see what led to an error ("opened Invoices", "sent IssueInvoice").</summary>
public sealed class Breadcrumb
{
    /// <summary>When it happened (UTC).</summary>
    [JsonPropertyName("ts")]
    public DateTimeOffset Time { get; set; }

    /// <summary>Short category such as "screen", "command", "result".</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>What happened. Secrets are removed before it is stored.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
