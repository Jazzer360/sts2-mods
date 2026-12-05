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

// ---- your hand emptied: Unceasing Top is read from its code (ReadModel, decision #573: its draw tab plain by its settings row, TabShows.Unnumbered).

// ---- counters

// ---- card events


