namespace SpireQoL.Sim.Models;

// Your powers that act on your plays and card events (decompile v0.113.1).

// Serpent Form, Calamity and Juggling are read from their code (ReadModel, round twenty-one): Juggling's copies on each branch as its code makes them
// (beta's once the card is played, main's as it's played).

// Black Hole is read from its code (ReadModel, decision #250).

// Devour Life and Sic 'Em are read from their code (ReadModel: OstyCmd.Summon, round nineteen).

// Smoggy is read from its code (ReadModel, decision #475): each Skill its owner plays afflicts their Skills with none with Smog (a loop over their cards:
// AfflictCardsStep), which its ShouldPlay keeps from auto-playing until its owner's turn ends (ClearAfflictionsStep).

// Feral is read from its code (ReadModel, decision #455): the energy its play spent (ModifyCardPlayResultLocation's resources.EnergyValue) and a
// replay's copy (card.IsDupe) read.

// Tag Team is read from its code (ReadModel, decision #461): each copy its applier's, the card played's owner against it (card.Owner.Creature ==
// base.Applier) and its target type (card.TargetType), each copy that played a card again removing itself.

// Corruption is read from its code (ReadModel, decision #383: ModifyCardPlayResultLocation, AfterModifyingCardPlayResultLocation and
// TryModifyEnergyCostInCombatLate).

// Rebound is read from its code (ReadModel: ModifyCardPlayResultLocation and AfterModifyingCardPlayResultLocation, decision #286).

// Nostalgia is read from its code (ReadModel, decision #290): the fight's log asked for its owner's Attacks and Skills started this turn, a count each.

/// <summary>
/// ImitationLearningPower (a teammate's): a Power card the player one of its copies is aimed at plays (its PlayerTarget: decision #321's aimed copies)
/// is copied and played for its owner.
/// </summary>
public sealed class ImitationLearningPower : ProcModel
{
    /// <summary>One copy per player it copies, each aimed at that player (SimEngine.AimedAmount).</summary>
    public override bool Instanced => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        play.Owner != owner && SimEngine.AimedAmount(state, owner, ThisPower, play.Owner) != 0 && play.Card.Type == SimCardType.Power ? Fire(state, owner) : One(state);
}

// ---- the Fool (v0.113.0): melodies (card tags Wah, Cho, Ki) and arrows

// Violent Chord and Song Path are read from their code (ReadModel, decision #253), Lost Lute too (decision #464).

// Explosive Arrows and Covering Fire are read from their code (ReadModel, decision #242), Impaled too (decision #477).

// ---- Sovereign Blade's buffs (the card text lists them, but it's easy to miss)

/// <summary>A buff that changes what Sovereign Blade does (Seeking Edge: every enemy; Parry: block; Sword Sage: replays).</summary>
public abstract class SovereignBladeBuff : ProcModel
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Name == CardId.SovereignBlade.Name && play.PlayIndex == 0 ? Fire(state, owner) : One(state);
}

public sealed class SeekingEdgePower : SovereignBladeBuff { }
public sealed class ParryPower : SovereignBladeBuff { }
public sealed class SwordSagePower : SovereignBladeBuff { }

// ---- card events: exhausts, draws, discards, stars, energy, shuffles, created cards

/// <summary>StratagemPower.AfterShuffle: a pick from the draw pile on each shuffle.</summary>
public sealed class StratagemPower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Shuffled && player == owner ? Fire(state, owner) : One(state);
}

/// <summary>TrashToTreasurePower.AfterCardGeneratedForCombat: its amount of random orbs for each status its owner creates.</summary>
public sealed class TrashToTreasurePower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Generated && state.EventCard?.Type == SimCardType.Status && player == owner ? Channel(Fire(state, owner), owner, OrbKind.Random, Amount(state, owner)) : One(state);
}

// ---- enemy powers acting on your plays

// Withering Presence is read from its code (ReadModel, decision #472).

// Personal Hive is read from its code (ReadModel, decision #257).

// Necro Mastery is read from its code (ReadModel, decision #425).
