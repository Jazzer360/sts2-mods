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
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turnNumber: 10, frozenTurn: 10));
        timing.OnYouDied();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turnNumber: 10, frozenTurn: 10));
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turnNumber: 11, frozenTurn: 10));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: true, playerTurn: true, turnNumber: 11, frozenTurn: 10));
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
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: true, playerTurn: false, turnNumber: 12, frozenTurn: 12));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: true, playerTurn: true, turnNumber: 13, frozenTurn: 12));
        Assert.False(timing.YouDied);
    }

    [Fact]
    public void YourDeathWithNoTeammateAliveIsCheckedAtOnce()
    {
        // Alone (or your teammates dead too): the fight ends with you, so what happened up to your death is checked as it comes.
        var timing = new ForecastCheckTiming();
        timing.Froze();
        timing.OnYouDied();
        Assert.Equal(Check.AtYourDeath, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turnNumber: 4, frozenTurn: 4));
        Assert.Equal(Check.NotYet, timing.Due(frozen: false, teammateAlive: false, playerTurn: false, turnNumber: 4, frozenTurn: 4));
    }

    [Fact]
    public void ADeathHeldBackIsNoDeath()
    {
        // Lizard Tail or Fairy in a Bottle: the game's Died event never comes, and a revive takes a death back.
        var timing = new ForecastCheckTiming();
        timing.Froze();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turnNumber: 4, frozenTurn: 4));
        timing.OnYouDied();
        timing.OnYouRevived();
        Assert.Equal(Check.NotYet, timing.Due(frozen: true, teammateAlive: false, playerTurn: false, turnNumber: 4, frozenTurn: 4));
        Assert.Equal(Check.AtTheNextTurn, timing.Due(frozen: true, teammateAlive: false, playerTurn: true, turnNumber: 5, frozenTurn: 4));
    }
}
