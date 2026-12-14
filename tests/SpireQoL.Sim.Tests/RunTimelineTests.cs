using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Whether the run went back (decision #854), played frame by frame: the same run (its start time) with a floor or fights over lower than seen, or going
/// on in another state after it ended, is a restore through the menu (a mod's rewind or restart: 2.0.1's reports #542 and #618 came from a player with
/// Rewind and QuickRestart), and stays so until it passes the furthest floor seen. A run played as the game plays it never is, its own continue from the
/// menu included.
/// </summary>
public class RunTimelineTests
{
    private const long StartTime = 1_765_000_000;

    /// <summary>A run's frames from one floor to another in one state, <paramref name="framesAFloor"/> frames a floor, a fight won on each.</summary>
    private static bool PlayFloors(RunTimeline timeline, object state, int fromFloor, int toFloor, ref int fightsOver, int framesAFloor = 5, long run = StartTime)
    {
        var wentBack = false;
        for (var floor = fromFloor; floor <= toFloor; floor++)
        {
            for (var frame = 0; frame < framesAFloor; frame++) wentBack |= timeline.Observe(state, run, floor, fightsOver, ended: false);
            fightsOver++;
            wentBack |= timeline.Observe(state, run, floor, fightsOver, ended: false);
        }
        return wentBack;
    }

    [Fact]
    public void ARunPlayedThroughNeverWentBack()
    {
        // Floors one after another across its acts (the floor counts on through an act's change: the earlier acts' points and this act's), a fight won
        // on each, frames on end at each (a map, a fight's turns, a reward screen).
        var timeline = new RunTimeline();
        var state = new object();
        var fightsOver = 0;
        Assert.False(PlayFloors(timeline, state, fromFloor: 1, toFloor: 48, ref fightsOver, framesAFloor: 20));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ARunContinuedFromTheMenuWhereItsSaveIsNeverWentBack()
    {
        // The game's own continue: another state for the same run (its start time from the save), at the floor and fights over it left with. Its save is
        // at the room's entry, so a fight left mid-way starts again from its first round; at its win, so a reward screen comes again; quitting on a new
        // act's map loads the last act's boss room, the same floor counted. None lowers what's seen.
        var timeline = new RunTimeline();
        var fightsOver = 0;
        PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 9, ref fightsOver);
        for (var load = 0; load < 3; load++)
        {
            var loaded = new object();
            for (var frame = 0; frame < 10; frame++) Assert.False(timeline.Observe(loaded, run: StartTime, floor: 9, fightsOver, ended: false));
        }
        Assert.False(PlayFloors(timeline, new object(), fromFloor: 10, toFloor: 14, ref fightsOver));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ANewRunStartsOverWhetherTheLastWasAbandonedLostOrLeft()
    {
        // Another start time is another run: its floor 1 and no fights over are its own, not lower than the last run's. Abandoning or losing ends the
        // last one (every player dead), which a new run doesn't go on from.
        var timeline = new RunTimeline();
        var fightsOver = 0;
        var lost = new object();
        PlayFloors(timeline, lost, fromFloor: 1, toFloor: 20, ref fightsOver);
        Assert.False(timeline.Observe(lost, run: StartTime, floor: 20, fightsOver, ended: true));
        fightsOver = 0;
        Assert.False(PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 3, ref fightsOver, run: StartTime + 4000));
        fightsOver = 0;
        Assert.False(PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 2, ref fightsOver, run: StartTime + 9000));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void MultiplayerReloadsAndTeammatesDeathsNeverWentBack()
    {
        // A teammate dead while you're alive isn't the run's end; a client joining a loaded run reads the host's start time, another than its own new
        // run's: a run of its own, started over, never one that went back.
        var timeline = new RunTimeline();
        var fightsOver = 0;
        PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 12, ref fightsOver);
        Assert.False(timeline.Observe(new object(), run: StartTime - 2, floor: 12, fightsOver, ended: false));
        Assert.False(PlayFloors(timeline, new object(), fromFloor: 12, toFloor: 15, ref fightsOver, run: StartTime - 2));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ADeathUndoneInItsOwnStateIsntAnEnd()
    {
        // Fairy in a Bottle: every player at 0 HP for some frames, then brought back in the same state. A later continue from the menu isn't a run going
        // on after it ended.
        var timeline = new RunTimeline();
        var state = new object();
        var fightsOver = 0;
        PlayFloors(timeline, state, fromFloor: 1, toFloor: 6, ref fightsOver);
        Assert.False(timeline.Observe(state, run: StartTime, floor: 7, fightsOver, ended: true));
        Assert.False(timeline.Observe(state, run: StartTime, floor: 7, fightsOver, ended: false));
        Assert.False(timeline.Observe(new object(), run: StartTime, floor: 7, fightsOver, ended: false));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void AFloorLowerThanSeenWentBackUntilItPassesTheFurthest()
    {
        // A restore of a save from floors back: the floors replayed stop their checks, and the first floor past the furthest seen starts over.
        var timeline = new RunTimeline();
        var fightsOver = 0;
        PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 10, ref fightsOver);
        var restored = new object();
        fightsOver = 7;
        Assert.True(timeline.Observe(restored, run: StartTime, floor: 8, fightsOver, ended: false));
        Assert.Contains("floor went from 10 to 8", timeline.WentBack, StringComparison.Ordinal);
        // Said once, kept through the floors replayed (the same floor reached again included).
        Assert.False(PlayFloors(timeline, restored, fromFloor: 8, toFloor: 10, ref fightsOver));
        Assert.NotNull(timeline.WentBack);
        Assert.False(timeline.Observe(restored, run: StartTime, floor: 11, fightsOver, ended: false));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void AFightWonThenRestoredToItsStartWentBack()
    {
        // A rewind from the reward screen into the fight it won: its save is at the room's entry, so its turns taken are gone, the floor the same. The
        // replayed fight and its rewards stop their checks; the next floor starts over.
        var timeline = new RunTimeline();
        var fightsOver = 0;
        PlayFloors(timeline, new object(), fromFloor: 1, toFloor: 9, ref fightsOver);
        var restored = new object();
        Assert.True(timeline.Observe(restored, run: StartTime, floor: 9, fightsOver - 1, ended: false));
        Assert.Contains("fights over went from 9 to 8", timeline.WentBack, StringComparison.Ordinal);
        Assert.False(timeline.Observe(restored, run: StartTime, floor: 9, fightsOver, ended: false));
        Assert.NotNull(timeline.WentBack);
        Assert.False(timeline.Observe(restored, run: StartTime, floor: 10, fightsOver, ended: false));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ARunGoingOnAfterItEndedWentBack()
    {
        // #542's kind: the run lost in a fight (every player dead, its save deleted), then the same run again in another state, alive at that fight's
        // start: a restart after the end. The fight replayed stops its checks until the next floor.
        var timeline = new RunTimeline();
        var dying = new object();
        var fightsOver = 0;
        PlayFloors(timeline, dying, fromFloor: 1, toFloor: 14, ref fightsOver);
        Assert.False(timeline.Observe(dying, run: StartTime, floor: 15, fightsOver + 1, ended: true));
        var restarted = new object();
        Assert.True(timeline.Observe(restarted, run: StartTime, floor: 15, fightsOver, ended: false));
        Assert.Contains("went on after it ended", timeline.WentBack, StringComparison.Ordinal);
        Assert.False(timeline.Observe(restarted, run: StartTime, floor: 16, fightsOver + 1, ended: false));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ARunWhoseStartTimeCantBeReadNeverWentBack()
    {
        // Without its start time a load can't be told from a new run: each state is a run of its own.
        var timeline = new RunTimeline();
        Assert.False(timeline.Observe(new object(), run: null, floor: 20, fightsOver: 15, ended: false));
        Assert.False(timeline.Observe(new object(), run: null, floor: 3, fightsOver: 1, ended: false));
        Assert.Null(timeline.WentBack);
    }
}
