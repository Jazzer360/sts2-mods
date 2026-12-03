namespace SpireQoL.Sim.Models;

// Relics that act on your plays and card events (decompile v0.113.1). Amount: the relic's counter; Data bit 1: armed (unused
// this combat or turn, RelicCountersFeature.IsArmed), unless a model says otherwise.

// ---- giving up a relic's bonus (crossed tabs): Art of War's and Ripple Basin's are read from their code (decision #239); Pocketwatch's, Pael's Tears'
// and Pael's Eye's are read from their code, judged on the turn's outcome (decisions #483 to #486).

// Biiig Hug is read from its code (ReadModel, decision #257).

// ---- used up by a play

// Burning Sticks is read from its code (ReadModel, decision #252). Unsettling Lamp is read from its code (ReadModel, decision #494: the card a power
// application names as its cardSource kept, the powers it doubled kept by class).

// ---- on play: Chemical X is read from its code (ReadModel, decision #489: an X pass that changes the X of the card played acts on that play).

/// <summary>
/// UnceasingTop.AfterHandEmptied: a draw (CardPileCmd.Draw) when a play or a potion leaves your hand empty (SimEngine.HandEmptied tells it where the
/// game's CombatManager.CheckForEmptyHand runs: decision #436), in your turn's auto-pre-play, play and auto-post-play phases (IsValidPhase: Stampede's
/// plays at the end of your turn count, the turn's end's own steps don't). The card it draws is drawn, with what reacts to draws. Its code reads whole
/// (HookFact.TurnPhase) and gives the same on 300 generated fights (Cases/unceasing-top-parity.txt) but for its tab, which read from its code is a draw
/// tab with its count (decision #132), this one's a plain one: kept for that (docs/TRACKER.md).
/// </summary>
public sealed class UnceasingTop : RelicProc
{
    public override IEnumerable<SimState> AfterHandEmptied(SimState state, int owner, int player) =>
        player == owner && SimEngine.TurnPhaseOf(state) is SimTurnPhase.AutoPrePlay or SimTurnPhase.Play or SimTurnPhase.AutoPostPlay
            ? Cause(Fire(state, owner), CardEvent.Drawn, count: 1, owner)
            : One(state);
}

// ---- counters

// ---- card events


