using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Whether the fight's state went back (decision #852), played frame by frame: a round lower than one seen, a history shorter than seen, or another
/// fight's state with no frame out of a fight between is a restore of an earlier point (2.0.1's reports #542, #548, #550 to #552: a player with Rewind
/// and QuickRestart), and a fight played as the game plays it never is.
/// </summary>
public class FightTimelineTests
{
    /// <summary>A fight played from its start: each round's frames as its history grows, <paramref name="framesARound"/> frames a round.</summary>
    private static bool PlayRounds(FightTimeline timeline, object fight, int fromRound, int toRound, int framesARound, ref int history, int entriesAFrame)
    {
        var wentBack = false;
        for (var round = fromRound; round <= toRound; round++)
            for (var frame = 0; frame < framesARound; frame++)
            {
                wentBack |= timeline.Observe(fight, round, history);
                history += entriesAFrame;
            }
        return wentBack;
    }

    [Fact]
    public void AFightPlayedAsTheGamePlaysItNeverWentBack()
    {
        // Its round 1 from its state's making, counting up; its history growing, or still for frames on end (an idle hand, the enemies' turn).
        var timeline = new FightTimeline();
        var fight = new object();
        var history = 0;
        Assert.False(PlayRounds(timeline, fight, fromRound: 1, toRound: 12, framesARound: 30, ref history, entriesAFrame: 0));
        Assert.False(PlayRounds(timeline, fight, fromRound: 12, toRound: 20, framesARound: 30, ref history, entriesAFrame: 2));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void TeammatesTurnsInOneRoundNeverWentBack()
    {
        // Multiplayer: every player's turn and the enemies' share a round (CombatState.RoundNumber counts rounds, not turns) and one history, which
        // grows through each of them in turn; the round stays put across them.
        var timeline = new FightTimeline();
        var fight = new object();
        var history = 0;
        for (var round = 1; round <= 6; round++)
            foreach (var entriesThisTurn in new[] { 7, 0, 12, 5 })
                for (var frame = 0; frame < 10; frame++)
                {
                    Assert.False(timeline.Observe(fight, round, history));
                    if (frame == 0) history += entriesThisTurn;
                }
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ANewFightAfterAFrameOutOfOneStartsOver()
    {
        // The game clears its history as a fight ends (CombatManager's History.Clear, with no fight in progress) and makes the next one's state at round 1:
        // the frames out of a fight between (the rewards, the map) start it over, so the next fight's round 1 and empty history went back from nothing.
        var timeline = new FightTimeline();
        var history = 0;
        PlayRounds(timeline, new object(), fromRound: 1, toRound: 9, framesARound: 5, ref history, entriesAFrame: 3);
        timeline.OutOfFight();
        timeline.OutOfFight();
        history = 0;
        Assert.False(PlayRounds(timeline, new object(), fromRound: 1, toRound: 3, framesARound: 5, ref history, entriesAFrame: 3));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void AFightFirstSeenPastItsStartHasNothingToGoBackFrom()
    {
        // The mod loaded mid-fight: its first frame is round 4 with a history already long, and nothing seen before it.
        var timeline = new FightTimeline();
        var fight = new object();
        Assert.False(timeline.Observe(fight, round: 4, historyCount: 180));
        Assert.False(timeline.Observe(fight, round: 4, historyCount: 181));
        Assert.Null(timeline.WentBack);
    }

    [Fact]
    public void ARoundLowerThanOneSeenWentBack()
    {
        // #550 to #552: the Decimillipede's turn-4 moves were each segment's turn-2 ones. The round set back on the fight's own state, its history as long.
        var timeline = new FightTimeline();
        var fight = new object();
        var history = 0;
        PlayRounds(timeline, fight, fromRound: 1, toRound: 4, framesARound: 3, ref history, entriesAFrame: 4);
        Assert.True(timeline.Observe(fight, round: 2, history));
        Assert.Contains("round went from 4 to 2", timeline.WentBack, StringComparison.Ordinal);
        // Said once, and kept for the rest of the fight, whatever it shows after.
        Assert.False(timeline.Observe(fight, round: 5, history + 50));
        Assert.NotNull(timeline.WentBack);
        // Out of the fight, the next starts over.
        timeline.OutOfFight();
        Assert.Null(timeline.WentBack);
        Assert.False(timeline.Observe(new object(), round: 1, historyCount: 0));
    }

    [Fact]
    public void AHistoryShorterThanSeenWentBack()
    {
        // #548: the Chomper's history ended on your turn 3 with its enemy turn 3 gone, at a round already seen: the entries taken back are the restore.
        var timeline = new FightTimeline();
        var fight = new object();
        Assert.False(timeline.Observe(fight, round: 3, historyCount: 120));
        Assert.False(timeline.Observe(fight, round: 4, historyCount: 131));
        Assert.True(timeline.Observe(fight, round: 4, historyCount: 117));
        Assert.Contains("history went from 131 entries to 117", timeline.WentBack, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherFightsStateWithNoFrameOutOfOneWentBack()
    {
        // #542: the fight past turn 5, then its turn 1 again: a restart that makes the fight's state anew, its round 1 and history empty, with no frame
        // out of a fight between. Even one replayed past where it was in a single frame (its round and history no lower) is another fight's state.
        var timeline = new FightTimeline();
        var history = 0;
        PlayRounds(timeline, new object(), fromRound: 1, toRound: 6, framesARound: 4, ref history, entriesAFrame: 5);
        Assert.True(timeline.Observe(new object(), round: 1, historyCount: 0));
        Assert.Contains("another fight's state", timeline.WentBack, StringComparison.Ordinal);
        var replayed = new FightTimeline();
        var replayedHistory = 0;
        PlayRounds(replayed, new object(), fromRound: 1, toRound: 3, framesARound: 2, ref replayedHistory, entriesAFrame: 5);
        Assert.True(replayed.Observe(new object(), round: 3, replayedHistory + 10));
    }
}
