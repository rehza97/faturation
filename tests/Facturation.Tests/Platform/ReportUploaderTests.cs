using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Platform.Logging;
using Facturation.Platform.Reporting;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Platform;

public class ReportUploaderTests
{
    private readonly FakeClock _clock = new();
    private readonly string _folder = TempFolder.Create();
    private readonly FakeTransport _cloud = new();

    private ReportQueue Queue() => new(_folder, _clock);

    private ReportUploader Uploader(ReportQueue queue, FakeTransport cloud = null) => new(queue, cloud ?? _cloud, NullLog.Instance);

    private ReportQueue QueueWith(int count)
    {
        var queue = Queue();
        for (var i = 0; i < count; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            queue.Enqueue("{\"n\":" + i + "}");
        }

        return queue;
    }

    [Fact]
    public async Task Delivered_reports_leave_the_queue()
    {
        var queue = QueueWith(3);
        Assert.Equal(3, await Uploader(queue).UploadPendingAsync(CancellationToken.None));
        Assert.Equal(0, queue.Count);
        Assert.Equal(new[] { "{\"n\":0}", "{\"n\":1}", "{\"n\":2}" }, _cloud.Received.ToArray()); // oldest first
    }

    [Fact]
    public async Task Young_reports_are_left_to_the_program_that_can_prove_them()
    {
        var queue = QueueWith(1);
        var second = new ReportUploader(queue, _cloud, NullLog.Instance, TimeSpan.FromHours(1));
        Assert.Equal(0, await second.UploadPendingAsync(CancellationToken.None));
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, await second.UploadPendingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task While_offline_reports_stay_on_disk_and_the_uploader_stops_at_the_first_failure()
    {
        var queue = QueueWith(3);
        _cloud.Default = SendResult.RetryLater;
        Assert.Equal(0, await Uploader(queue).UploadPendingAsync(CancellationToken.None));
        Assert.Equal(3, queue.Count);
        Assert.Equal(1, _cloud.SendCount); // did not hammer the dead connection three times
    }

    [Fact]
    public async Task A_report_written_offline_is_delivered_after_a_restart_once_the_cloud_is_back()  // "survives restart while offline"
    {
        _cloud.Default = SendResult.RetryLater;
        await Uploader(QueueWith(2)).UploadPendingAsync(CancellationToken.None); // offline: nothing delivered, program closes

        var restarted = Queue();                                                   // program starts again, a new queue object
        var online = new FakeTransport();
        Assert.Equal(2, await Uploader(restarted, online).UploadPendingAsync(CancellationToken.None));
        Assert.Equal(0, restarted.Count);
    }

    [Fact]
    public async Task A_report_the_cloud_permanently_refuses_is_discarded_so_it_cannot_block_the_ones_behind_it()
    {
        var queue = QueueWith(2);
        _cloud.Script(SendResult.Rejected);
        Assert.Equal(2, await Uploader(queue).UploadPendingAsync(CancellationToken.None));
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task The_app_and_the_service_uploading_at_the_same_time_never_send_a_report_twice()
    {
        var queue = QueueWith(15);
        _cloud.Delay = TimeSpan.FromMilliseconds(5);
        var app = Uploader(Queue());
        var service = Uploader(Queue());

        await Task.WhenAll(app.UploadPendingAsync(CancellationToken.None), service.UploadPendingAsync(CancellationToken.None));

        Assert.Equal(15, _cloud.SendCount);
        Assert.Equal(15, _cloud.Received.Distinct().Count());
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task The_background_loop_stops_promptly_when_cancelled()
    {
        using var stop = new CancellationTokenSource();
        var loop = Uploader(QueueWith(1)).RunAsync(stop.Token);
        await Task.Delay(100);
        stop.Cancel();
        Assert.True(await Task.WhenAny(loop, Task.Delay(2000)) == loop);
    }
}
