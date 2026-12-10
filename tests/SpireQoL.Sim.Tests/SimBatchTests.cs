using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's simulations together (SimBatch): complete the moment every search is, as the frame's wait sees it. A Task.WhenAll of the
/// jobs completed a moment later on a thread-pool continuation, so a card read right after the wait could count as still exploring
/// (the "tabs shown: simulation still exploring" skips on searches of 0.1 ms, found in the dev dashboard).
/// </summary>
public class SimBatchTests
{
    private static SimState Board()
    {
        var state = new SimState();
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E", Hp = 20, Hits = new() { 5 } });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "F", Hp = 12, Hits = new() { 3 } });
        return state;
    }

    /// <summary>
    /// How long an ask may take, in ms (decision #711): an ask reads its jobs' flags and cancels them, with no wait of any kind, so this bounds a wait, not
    /// the work. The play check's wait that SimBatch.Ask replaced was 2 s (decision #677): half of it still fails that, and a machine's load (decision
    /// #708: times that failed beside another suite) doesn't reach it, as it could 100 ms. Without a clock a timed wait can't be told from none: a search
    /// that outlives the wait answers the same either way.
    /// </summary>
    private const long NeverWaits = 1_000;

    private static SimPlay Strike(int target) => new() { HitTarget = SimPlay.Target.Single, TargetId = target, Hits = 1, HitDamage = { [0] = 6, [1] = 6 } };

    [Fact]
    public void CompleteTheMomentEveryJobIs()
    {
        // The frame's wait (SimWait.All) wakes the moment the jobs are done; the batch must agree right then, every time. Polled in a
        // tight loop on this thread so it wakes as fast (SpinWait.SpinUntil backs off into sleeps, long enough for any WhenAll to catch up).
        for (var i = 0; i < 200; i++)
        {
            var batch = new SimBatch(new[] { 0, 1 }.Select(target => SimJob.Start(SimSearch.Of(Board(), Strike(target)), "batch test")).ToArray());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // Up to a minute (as the catalog's waits on a search): the searches queue behind the other tests' on the shared workers; a hang still fails.
            while (!batch.Jobs.All(job => job.Ready.IsCompleted)) Assert.True(clock.ElapsedMilliseconds < 60_000, "the searches never finished");
            Assert.True(batch.IsCompleted, $"pending right after its jobs were done (run {i})");
            Assert.Null(batch.Fault);
            Assert.All(batch.Latest, outcome => Assert.NotNull(outcome));
        }
    }

    [Fact]
    public async Task ASearchCountsTheMemoryItAllocatedOnItsThread()
    {
        // The dev dashboard's searches line (decision #172): the frame's own counts can't see a worker thread's memory.
        var before = SimJob.AllocatedBytes;
        var job = SimJob.Start(SimSearch.Of(Board(), Strike(target: 0)), "memory test");
        // Up to a minute: the search queues behind the other tests' on the shared workers; one that never finishes still fails (a timeout).
        await job.Ready.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(SpinWait.SpinUntil(() => SimJob.AllocatedBytes > before, TimeSpan.FromSeconds(60)), "no memory counted for the search");
    }

    [Fact]
    public async Task ALateReaderNeverWaitsAndItsLastAskStopsTheSearch()
    {
        // The play check finishing a prediction whose search outlived the play (decision #677): it waited two seconds on the game's thread once 600
        // frames had passed or as the fight's log went (the 2 s freezes after The Fool's and The Devil's plays, 2026-12-08 dev review). It asks without
        // waiting, and its last ask stops the search, pinned or not. The Devil's report's search runs for seconds (SimPerformanceTests).
        var (state, play) = SimPerformanceTests.CapCase("the-devil-work-cap.json");
        var job = SimJob.Start(SimSearch.Of(state, play), "late reader test");
        job.Pinned = true; // the shown-tabs check's searches are pinned past the board's change
        var batch = new SimBatch(new[] { job });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(SimBatch.LateAsk.Running, batch.Ask(last: false));
        Assert.False(job.Cancelled);
        Assert.Equal(SimBatch.LateAsk.Stopped, batch.Ask(last: true));
        Assert.True(clock.ElapsedMilliseconds < NeverWaits, $"the asks took {clock.ElapsedMilliseconds} ms");
        Assert.True(job.Cancelled);
        Assert.False(job.Pinned);
        // Stopped at its next step: it never finishes (nobody reads it).
        Assert.NotSame(job.Ready, await Task.WhenAny(job.Ready, Task.Delay(millisecondsDelay: 500)));
    }

    [Fact]
    public async Task ASearchStoppedBeforeItWasOverIsSaidAtOnce()
    {
        // Round 162's concern (decision #680): a search cancelled meanwhile never finishes (its Ready never completes), and the play check asked about
        // it on every frame until its last ask, 3,600 frames on (about a minute), before counting the play as pending. The batch says it at once, and
        // stops its other searches, pinned or not: nobody reads them.
        var (state, play) = SimPerformanceTests.CapCase("the-devil-work-cap.json");
        var stopped = SimJob.Start(SimSearch.Of(state, play), "stopped search test");
        var other = SimJob.Start(SimSearch.Of(state, play), "stopped search test, other");
        other.Pinned = true;
        var batch = new SimBatch(new[] { stopped, other });
        Assert.Equal(SimBatch.LateAsk.Running, batch.Ask(last: false));
        stopped.Cancel();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(SimBatch.LateAsk.Stopped, batch.Ask(last: false));
        Assert.True(clock.ElapsedMilliseconds < NeverWaits, $"the ask took {clock.ElapsedMilliseconds} ms");
        Assert.True(other.Cancelled);
        Assert.False(other.Pinned);
        Assert.Equal(SimBatch.LateAsk.Stopped, batch.Ask(last: false));
        Assert.NotSame(other.Ready, await Task.WhenAny(other.Ready, Task.Delay(millisecondsDelay: 500)));
    }

    [Fact]
    public async Task ASearchOverIsDoneWhateverTheAsk()
    {
        // Over before it was asked: read, never stopped, the last ask included (a cancel after it's over changes nothing).
        var job = SimJob.Start(SimSearch.Of(Board(), Strike(target: 0)), "done search test");
        await job.Ready.WaitAsync(TimeSpan.FromSeconds(60));
        var batch = new SimBatch(new[] { job });
        Assert.Equal(SimBatch.LateAsk.Done, batch.Ask(last: false));
        Assert.Equal(SimBatch.LateAsk.Done, batch.Ask(last: true));
        Assert.False(job.Cancelled);
        job.Cancel();
        Assert.Equal(SimBatch.LateAsk.Done, batch.Ask(last: false));
    }

    [Fact]
    public void NotCompleteWhileAJobIsRunning()
    {
        var job = SimJob.Start(SimSearch.Of(Board(), Strike(target: 0)), "batch test cancelled");
        job.Cancel(); // a cancelled job never completes (nobody reads it)
        var batch = new SimBatch(new[] { job });
        // The search may have ended on its worker before the cancel reached it: then it's done, and so is the batch. Either way the
        // batch says what its job says.
        SpinWait.SpinUntil(() => job.Ready.IsCompleted, TimeSpan.FromMilliseconds(500));
        Assert.Equal(job.Finished, batch.IsCompleted);
    }
}
