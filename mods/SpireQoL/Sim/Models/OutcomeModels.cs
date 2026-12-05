namespace SpireQoL.Sim.Models;

// Tabs judged on how the turn ends (SimModel.OutcomeTab): the rules they share, and the sources whose only part in the
// simulation is that tab (what they do happens in the engine, or after the turn).

/// <summary>The rules tabs judged on how the turn ends share (SimModel.OutcomeTab).</summary>
internal static class OutcomeRules
{
    /// <summary>The play kills this enemy in some branch: a warning, as its death sets something off.</summary>
    public static OutcomeRule KillsIt(int enemy) => new(Harmful: true, outcome => outcome.KilledByPlayInAny.Contains(enemy), branch => branch.Enemy(enemy) is not { Died: false });

    /// <summary>The play kills another enemy in some branch: a warning, as that makes this one stronger.</summary>
    public static OutcomeRule KillsAnother(int enemy) => new(Harmful: true, outcome => outcome.KilledByPlayInAny.Any(killed => killed != enemy));

    /// <summary>The play kills some enemy in every branch of an aim (not always the same one): a bonus.</summary>
    public static readonly OutcomeRule KillsOne = new(Harmful: false, outcome => outcome.PlayKillsInAll, InSome: outcome => outcome.KilledByPlayInAny.Count > 0);

    /// <summary>
    /// Stunned during your turn and alive when its turn comes, in every branch of an aim, when it isn't already without the play: a
    /// bonus. Null for anything but an enemy.
    /// </summary>
    /// The play check holds the play to its source only where every outcome has the enemy stunned as the play ends (SimOutcome.PlayStunnedInAll,
    /// decision #570): a stun the turn's end or the enemies' turn start sets off (Shriek at its own poison tick, the play's hit having taken it near
    /// its threshold) comes after the play, where the play check can't see it.
    public static OutcomeRule? Stuns(SimOutcome now, int enemy) =>
        Who.IsEnemy(enemy) && !now.StunnedInAll(enemy)
            ? new(Harmful: false, outcome => outcome.StunnedInAll(enemy), HeldEvery: outcome => outcome.PlayStunnedInAll.Contains(enemy))
            : null;
}

// Infested, Stock and Steam Eruption are read from their code (ReadModel, decision #276); Surprise too (decision #458: the Heist its Fat Gremlin
// starts with, set up in a loop over its owner's Thievery, read by the adapter with the creature).

// Imbalanced is read from its code (ReadModel, decision #271).

// Hand Drill is read from its code (ReadModel: AfterBlockBroken, decision #285).

// Compost is read from its code (ReadModel, decision #277).

// Rupture is read from its code (ReadModel, decision #243).

// Red Skull is read from its code (ReadModel, decision #425).
