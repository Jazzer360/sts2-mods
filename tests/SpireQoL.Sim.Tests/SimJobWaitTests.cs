using System.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The frame's wait for searches is held to its budget by a Stopwatch (decision #582): Task.WaitAll measures its timeout on the system's tick count
/// and could give up after 0.03 ms of an 8 ms wait (the 2026-12-04 dev stream's Defend, whose search took 0.29 ms). The wait it calls stands in here
/// for Task.WaitAll, returning early as it could.
/// </summary>
public class SimJobWaitTests
{
    [Fact]
    public void AWaitThatEndsEarlyWaitsAgainForWhatIsLeft()
    {
        var search = new TaskCompletionSource<bool>();
        var timeouts = new List<int>();
        var done = SimJob.WaitAll(new[] { search.Task }, milliseconds: 8_000, wait: (tasks, timeout) =>
        {
            timeouts.Add(timeout);
            // The first wait gives up at once (a tick passed in its spin); the search finishes during the second.
            if (timeouts.Count == 2) search.SetResult(true);
            return search.Task.IsCompleted;
        });
        Assert.True(done);
        Assert.Equal(2, timeouts.Count);
        Assert.All(timeouts, timeout => Assert.InRange(timeout, 1, 8_000));
    }

    [Fact]
    public void ASearchThatNeverEndsIsWaitedForTheWholeBudget()
    {
        var never = new TaskCompletionSource<bool>();
        var calls = 0;
        var clock = Stopwatch.StartNew();
        var done = SimJob.WaitAll(new[] { never.Task }, milliseconds: 20, wait: (tasks, timeout) =>
        {
            calls++;
            return false;
        });
        Assert.False(done);
        Assert.True(clock.ElapsedMilliseconds >= 20, $"gave up after {clock.Elapsed.TotalMilliseconds:F3} ms");
        Assert.True(calls > 1);
    }

    [Fact]
    public void FinishedSearchesAreNotWaitedFor()
    {
        var calls = 0;
        Assert.True(SimJob.WaitAll(new[] { Task.CompletedTask, Task.FromException(new InvalidOperationException("failed")) }, milliseconds: 8,
            wait: (tasks, timeout) => { calls++; return false; }));
        Assert.Equal(0, calls);
        Assert.True(SimJob.WaitAll(Array.Empty<Task>(), milliseconds: 0));
    }

    [Fact]
    public void TheGamesWaitEndsWhenTheSearchDoes()
    {
        // Task.WaitAll itself: a search that finishes after a few milliseconds is waited for, and one that fails counts as finished.
        var search = Task.Delay(millisecondsDelay: 5);
        Assert.True(SimJob.WaitAll(new[] { search }, milliseconds: 5_000));
        var failing = Task.Run(async () => { await Task.Delay(millisecondsDelay: 2); throw new InvalidOperationException("failed"); });
        Assert.True(SimJob.WaitAll(new Task[] { failing }, milliseconds: 5_000));
        Assert.False(SimJob.WaitAll(new[] { new TaskCompletionSource<bool>().Task }, milliseconds: 0));
    }
}
