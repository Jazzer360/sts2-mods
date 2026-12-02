namespace SpireQoL.Sim.Models;

// Block sources that change during your turn (decompile v0.113.1). Each is bound to one play the way the game binds it.

// Stretch and Pael's Legion are read from their code (ReadModel, decision #269): the card play each keeps (its identity and player), Stretch's bonus
// given as its block term works it out, Pael's Legion's play kept as its term changes the block (AfterModifyingBlockAmount).

// Vambrace is read from its code (ReadModel, decision #272): the card whose block it doubled kept as its card play's identity.

// Unmovable is read from its code (ReadModel, decision #457): the fight's log's block gains of its owner's card plays this turn, each play once on beta
// (HistoryQuery.PerCardPlay), the play its block is asked about left out (HistoryQuery.ExceptThisPlay).

// Shadowmeld is read from its code (ReadModel, decision #280).
