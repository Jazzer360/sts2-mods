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

    /// <summary>
    /// Task.WaitAll itself: a search that finishes while the wait is under way is waited for, and one that fails counts as finished. Each search is
    /// finished by a thread of its own once this thread is blocked in the wait (decision #708): a Task.Delay or a Task.Run needs the thread pool to
    /// finish it, and with four test suites run side by side the pool was starved past the 5 s budget (two of four runs failed). The wait's own
    /// continuation runs on the finishing thread, so nothing here waits on the pool.
    /// </summary>
    [Fact]
    public void TheGamesWaitEndsWhenTheSearchDoes()
    {
        var search = new TaskCompletionSource<bool>();
        var finisher = FinishOnceWaiting(Thread.CurrentThread, () => search.SetResult(true));
        Assert.True(SimJob.WaitAll(new[] { search.Task }, milliseconds: 60_000));
        finisher.Join();
        var failing = new TaskCompletionSource<bool>();
        finisher = FinishOnceWaiting(Thread.CurrentThread, () => failing.SetException(new InvalidOperationException("failed")));
        Assert.True(SimJob.WaitAll(new Task[] { failing.Task }, milliseconds: 60_000));
        finisher.Join();
        Assert.False(SimJob.WaitAll(new[] { new TaskCompletionSource<bool>().Task }, milliseconds: 0));
    }

    /// <summary>A thread of its own that runs <paramref name="finish"/> once <paramref name="waiter"/> is blocked (in the wait), or after a second.</summary>
    private static Thread FinishOnceWaiting(Thread waiter, Action finish)
    {
        var thread = new Thread(() =>
        {
            var clock = Stopwatch.StartNew();
            Thread.Sleep(millisecondsTimeout: 5); // past Thread.Start's own wait for this thread to begin
            while ((waiter.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 && clock.ElapsedMilliseconds < 1_000) Thread.Sleep(millisecondsTimeout: 1);
            finish();
        }) { IsBackground = true };
        thread.Start();
        return thread;
    }
}
