using System;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Platform.Logging;

namespace Facturation.Platform.Reporting;

/// <summary>
/// Sends queued reports to the cloud. When the cloud cannot be reached it stops at once and the reports stay on disk;
/// the background loop retries with a growing pause (30 s, then doubling up to 15 minutes) and resets after a success.
/// </summary>
public sealed class ReportUploader
{
    private const int BatchSize = 20;
    private static readonly TimeSpan MinimumPause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaximumPause = TimeSpan.FromMinutes(15);

    private readonly ReportQueue _queue;
    private readonly IReportTransport _transport;
    private readonly ILog _log;

    /// <summary>Creates an uploader for one queue.</summary>
    public ReportUploader(ReportQueue queue, IReportTransport transport, ILog log)
    {
        _queue = queue;
        _transport = transport;
        _log = log;
    }

    /// <summary>
    /// Tries to deliver waiting reports once. Returns how many were removed from the queue (delivered or permanently refused).
    /// Stops early at the first "retry later".
    /// </summary>
    public async Task<int> UploadPendingAsync(CancellationToken cancellation)
    {
        _queue.ReleaseStaleClaims();
        var finished = 0;
        foreach (var file in _queue.Pending(BatchSize))
        {
            var claimed = _queue.TryClaim(file);
            if (claimed == null)
            {
                continue; // the other program (App or Service) is sending it
            }

            string json;
            try
            {
                json = _queue.Read(claimed);
            }
            catch (System.IO.IOException ex)
            {
                _log.Warn("Could not read a queued error report; it will be tried again later. " + ex.Message);
                _queue.Release(claimed);
                continue;
            }

            var result = await _transport.SendAsync(json, cancellation).ConfigureAwait(false);
            if (result == SendResult.RetryLater)
            {
                _queue.Release(claimed);
                break;
            }

            if (result == SendResult.Rejected)
            {
                _log.Warn("The cloud permanently refused an error report; it was discarded.");
            }

            _queue.Delete(claimed);
            finished++;
        }

        return finished;
    }

    /// <summary>Runs until cancelled: upload, wait, upload... A failure of one round never stops the loop.</summary>
    public async Task RunAsync(CancellationToken cancellation)
    {
        var pause = MinimumPause;
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                var before = _queue.Count;
                var finished = await UploadPendingAsync(cancellation).ConfigureAwait(false);
                pause = before > 0 && finished == 0 ? Next(pause) : MinimumPause;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                _log.Error("Uploading error reports failed.", ex);
                pause = Next(pause);
            }

            try
            {
                await Task.Delay(pause, cancellation).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static TimeSpan Next(TimeSpan pause) => TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, MaximumPause.Ticks));
}
