namespace SpireQoL.Sim.Models;

// What reacts to damage and to card plays (decompile v0.113.1): enemy reactions, your on-hit powers, HP-loss modifiers.

// Snecko Skull is read from its code (ReadModel: ModifyPowerAmountGivenAdditive and AfterModifyingPowerAmountGiven, decision #287).

// Hardened Shell is read from its code (ReadModel, decision #278).

// Burrowed is read from its code (ReadModel: AfterBlockBroken and ShouldClearBlock, decision #285).

// Asleep and Slumber are read from their code (ReadModel, decision #307): their wake tab compares the enemy's next move with and without the play.

// Plow is read from its code (ReadModel, decision #275).

// Shriek is read from its code (ReadModel, decision #251).

// The Gambit is read from its code (ReadModel, decision #256).

// Curl Up is read from its code (ReadModel, decision #274).

// Suck is read from its code (ReadModel, decision #422): its count of the attack's hits that got HP through, a pet's result standing in for its owner's.
