using System;
using System.IO;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Facturation.Platform.Reporting;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.Platform;

public class ReportQueueTests
{
    private readonly FakeClock _clock = new();
    private readonly string _folder = TempFolder.Create();

    private ReportQueue NewQueue() => new(_folder, _clock);

    [Fact]
    public void Reports_come_out_oldest_first_and_survive_a_restart()
    {
        var queue = NewQueue();
        queue.Enqueue("first");
        _clock.Advance(TimeSpan.FromSeconds(1));
        queue.Enqueue("second");

        var afterRestart = NewQueue(); // a new object over the same folder = the program started again
        Assert.Equal(new[] { "first", "second" }, afterRestart.Pending(10).Select(f => afterRestart.Read(afterRestart.TryClaim(f))).ToArray());
    }

    [Fact]
    public void A_report_can_only_be_claimed_once()
    {
        var queue = NewQueue();
        var file = queue.Enqueue("x");
        Assert.NotNull(queue.TryClaim(file));
        Assert.Null(queue.TryClaim(file)); // the second program loses the race
    }

    [Fact]
    public void A_released_report_is_waiting_again()
    {
        var queue = NewQueue();
        var claimed = queue.TryClaim(queue.Enqueue("x"));
        Assert.Equal(0, queue.Count);
        queue.Release(claimed);
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void A_claim_abandoned_by_a_crashed_program_is_given_back_after_the_timeout_but_not_before()
    {
        var queue = NewQueue();
        queue.TryClaim(queue.Enqueue("x"));

        _clock.Advance(ReportQueue.ClaimTimeout - TimeSpan.FromSeconds(1));
        queue.ReleaseStaleClaims();
        Assert.Equal(0, queue.Count);

        _clock.Advance(TimeSpan.FromSeconds(2));
        queue.ReleaseStaleClaims();
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void A_report_that_waited_long_offline_is_not_mistaken_for_an_abandoned_claim()
    {
        var queue = NewQueue();
        var file = queue.Enqueue("x");
        _clock.Advance(TimeSpan.FromHours(3)); // offline for hours
        queue.TryClaim(file);
        queue.ReleaseStaleClaims();
        Assert.Equal(0, queue.Count); // still claimed by its sender
    }

    [Fact]
    public void The_queue_never_holds_more_than_the_maximum()
    {
        var queue = NewQueue();
        for (var i = 0; i < ReportQueue.MaxReports + 25; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            queue.Enqueue("r" + i);
        }

        Assert.Equal(ReportQueue.MaxReports, queue.Count);
        var oldest = queue.Pending(1).Single();
        Assert.Equal("r25", queue.Read(queue.TryClaim(oldest))); // the 25 oldest were dropped
    }

    [Fact]
    public void A_half_written_file_is_never_listed()
    {
        var queue = NewQueue();
        File.WriteAllText(Path.Combine(_folder, "0000-crashed-mid-write.json.tmp"), "{ half");
        Assert.Empty(queue.Pending(10));
    }

    /// <summary>
    /// Why claims use an exclusive-create marker and not a rename: on the development machine (Windows 11, .NET Framework 4.8) two threads
    /// renaming the same file were BOTH told "success" for most files. This test fails if the claim ever stops being exclusive.
    /// </summary>
    [Fact]
    public void Under_heavy_contention_every_report_is_claimed_by_exactly_one_program()
    {
        var queue = NewQueue();
        for (var i = 0; i < ReportQueue.MaxReports; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            queue.Enqueue("r" + i);
        }

        var everything = queue.Pending(1000);
        var wins = new ConcurrentBag<string>();
        void Compete(ReportQueue myQueue)
        {
            foreach (var file in everything)
            {
                if (myQueue.TryClaim(file) != null)
                {
                    wins.Add(file);
                }
            }
        }

        Parallel.Invoke(() => Compete(NewQueue()), () => Compete(NewQueue()), () => Compete(NewQueue()));

        Assert.Equal(ReportQueue.MaxReports, wins.Count);
        Assert.Equal(ReportQueue.MaxReports, wins.Distinct().Count());
    }
}
