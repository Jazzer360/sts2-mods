using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your turn's end inside a play's action (decision #569), played through as a dev review's Void Form+ had it (Regent against the Entomancer, four
/// reports from one play): its PlayerCmd.EndTurn let the turn's end run before the play's action finished, on the players' side still, and the play
/// check held Plating's flash and its 3 block, and the board with that block, to the play.
/// </summary>
public class TurnEndInPlayTests
{
    [Fact]
    public void VoidFormsTurnEndIsntThePlays()
    {
        // The play starts on your turn, nothing of the turn's end running.
        var turnEnd = new TurnEndInPlay(TurnEndInPlay.Running(playersSide: true, phaseOne: false, phaseTwo: false));
        // Its own entries (VoidFormPower +2, the play finished, Monologue's Strength) are its.
        Assert.True(turnEnd.IsThePlays(running: false));
        Assert.True(turnEnd.IsThePlays(running: false));
        // The turn end's first phase (CombatManager.EndingPlayerTurnPhaseOne): Plating's flash and block aren't, nor is anything after them.
        Assert.False(turnEnd.IsThePlays(TurnEndInPlay.Running(playersSide: true, phaseOne: true, phaseTwo: false)));
        Assert.False(turnEnd.IsThePlays(running: false));
        // As the action finishes between the two phases (neither flag set, the side still the players'), the state is the turn end's.
        Assert.True(turnEnd.StateIsTheTurnEnds(playersSide: true, running: false));
    }

    [Fact]
    public void APlayWhoseActionFinishesBeforeTheTurnEndIsHeldToItsState()
    {
        // A play with no turn's end inside it: its state after is its own, as before.
        var turnEnd = new TurnEndInPlay(running: false);
        Assert.True(turnEnd.IsThePlays(running: false));
        Assert.False(turnEnd.StateIsTheTurnEnds(playersSide: true, running: false));
        // Finishing with the turn end's phase already running (End Turn pressed as it resolved, nothing logged since) isn't.
        Assert.True(turnEnd.StateIsTheTurnEnds(playersSide: true, running: true));
        // On the enemies' side (decision #126), never.
        Assert.True(new TurnEndInPlay(running: false).StateIsTheTurnEnds(playersSide: false, running: true));
    }

    [Fact]
    public void ACardTheTurnsEndAutoPlaysKeepsWhatItDoes()
    {
        // A card auto-played in the turn end's first phase (its auto-play phase) began inside it: its entries and its state after are its own.
        var turnEnd = new TurnEndInPlay(TurnEndInPlay.Running(playersSide: true, phaseOne: true, phaseTwo: false));
        Assert.True(turnEnd.IsThePlays(running: true));
        Assert.False(turnEnd.StateIsTheTurnEnds(playersSide: true, running: true));
        Assert.False(turnEnd.Came);
    }
}
