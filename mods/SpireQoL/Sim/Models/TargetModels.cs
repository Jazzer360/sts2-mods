namespace SpireQoL.Sim.Models;

// Damage sources keyed on the target or on positions that change during your turn (decompile v0.113.1).

// Flutter is read from its code (ReadModel, decision #251).

// Hard to Kill and Intangible are read from their code (ReadModel, decision #229).

// Surrounded is read from its code (ReadModel, decision #474): the card play's and the potion's target, every hittable enemy on one side and the
// first of them; the way its owner faces is its own Facing.

// Covered is read from its code (ReadModel, decision #451): powered attacks on its owner deal nothing, each Intercept played on them a copy of its own
// with its applier, whose AfterApplied gives its applier Intercept where they have none and adds its owner to that Intercept's list of the creatures it
// covers (InterceptPower.AddCoveredCreature, its own Contains test: PowerListStep); its AfterRemoved too (decision #454).
// Intercept is read from its code (ReadModel, decision #270): powered attacks on its owner deal × (the creatures it covers + 1), its own data's count;
// its AfterRemoved takes off the Covered its owner gave (decision #454).
