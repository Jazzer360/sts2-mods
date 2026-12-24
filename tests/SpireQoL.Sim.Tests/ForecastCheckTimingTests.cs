using SpireQoL.Diagnostics;
using Xunit;
using Check = SpireQoL.Diagnostics.ForecastCheckTiming.Check;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// When the forecast audit holds a frozen turn to what happened (decision #565), played frame by frame as 2.0.1's reports #507 and #516 had it. A
/// check that runs early compares a teammate's HP lost before the enemies' hits on them land (forecast 14, actual 0).
/// </summary>
public class ForecastCheckTimingTests
{
    [Fact]
    public void YourDeathMidTurnWithATeammateAliveWaitsForTheNextTurn()
    {
        // #516: the Queen's five hits on each player, your teammate first; her third on you killed you. Her last two land on your teammate after it,
        // so the check waits for the players' next turn (turn 11), and holds you to your death then.
        var timing = new ForecastCheckTiming();
        timing.Froze();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turns: 10, frozenTurns: 10));
        timing.OnYouDied();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turns: 10, frozenTurns: 10));
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turns: 11, frozenTurns: 10));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: true, playerTurn: true, turns: 11, frozenTurns: 10));
        Assert.True(timing.YouDied);
    }

    [Fact]
    public void DeadAllTurnTheCheckWaitsForTheEnemyTurn()
    {
        // #507: dead since turn 11, your teammate playing turn 12. The death was before the freeze, so it isn't this turn's: no check the frame after
        // the freeze (2.0.1 checked there, with nothing in its window), and none at your death.
        var timing = new ForecastCheckTiming();
        timing.OnYouDied();
        timing.Froze();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turns: 12, frozenTurns: 12));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: true, playerTurn: true, turns: 13, frozenTurns: 12));
        Assert.False(timing.YouDied);
    }

    [Fact]
    public void YourDeathWithNoTeammateAliveIsCheckedAtOnce()
    {
        // Alone (or your teammates dead too): the fight ends with you, so what happened up to your death is checked as it comes.
        var timing = new ForecastCheckTiming();
        timing.Froze();
        timing.OnYouDied();
        Assert.Equal(Check.AtYourDeath, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turns: 4, frozenTurns: 4));
        Assert.Equal(Check.NotYet, timing.Due(frozen: false, teammateAlive: false, playerTurn: false, turns: 4, frozenTurns: 4));
    }

    [Fact]
    public void ADeathHeldBackIsNoDeath()
    {
        // Lizard Tail or Fairy in a Bottle: the game's Died event never comes, and a revive takes a death back.
        var timing = new ForecastCheckTiming();
        timing.Froze();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turns: 4, frozenTurns: 4));
        timing.OnYouDied();
        timing.OnYouRevived();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turns: 4, frozenTurns: 4));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: false, playerTurn: true, turns: 5, frozenTurns: 4));
    }

    [Fact]
    public void ATeammatesExtraTurnIsCheckedAsItStarts()
    {
        // Two players on their turn 4 as it ended (8 in all): a teammate's Extra Turn raises theirs alone (CombatManager.SwitchSides), so yours stays 4 and the
        // turn's end is held as their extra turn starts, before the next freeze takes its place (decision #912).
        var timing = new ForecastCheckTiming();
        timing.Froze();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turns: 9, frozenTurns: 8)); // its number is up, its phase not yet
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: true, playerTurn: true, turns: 9, frozenTurns: 8));
    }
}
