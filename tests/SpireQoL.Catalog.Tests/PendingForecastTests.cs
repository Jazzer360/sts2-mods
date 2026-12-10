using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using SpireQoL.Combat;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #747: the forecast check freezes your turn's forecast as the turn ends, and skipped the turn when the board had changed on its last frame and
/// the forecast's search had no result yet ("the forecast was still on its way as the turn ended"). It now freezes that search as a pending forecast
/// (TurnEndModel.Pending: the board it was read from and its search, no outcome) and builds the forecast from it once the search has a result, as a play
/// check finishes a search that outlived its play (decision #298). The audit's own frames (ForecastAudit.OnFrame) read the game; these hold the model.
/// </summary>
public class PendingForecastTests
{
    /// <summary>An enemy hitting you twice for 9 with nothing in the way: 18 HP lost whatever happens.</summary>
    private static SimState Board()
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 40, Hits = new() { 9, 9 }, IntendsToAttack = true });
        return state;
    }

    private static TurnEndModel.ForecastStart StartOf(SimState state, SimJob job) =>
        new(state, state.FullKey(), state, state.FullKey(), new Dictionary<Creature, int>(), Array.Empty<Player>(), MyHp: 50, Probe: 1, job, Reused: null);

    [Fact]
    public void AForecastFrozenWhileItsSearchHadNoResultIsBuiltFromItOnceItHasOne()
    {
        var state = Board();
        var job = SimJob.Start(SimSearch.Of(state), "pending forecast test");
        var pending = TurnEndModel.PendingFrom(StartOf(state, job));
        // Frozen with no outcome: the board and the search, nothing shown from it.
        Assert.True(pending.IsPending);
        Assert.Empty(pending.Outcome.Branches);
        Assert.Same(state, pending.FullState);

        Assert.True(SimJob.WaitAll(new[] { job.Ready }, milliseconds: 60_000));
        // The check, once the enemy turn is over: the forecast from its own search, what a forecast with a result as the turn ended would have been.
        var frozen = pending.FullFrom(job);
        Assert.NotNull(frozen);
        Assert.False(frozen!.IsPending);
        Assert.Same(job.Latest, frozen.Outcome);
        Assert.Equal(18, frozen.Taken);
        Assert.Equal(18, frozen.TakenMin);
        Assert.Empty(frozen.TeammateView);
        var refreshed = pending.Refreshed();
        Assert.False(refreshed.IsPending);
        Assert.Equal(18, refreshed.Taken);
    }

    [Fact]
    public void ASinglePlayerPendingForecastsFullSearchIsItsOwn()
    {
        // No teammate's hand left out: the forecast with teammates' hands is the same search, not a second one of the same board.
        var state = Board();
        var job = SimJob.Start(SimSearch.Of(state), "pending forecast test");
        Assert.True(SimJob.WaitAll(new[] { job.Ready }, milliseconds: 60_000));
        var pending = TurnEndModel.PendingFrom(StartOf(state, job));
        var full = pending.Full;
        Assert.Same(job, pending.PendingFull);
        Assert.NotNull(full);
        Assert.Same(job.Latest, full!.Outcome);
        Assert.Equal(18, full.Taken);
    }

    [Fact]
    public void ThePendingForecastOfTheSameBoardAndSearchIsKept()
    {
        // Asked on every frame of your turn while the search runs: the same object, no garbage on the waiting frames.
        var state = Board();
        var job = SimJob.Start(SimSearch.Of(state), "pending forecast test");
        var start = StartOf(state, job);
        var pending = TurnEndModel.PendingFrom(start);
        Assert.Same(pending, TurnEndModel.PendingFrom(start, last: pending));
        var perCall = PerFrameMemoryTests.BytesPerCall(() => TurnEndModel.PendingFrom(start, last: pending));
        Assert.True(perCall == 0, $"{perCall} bytes a frame");
        // Another board's search: another pending forecast.
        var other = Board();
        other.You.Hp = 40;
        var otherJob = SimJob.Start(SimSearch.Of(other), "pending forecast test");
        Assert.NotSame(pending, TurnEndModel.PendingFrom(StartOf(other, otherJob), last: pending));
        // A forecast with a result is never taken for a pending one.
        Assert.True(SimJob.WaitAll(new[] { job.Ready }, milliseconds: 60_000));
        var finished = pending.FullFrom(job)!;
        Assert.NotSame(finished, TurnEndModel.PendingFrom(start, last: finished));
        Assert.True(SimJob.WaitAll(new[] { job.Ready, otherJob.Ready }, milliseconds: 60_000));
    }
}
