using System.Threading;
using System.Threading.Tasks;

namespace Facturation.Platform.Reporting;

/// <summary>What happened when a report was sent.</summary>
public enum SendResult
{
    /// <summary>The cloud has it. Delete the local copy.</summary>
    Accepted,

    /// <summary>Offline, busy or server trouble. Keep the local copy and try later.</summary>
    RetryLater,

    /// <summary>The cloud will never accept this report (malformed). Delete it, otherwise it would block the queue forever.</summary>
    Rejected,
}

/// <summary>Sends one report to the cloud. A fake implementation is used in tests.</summary>
public interface IReportTransport
{
    /// <summary>Sends the JSON body of one report.</summary>
    Task<SendResult> SendAsync(string json, CancellationToken cancellation);
}
