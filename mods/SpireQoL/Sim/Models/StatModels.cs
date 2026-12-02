namespace SpireQoL.Sim.Models;

// The damage and block sources that can change during your turn (docs/SIMULATOR.md "Coverage"), each from its
// decompiled body (v0.113.1). Amounts live on the owner's PowerSet; Data holds what a model keeps between hooks.

// Strength, Dexterity, Frail and Double Damage are read from their code (ReadModel, decision #195).

// Vigor and Gigantification are read from their code (ReadModel, decision #228).

// Aim is read from its code (ReadModel, decision #232).

// Quietus is read from its code (ReadModel, decision #242).

// Slow is read from its code (ReadModel, decision #229).

// Lethality is read from its code (ReadModel, decision #231).

// Phantom Blades is read from its code (ReadModel, decision #492): its first-Shiv damage, its Retain on its owner's Shivs (beta's keyword pass, main's
// ApplyKeyword), which no simulation follows.

// Pen Nib is read from its code (ReadModel, decision #272): the 10th Attack kept as its card play's identity.
