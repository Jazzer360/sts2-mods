// The hand-written models the read models replaced (decision #195), kept as they were when they were deleted from Sim/Models, so the parity
// test (ReadModelParityTests) holds each read model to what the model it replaced did, on every scenario, for good. Not registered: SimModels
// knows only the simulator's own models. Each is the deleted class, unchanged but for its namespace and the engine's signatures that changed since
// (AfterModifyingCardPlayCount's countBefore, decision #461).
using SpireQoL.Sim.Models;

namespace SpireQoL.Sim.Tests.HandWritten;

// ---- the damage and block math (Sim/Models/StatModels.cs, deleted 2026-11-24)

/// <summary>StrengthPower.ModifyDamageAdditive: its amount on the owner's powered attacks (negative allowed).</summary>
public sealed class StrengthPower : SimModel
{
    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage) =>
        damage.Dealer == owner && damage.Props.IsPoweredAttack() ? SimEngine.PowerOn(state, owner, ThisPower) : 0m;
}

/// <summary>
/// DexterityPower.ModifyBlockAdditive: its amount on powered block: from a card, the card's owner must be its owner; without a
/// card, its owner must be the one gaining it.
/// </summary>
public sealed class DexterityPower : SimModel
{
    public override decimal ModifyBlockAdditive(SimState state, int owner, BlockCtx block)
    {
        if (block.Play != null ? block.Play.Owner != owner : block.Target != owner) return 0m;
        return block.Props.IsPoweredBlock() ? SimEngine.PowerOn(state, owner, ThisPower) : 0m;
    }
}

/// <summary>FrailPower.ModifyBlockMultiplicative: 0.75 on its owner's powered block.</summary>
public sealed class FrailPower : SimModel
{
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block) =>
        block.Target == owner && block.Props.IsPoweredBlock() ? 0.75m : 1m;
}

/// <summary>DoubleDamagePower.ModifyDamageMultiplicative: 2 on the owner's (or their pet's) powered attacks from a card.</summary>
public sealed class DoubleDamagePower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        (damage.Dealer == owner || (owner == Who.You && damage.Dealer == Who.YourOsty)) && damage.Props.IsPoweredAttack() && damage.Card != null ? 2m : 1m;
}

// ---- powers acting on plays and card events (Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>RagePower.AfterCardPlayed: block (unpowered) for each Attack its owner plays.</summary>
public sealed class RagePower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Attack ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>SpiritOfAshPower.BeforeCardPlayed: block (unpowered) for each Ethereal card its owner plays.</summary>
public sealed class SpiritOfAshPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Ethereal ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>DanseMacabrePower.BeforeCardPlayed: block (unpowered) for each card its owner plays costing at least its Energy value.</summary>
public sealed class DanseMacabrePower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Energy >= Var(state, owner, "Energy", fallback: 2) ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>FeelNoPainPower.AfterCardExhausted: block (unpowered) for each card its owner exhausts.</summary>
public sealed class FeelNoPainPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Exhausted && player == owner ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>SpeedsterPower.AfterCardDrawn: its amount to every hittable enemy for each card its owner draws.</summary>
public sealed class SpeedsterPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Drawn && player == owner ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>CorrosiveWavePower.AfterCardDrawn: its amount of poison on every hittable enemy for each card its owner draws.</summary>
public sealed class CorrosiveWavePower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Drawn || player != owner) return One(state);
        foreach (var enemy in state.Targetable.ToList()) SimEngine.ApplyPower(state, owner, enemy.Id, PowerId.Poison, Amount(state, owner), debuff: true);
        return Fire(state, owner);
    }
}

/// <summary>ArsenalPower.AfterCardGeneratedForCombat: its amount of Strength for each card its owner creates.</summary>
public sealed class ArsenalPower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Generated || player != owner) return One(state);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, Amount(state, owner), debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>PillarOfCreationPower.AfterCardGeneratedForCombat: block (unpowered) for each card its owner creates.</summary>
public sealed class PillarOfCreationPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Generated && player == owner ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>AllIsWellPower.AfterCardGeneratedForCombat: block (unpowered) for each Sadness its owner creates.</summary>
public sealed class AllIsWellPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Generated && state.EventCard?.Name == CardId.Sadness.Name && player == owner ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>SmokestackPower.AfterCardGeneratedForCombat: its amount to every hittable enemy for each status its owner creates.</summary>
public sealed class SmokestackPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Generated && state.EventCard?.Type == SimCardType.Status && player == owner ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>SleightOfFleshPower.AfterPowerAmountChanged: each debuff its owner lands on an enemy deals that enemy its amount (unpowered).</summary>
public sealed class SleightOfFleshPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        debuff && applier == owner && target >= 0 ? SimEngine.ProcDamageOn(state, owner, Name, target, Amount(state, owner), Unpowered) : One(state);
}

/// <summary>ViciousPower.AfterPowerAmountChanged: for each Vulnerable its owner lands on an enemy, draws its amount (CardPileCmd.Draw(Amount)).</summary>
public sealed class ViciousPower : ProcModel
{
    public override TabKind? Tab => TabKind.Draw;
    public override IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        power == PowerId.Vulnerable && applier == owner && target >= 0 ? Cause(Fire(state, owner), CardEvent.Drawn, count: Amount(state, owner), owner) : One(state);
}

/// <summary>ShroudPower.AfterPowerAmountChanged: block (unpowered) for each Doom its owner lands on an enemy.</summary>
public sealed class ShroudPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff) =>
        power == PowerId.Doom && applier == owner && target >= 0 ? Block(state, owner, Amount(state, owner)) : One(state);
}

// ---- relics acting on plays and card events (Sim/Models/ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>DaughterOfTheWind.AfterCardPlayed: block for each Attack you play.</summary>
public sealed class DaughterOfTheWind : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Attack ? RelicBlock(state, owner) : One(state);
}

/// <summary>LostWisp.AfterCardPlayed: damage to every hittable enemy for each Power you play.</summary>
public sealed class LostWisp : RelicProc
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Power ? RelicDamageAll(state, owner) : One(state);
}

/// <summary>GamePiece.AfterCardPlayed: its Cards value of draws for each Power you play (CardPileCmd.Draw(DynamicVars.Cards)).</summary>
public sealed class GamePiece : RelicProc
{
    public override TabKind? Tab => TabKind.Draw;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Power ? Cause(Fire(state, owner), CardEvent.Drawn, count: Var(state, owner, "Cards", fallback: 1), owner) : One(state);
}

/// <summary>CharonsAshes.AfterCardExhausted: damage to every hittable enemy for each card you exhaust.</summary>
public sealed class CharonsAshes : RelicProc
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Exhausted && player == owner ? DamageAll(state, owner, Amount(state, owner), PropsOf(state, owner, "Damage")) : One(state);
}

/// <summary>ToughBandages.AfterCardDiscarded: block for each card you discard.</summary>
public sealed class ToughBandages : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Discarded && player == owner ? RelicBlock(state, owner) : One(state);
}

/// <summary>Fertilizer.AfterCardGeneratedForCombat: Strength (its StrengthPower value) when you create a Sadness.</summary>
public sealed class Fertilizer : RelicProc
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Generated || state.EventCard?.Name != CardId.Sadness.Name || player != owner) return One(state);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, Var(state, owner, "StrengthPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

// ---- relics that count what you play or act once a turn, and more relics on plays and card events (Sim/Models/ProcRelicModels.cs and
// ProcModel.cs' CounterRelic, deleted 2026-11-24)

/// <summary>
/// A counter relic (Kunai, Shuriken, Ornamental Fan...): every card of its kind its owner plays counts (AfterCardPlayed); the one
/// that brings the count to its Cards value fires it, and the count starts over. Amount: the count (the tray's number).
/// </summary>
public abstract class CounterRelic : RelicProc
{
    protected abstract bool Counts(SimCard card);
    protected abstract IEnumerable<SimState> OnComplete(SimState state, int owner);

    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || !Counts(play.Card)) return One(state);
        var cardsNeeded = Var(state, owner, "Cards", fallback: 0);
        if (cardsNeeded <= 0) return One(state);
        var count = Amount(state, owner) % cardsNeeded + 1;
        Set(state, owner, count % cardsNeeded, Data(state, owner));
        if (count < cardsNeeded) return One(state);
        return OnComplete(state, owner);
    }
}

/// <summary>IntimidatingHelmet.BeforeCardPlayed: block for each card you play costing at least its Energy value.</summary>
public sealed class IntimidatingHelmet : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Energy >= Var(state, owner, "Energy", fallback: 2) ? RelicBlock(state, owner) : One(state);
}

/// <summary>
/// HelicalDart.AfterCardPlayed: each Shiv you play gives Dexterity this turn (HelicalDartPower, a TemporaryDexterityPower: the
/// Dexterity now, taken back as the turn ends).
/// </summary>
public sealed class HelicalDart : RelicProc
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || !play.Card.Is(SimCardTag.Shiv)) return One(state);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Dexterity, Var(state, owner, "DexterityPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>IvoryTile.AfterCardPlayed: energy for each card you play costing at least its EnergyThreshold.</summary>
public sealed class IvoryTile : RelicProc
{
    public override TabKind? Tab => TabKind.Energy;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Energy >= Var(state, owner, "EnergyThreshold", fallback: 3)
            ? Cause(Fire(state, owner), CardEvent.EnergyGained, Var(state, owner, "Energy", fallback: 1), owner) : One(state);
}

/// <summary>RainbowRing.AfterCardPlayed: once a turn (RelicUse.UsedThisTurn), the play that completes an Attack, a Skill and a Power this turn: Strength and Dexterity.</summary>
public sealed class RainbowRing : RelicProc
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || UsedThisTurn(state, owner)) return One(state);
        var turn = SimEngine.TurnOf(state, owner);
        int Of(SimCardType simCardType) => turn[SimKeys.Plays(PlayStage.Finished, simCardType)] - (play.Card.Type == simCardType ? 1 : 0);
        var all = new[] { SimCardType.Attack, SimCardType.Skill, SimCardType.Power }.All(simCardType => turn[SimKeys.Plays(PlayStage.Finished, simCardType)] > 0);
        var before = Of(SimCardType.Attack) > 0 && Of(SimCardType.Skill) > 0 && Of(SimCardType.Power) > 0;
        if (!all || before) return One(state);
        MarkUsedThisTurn(state, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, Var(state, owner, "StrengthPower", fallback: 1), debuff: false);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Dexterity, Var(state, owner, "DexterityPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>Kunai: its Dexterity value (DynamicVars.Dexterity, kept as "DexterityPower") every Cards Attacks.</summary>
public sealed class Kunai : CounterRelic
{
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner)
    {
        SimEngine.ApplyPower(state, owner, owner, PowerId.Dexterity, Var(state, owner, "DexterityPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>Shuriken: its Strength value (DynamicVars.Strength, kept as "StrengthPower") every Cards Attacks.</summary>
public sealed class Shuriken : CounterRelic
{
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner)
    {
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, Var(state, owner, "StrengthPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

public sealed class Nunchaku : CounterRelic
{
    public override TabKind? Tab => TabKind.Energy;
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => Cause(Fire(state, owner), CardEvent.EnergyGained, Var(state, owner, "Energy", fallback: 1), owner);
}

public sealed class OrnamentalFan : CounterRelic
{
    public override TabKind? Tab => TabKind.Block;
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => RelicBlock(state, owner);
}

public sealed class Kusarigama : CounterRelic
{
    public override TabKind? Tab => TabKind.Damage;
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => RelicDamageRandom(state, owner);
}

public sealed class LetterOpener : CounterRelic
{
    public override TabKind? Tab => TabKind.Damage;
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Skill;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => RelicDamageAll(state, owner);
}

public sealed class TuningFork : CounterRelic
{
    public override TabKind? Tab => TabKind.Block;
    protected override bool Counts(SimCard card) => card.Type == SimCardType.Skill;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => RelicBlock(state, owner);
}

public sealed class IronClub : CounterRelic
{
    public override TabKind? Tab => TabKind.Draw;
    protected override bool Counts(SimCard card) => true;
    protected override IEnumerable<SimState> OnComplete(SimState state, int owner) => Cause(Fire(state, owner), CardEvent.Drawn, count: 1, owner);
}

/// <summary>ForgottenSoul.AfterCardExhausted: damage to a random hittable enemy for each card you exhaust.</summary>
public sealed class ForgottenSoul : RelicProc
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Exhausted && player == owner ? DamageRandom(state, owner, Amount(state, owner), PropsOf(state, owner, "Damage")) : One(state);
}

/// <summary>Tingsha.AfterCardDiscarded: damage to a random hittable enemy for each card you discard.</summary>
public sealed class Tingsha : RelicProc
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Discarded && player == owner ? RelicDamageRandom(state, owner) : One(state);
}

/// <summary>MiniRegent.AfterStarsSpent: once a turn (armed), Strength when you spend stars.</summary>
public sealed class MiniRegent : RelicProc
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.StarsSpent || player != owner || !Armed(state, owner)) return One(state);
        Disarm(state, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, Var(state, owner, "StrengthPower", fallback: 1), debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>TheAbacus.AfterShuffle: block on every shuffle.</summary>
public sealed class TheAbacus : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Shuffled && player == owner ? RelicBlock(state, owner) : One(state);
}

/// <summary>WhittlingKnife.AfterShuffle: Aim (its AimPower value) on every shuffle.</summary>
public sealed class WhittlingKnife : RelicProc
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Shuffled || player != owner) return One(state);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Aim, Var(state, owner, "AimPower", fallback: 5), debuff: false);
        return Fire(state, owner);
    }
}

// ---- once a combat, once a turn (Sim/Models/ProcRelicModels.cs), and Tainted (Sim/Models/TargetModels.cs), deleted 2026-11-24

/// <summary>Permafrost.AfterCardPlayed: block for the first Power you play each combat.</summary>
public sealed class Permafrost : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || play.Card.Type != SimCardType.Power || !Armed(state, owner)) return One(state);
        Disarm(state, owner);
        return RelicBlock(state, owner);
    }
}

/// <summary>Regalite.AfterCardGeneratedForCombat: once a turn (armed), block when you create a card.</summary>
public sealed class Regalite : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Generated || player != owner || !Armed(state, owner)) return One(state);
        Disarm(state, owner);
        return RelicBlock(state, owner);
    }
}

/// <summary>TaintedPower.ModifyDamageAdditive: its amount on powered attacks on its owner (Vital Spark gives it for Tainted cards).</summary>
public sealed class TaintedPower : SimModel
{
    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() ? SimEngine.PowerOn(state, owner, ThisPower) : 0m;
}

// ---- powers bound to a play (Sim/Models/ProcPowerModels.cs), deleted 2026-11-24: the amount bound at BeforeCardPlayed acts at AfterCardPlayed

/// <summary>A power that binds its owner's play at BeforeCardPlayed (when <see cref="Binds"/>) and acts on it at AfterCardPlayed.</summary>
public abstract class BoundPower : ProcModel
{
    protected virtual bool Binds(SimCardPlay play) => true;
    protected virtual int BoundAmount(SimState state, int owner) => Amount(state, owner);
    protected abstract IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount);

    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (Mine(play, owner) && Binds(play)) Bind(state, owner, BoundAmount(state, owner));
        return One(state);
    }

    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && TakeBound(state, owner) is { } bound ? Act(state, owner, play, bound) : One(state);
}

/// <summary>AfterimagePower: block (unpowered) for each card its owner plays.</summary>
public sealed class AfterimagePower : BoundPower
{
    public override TabKind? Tab => TabKind.Block;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => amount > 0 ? Block(state, owner, amount) : One(state);
}

/// <summary>GravityPower: damage (unpowered) to every hittable enemy for each card its owner plays.</summary>
public sealed class GravityPower : BoundPower
{
    public override TabKind? Tab => TabKind.Damage;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => amount > 0 ? DamageAll(state, owner, amount) : One(state);
}

/// <summary>StormPower: each Power card its owner plays channels its amount of Lightning (bound at BeforeCardPlayed).</summary>
public sealed class StormPower : BoundPower
{
    protected override bool Binds(SimCardPlay play) => play.Card.Type == SimCardType.Power;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => Channel(Fire(state, owner), owner, OrbKind.Lightning, amount);
}

/// <summary>SubroutinePower: each Power card its owner plays gives its amount of energy (bound as the play begins).</summary>
public sealed class SubroutinePower : BoundPower
{
    public override TabKind? Tab => TabKind.Energy;
    protected override bool Binds(SimCardPlay play) => play.Card.Type == SimCardType.Power;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => Cause(Fire(state, owner), CardEvent.EnergyGained, amount, owner);
}

// ---- end-of-turn relics (Sim/Models/EndOfTurnModels.cs), deleted 2026-11-24: no tab on cards, their amount their value (SimReaders.RelicAmountVars)

/// <summary>
/// Orichalcum (and its fake): BeforeSideTurnEndVeryEarly arms it when its owner has no block (RelicUse.Armed); BeforeSideTurnEnd then
/// gives its block (amount, unpowered).
/// </summary>
public abstract class OrichalcumBase : RelicProc
{
    public override TabKind? Tab => null;
    public override IEnumerable<SimState> BeforeSideTurnEndVeryEarly(SimState state, int owner)
    {
        if (state.TakesPart(owner) && state.Player(owner) is { Block: <= 0 }) Set(state, owner, Amount(state, owner), (int)RelicUse.Armed); // armed: it gives its block
        return One(state);
    }
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!Armed(state, owner)) return One(state);
        Disarm(state, owner);
        return Block(state, owner, Amount(state, owner));
    }
}

public sealed class Orichalcum : OrichalcumBase { }
public sealed class FakeOrichalcum : OrichalcumBase { }

/// <summary>ScreamingFlagon.BeforeSideTurnEnd: its damage (amount) to every hittable enemy when its owner's hand is empty.</summary>
public sealed class ScreamingFlagon : RelicProc
{
    public override TabKind? Tab => null;
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) && state.Player(owner) is { HandCount: 0 } ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

// ---- a card play's count (Sim/Models/ProcPowerModels.cs, ProcRelicModels.cs), deleted 2026-11-24: decided as each card play starts (decision #192)

/// <summary>
/// A power that plays its owner's cards of a kind once more, a stack used each time (ModifyCardPlayCount: +1; AfterModifyingCardPlayCount:
/// PowerCmd.Decrement, gone at 0), decided as each card play starts (decision #192): Burst, Duplication, One-Two Punch, Signal Boost, Ki
/// Verse. Its tag is the double-play tag (CardPlays), not a proc: it logs no firing. Removed at its owner's turn's end, after the plays.
/// </summary>
public abstract class ExtraPlayPower : SimModel
{
    /// <summary>The card is of the kind it replays (its ModifyCardPlayCount's test of the card).</summary>
    protected abstract bool Replays(SimCard card);

    public override int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count) =>
        play.Owner == owner && Replays(play.Card) && SimEngine.PowerOn(state, owner, ThisPower) > 0 ? count + 1 : count;

    public override void AfterModifyingCardPlayCount(SimState state, int owner, SimCardPlay play, int countBefore) => SimEngine.DecrementPowerHere(state, owner, ThisPower);
}

/// <summary>BurstPower: its owner's Skills.</summary>
public sealed class BurstPower : ExtraPlayPower
{
    protected override bool Replays(SimCard card) => card.Type == SimCardType.Skill;
}

/// <summary>DuplicationPower: any card of its owner's.</summary>
public sealed class DuplicationPower : ExtraPlayPower
{
    protected override bool Replays(SimCard card) => true;
}

/// <summary>OneTwoPunchPower: its owner's Attacks.</summary>
public sealed class OneTwoPunchPower : ExtraPlayPower
{
    protected override bool Replays(SimCard card) => card.Type == SimCardType.Attack;
}

/// <summary>SignalBoostPower: its owner's Powers.</summary>
public sealed class SignalBoostPower : ExtraPlayPower
{
    protected override bool Replays(SimCard card) => card.Type == SimCardType.Power;
}

/// <summary>KiVersePower: its owner's melodies (cards tagged Wah, Cho or Ki).</summary>
public sealed class KiVersePower : ExtraPlayPower
{
    protected override bool Replays(SimCard card) => card.Is(SimCardTag.Wah) || card.Is(SimCardTag.Cho) || card.Is(SimCardTag.Ki);
}

/// <summary>
/// ThrowingAxe (Data: RelicUse.Armed while unused this fight). ModifyCardPlayCount: its owner's first card play of the fight plays once more;
/// AfterModifyingCardPlayCount uses it up (UsedThisCombat). Decided as each card play starts (decision #192). Its tag is the double-play tag
/// (CardPlays), not a proc: it logs no firing.
/// </summary>
public sealed class ThrowingAxe : SimModel
{
    private static bool Armed(SimState state, int owner) => ((RelicUse)SimEngine.RelicsOf(state, owner).DataOf(RelicId.ThrowingAxe)).HasFlag(RelicUse.Armed);

    public override int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count) =>
        Armed(state, owner) && play.Owner == owner ? count + 1 : count;

    public override void AfterModifyingCardPlayCount(SimState state, int owner, SimCardPlay play, int countBefore)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        SimEngine.SetRelics(state, owner, relics.With(RelicId.ThrowingAxe, relics[RelicId.ThrowingAxe], 0));
    }
}

// ---- a hit's reaction (Sim/Models/ReactionModels.cs), deleted 2026-11-24: inside the damage

/// <summary>EnvenomPower.AfterDamageGiven: a powered hit of its owner's that gets HP through poisons the target.</summary>
public sealed class EnvenomPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer != owner || !hit.Props.IsPoweredAttack() || hit.Unblocked <= 0) return;
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyPower(state, owner, hit.Target, PowerId.Poison, SimEngine.PowerOn(state, owner, ThisPower), debuff: true);
    }
}

// ---- an enemy reacting to your play (Sim/Models/EnemyModels.cs), deleted 2026-11-24: a crossed tab

/// <summary>EnragePower.AfterCardPlayed: every Skill played gives its owner its amount of Strength.</summary>
public sealed class EnragePower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Card.Type != SimCardType.Skill || state.Enemy(owner) is not { Alive: true }) return One(state);
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, SimEngine.PowerOn(state, owner, ThisPower), debuff: false);
        return One(state);
    }
}

// ---- the turn's end: damage to its owner, a heal (Sim/Models/EndOfTurnModels.cs, deleted 2026-11-24)

/// <summary>
/// RegenPower.BeforeSideTurnEndEarly: its owner heals its amount (CreatureCmd.Heal: up to max HP, no modifiers) and it goes down by
/// 1. On a player that's the end of their turn, before the enemies act; an enemy's heals after its own attacks (not simulated past).
/// </summary>
public sealed class RegenPower : EndOfTurnModel
{
    public override IEnumerable<SimState> BeforeSideTurnEndEarly(SimState state, int owner)
    {
        var amount = Amount(state, owner);
        if (!state.TakesPart(owner) || state.Player(owner) is not { Died: false, Hp: < int.MaxValue } || amount <= 0) return One(state);
        var player = state.MutablePlayer(owner);
        player.Hp = (int)Math.Min(player.MaxHp, (long)player.Hp + amount);
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, amount > 1 ? powers.With(ThisPower, amount - 1, powers.DataOf(ThisPower)) : powers.Without(ThisPower));
        return One(state);
    }
}

/// <summary>DemisePower.AfterSideTurnEnd: its amount to its owner, unblockable (no dealer).</summary>
public sealed class DemisePower : TurnEndDebuff
{
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) ? Hurt(state, owner, Amount(state, owner), SimProps.Unblockable | Unpowered, selfDealt: false) : One(state);
}

/// <summary>DisintegrationPower.AfterSideTurnEndLate: its amount to its owner (unpowered, dealt by its owner).</summary>
public sealed class DisintegrationPower : TurnEndDebuff
{
    public override IEnumerable<SimState> AfterSideTurnEndLate(SimState state, int owner) =>
        state.TakesPart(owner) ? Hurt(state, owner, Amount(state, owner), Unpowered, selfDealt: true) : One(state);
}

// ---- an enemy's block (Sim/Models/ReactionModels.cs, deleted 2026-11-24)

/// <summary>SneakyPower.AfterCardPlayed: every Attack play by someone else gives its owner its amount of block.</summary>
public sealed class SneakyPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Card.Type != SimCardType.Attack || play.Owner == owner || state.Enemy(owner) is not { } enemy) return One(state);
        enemy.Block += enemy.Powers[ThisPower];
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

// ---- the turn's end: a count of the owner's Frost orbs, the cards in its hand (Sim/Models/EndOfTurnModels.cs, deleted 2026-11-24)

/// <summary>HailstormPower.BeforeSideTurnEnd: its amount to every hittable enemy when its owner has its FrostOrbs (Data) Frost orbs.</summary>
public sealed class HailstormPower : EndOfTurnModel
{
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner) || state.Player(owner) is not { } player || Amount(state, owner) <= 0) return One(state);
        return player.Orbs.Count(orb => orb.Kind == OrbKind.Frost) >= Data(state, owner) ? DamageAll(state, owner, Amount(state, owner)) : One(state);
    }
}

/// <summary>CloakClasp.BeforeSideTurnEnd: its block (amount) per card in its owner's hand (unpowered).</summary>
public sealed class CloakClasp : EndOfTurnRelic
{
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner) || state.Player(owner) is not { HandCount: > 0 } player) return One(state);
        return SimEngine.ProcBlock(state, owner, Name, player.HandCount * Amount(state, owner), Unpowered, label: $"{SimEngine.Title(state, owner, Name)} ×{player.HandCount}");
    }
}

/// <summary>ObsidianVice.BeforeSideTurnEnd: its damage (amount) per card in its owner's hand, to one random hittable enemy (unpowered).</summary>
public sealed class ObsidianVice : EndOfTurnRelic
{
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner) || state.Player(owner) is not { HandCount: > 0 } player || Amount(state, owner) <= 0) return One(state);
        return SimEngine.ProcDamageRandom(state, owner, Name, Amount(state, owner) * player.HandCount, Unpowered, label: $"{SimEngine.Title(state, owner, Name)} ×{player.HandCount}");
    }
}

// ---- a debuff gone with its applier (Sim/Models/EndOfTurnModels.cs, deleted 2026-11-24)

/// <summary>ConstrictPower.AfterSideTurnEnd: its amount to its owner (unpowered, dealt by its owner); it goes when its applier dies (AfterDeath).</summary>
public sealed class ConstrictPower : TurnEndDebuff
{
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) && !ApplierDead(state, owner, ThisPower) ? Hurt(state, owner, Amount(state, owner), Unpowered, selfDealt: true) : One(state);
}

// ---- the applier's plays (Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>StranglePower (on an enemy, Data = its applier + 100): each card the applier plays deals its amount to it (unblockable, unpowered, no dealer).</summary>
public sealed class StranglePower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (DataCreature.In(Data(state, owner)) == play.Owner) Bind(state, owner, Amount(state, owner));
        return One(state);
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        TakeBound(state, owner) is { } bound ? SimEngine.ProcDamageOn(state, owner, Name, owner, bound, SimProps.Unblockable | Unpowered, noDealer: true) : One(state);
}

// ---- the hook's creatures (round four: Sim/Models/TargetModels.cs, StatModels.cs, ReactionModels.cs, deleted 2026-11-24)

/// <summary>TrackingPower.ModifyDamageMultiplicative: 1 + amount/100 on the owner's (or pet's) powered hits from a card on a Weak enemy.</summary>
public sealed class TrackingPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (!damage.Props.IsPoweredAttack() || damage.Card == null) return 1m;
        if (!(damage.Dealer == owner || (owner == Who.You && damage.Dealer == Who.YourOsty))) return 1m;
        return SimEngine.PowersOf(state, damage.Target).Has(PowerId.Weak) ? 1m + SimEngine.PowerOn(state, owner, ThisPower) / 100m : 1m;
    }
}

/// <summary>ColossusPower.ModifyDamageMultiplicative: powered attacks on its owner from a Vulnerable dealer deal its DamageDecrease (0.5).</summary>
public sealed class ColossusPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() && damage.Dealer is { } dealer && SimEngine.PowersOf(state, dealer).Has(PowerId.Vulnerable) ? 0.5m : 1m;
}

/// <summary>SerratedArrowsPower.ModifyDamageMultiplicative: 1 + amount/100 on the owner's (or pet's) powered hits on an Impaled enemy.</summary>
public sealed class SerratedArrowsPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (!damage.Props.IsPoweredAttack() || !(damage.Dealer == owner || (owner == Who.You && damage.Dealer == Who.YourOsty))) return 1m;
        return damage.Target >= 0 && SimEngine.IsImpaled(state, damage.Target) ? 1m + SimEngine.PowerOn(state, owner, ThisPower) / 100m : 1m;
    }
}

/// <summary>ConcoctPower.AfterDamageGiven: a powered hit of its owner's that gets HP through poisons the target (as Envenom, read from its code).</summary>
public sealed class ConcoctPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer != owner || !hit.Props.IsPoweredAttack() || hit.Unblocked <= 0) return;
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyPower(state, owner, hit.Target, PowerId.Poison, SimEngine.PowerOn(state, owner, ThisPower), debuff: true);
    }
}

// ---- calls into another model's method (round four: Sim/Models/StatModels.cs, deleted 2026-11-24)

/// <summary>
/// VulnerablePower.ModifyDamageMultiplicative: 1.5 on powered attacks on its owner; the dealer's Paper Phrog adds 0.25, the
/// dealer's Cruelty its amount / 100; Debilitate on the owner doubles the bonus (num + (num - 1)).
/// </summary>
public sealed class VulnerablePower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Target != owner || !damage.Props.IsPoweredAttack()) return 1m;
        var num = 1.5m;
        if (damage.Dealer is { } dealer)
        {
            var player = dealer == Who.YourOsty ? Who.You : dealer;
            if (Who.IsPlayer(player) && SimEngine.RelicsOf(state, player).Has(RelicId.PaperPhrog)) num += 0.25m;
            if (Who.IsPlayer(player) && SimEngine.PowerOn(state, player, PowerId.Cruelty) is var cruelty and not 0) num += cruelty / 100m;
        }
        if (SimEngine.PowersOf(state, owner).Has(PowerId.Debilitate)) num += num - 1m;
        return num;
    }
}

/// <summary>
/// WeakPower.ModifyDamageMultiplicative: 0.75 on its owner's powered attacks; Paper Krane on the target takes 0.15 more off;
/// Debilitate on the owner doubles the reduction (num - (1 - num)).
/// </summary>
public sealed class WeakPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Dealer != owner || !damage.Props.IsPoweredAttack()) return 1m;
        var num = 0.75m;
        if (Who.IsPlayer(damage.Target) && SimEngine.RelicsOf(state, damage.Target).Has(RelicId.PaperKrane)) num -= 0.15m;
        if (SimEngine.PowersOf(state, owner).Has(PowerId.Debilitate)) num -= 1m - num;
        return num;
    }
}

// ---- the melodies (Sim/Models/ProcPowerModels.cs: Melodies and LostLutePower, deleted 2026-12-02)

/// <summary>The melodies (Wah, Cho, Ki) and what a play does to them, from its owner's turn counters.</summary>
internal static class Melodies
{
    public static readonly SimCardTag[] Tags = { SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki };

    /// <summary>The play is the first this turn with that tag (MelodyCmd.IsFirstPlayThisTurn: the only play started with it).</summary>
    public static bool First(SimState state, SimCardPlay play, SimCardTag tag) => play.Card.Is(tag) && SimEngine.TurnOf(state, play.Owner)[SimKeys.Plays(PlayStage.Started, tag)] == 1;

    public static bool AnyFirst(SimState state, SimCardPlay play) => Tags.Any(simCardTag => First(state, play, simCardTag));

    /// <summary>Melodies finished this turn, with this play (AfterCardPlayed) and without it.</summary>
    public static (int Before, int After) Finished(SimState state, SimCardPlay play)
    {
        var turn = SimEngine.TurnOf(state, play.Owner);
        var after = Tags.Count(simCardTag => turn[SimKeys.Plays(PlayStage.Finished, simCardTag)] > 0);
        var before = Tags.Count(simCardTag => turn[SimKeys.Plays(PlayStage.Finished, simCardTag)] - (play.Card.Is(simCardTag) ? 1 : 0) > 0);
        return (before, after);
    }
}

/// <summary>
/// LostLutePower.AfterCardPlayed: each melody (Wah, Cho, Ki) the card is the first this turn to play auto-plays its amount of cards
/// from the top of your draw pile (CardPileCmd.AutoPlayFromDrawPile(num * Amount, Top)).
/// </summary>
public sealed class LostLutePower : ProcModel
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && Melodies.Tags.Count(simCardTag => Melodies.First(state, play, simCardTag)) is var tagCount and > 0
            ? Fire(state, owner).SelectMany(branch => SimEngine.AutoPlayFromDraw(branch, owner, tagCount * Amount(branch, owner), forceExhaust: false)).ToList()
            : One(state);
}

// ---- the fight's log (round four: Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>
/// MotifPower.AfterCardPlayed: its amount of draws for each melody (Wah, Cho, Ki) the card is the first this turn to play
/// (CardPileCmd.Draw(num * Amount)).
/// </summary>
public sealed class MotifPower : ProcModel
{
    public override TabKind? Tab => TabKind.Draw;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && Melodies.Tags.Count(simCardTag => Melodies.First(state, play, simCardTag)) is var tagCount and > 0
            ? Cause(Fire(state, owner), CardEvent.Drawn, tagCount * Amount(state, owner), owner)
            : One(state);
}

/// <summary>
/// PaleBlueDotPower.AfterCardPlayed: once a turn (Data 1: already), when its owner has finished 5 card plays this turn, draws next
/// turn.
/// </summary>
public sealed class PaleBlueDotPower : ProcModel
{
    /// <summary>The card plays it waits for (PaleBlueDotPower.cardPlayThresholdValue; the game's AttacksPlayedThisTurn counts every play).</summary>
    private const int PlaysNeeded = 5;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || UsedThisTurn(state, owner) || SimEngine.TurnOf(state, owner)[SimKeys.Plays(PlayStage.Finished)] < PlaysNeeded) return One(state);
        MarkUsedThisTurn(state, owner);
        return Fire(state, owner);
    }
}

/// <summary>
/// IterationPower.AfterCardDrawn: the first Status its owner draws this turn (the turn's CardDrawnEntry count, this one included:
/// SimPlayer.StatusDrawn) draws its amount more, in its place among the listeners (before relics and Void's own energy loss). No tab.
/// </summary>
public sealed class IterationPower : SimModel
{
    // Frozen with one change: SimPlayer.StatusDrawn, the count it read, is gone; the turn's Status draws are a question to the fight's log now
    // (the read model's), read here as that count.
    private static int StatusDrawn(SimState state, int owner) =>
        SimModels.Get(PowerId.Iteration.Name) is ReadModel read && read.Spec.Values().OfType<HookHistory>().FirstOrDefault() is { } history ? SimEngine.HistoryCount(state, owner, history.Query) ?? 0 : 0;

    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Drawn || player != owner || state.DrawnCard is not { Status: true } || StatusDrawn(state, owner) > 1) return One(state);
        return SimEngine.ProcCardEvent(state, CardEvent.Drawn, count: SimEngine.PowerOn(state, owner, ThisPower), owner, indirect: true);
    }
}

// ---- outcome tabs from a death (round four: Sim/Models/EnemyModels.cs, ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>
/// CrabRagePower (AfterDeath of an ally on its side): it gains Strength (its amount here) and block (SimEnemy.CrabRageBlock), once.
/// </summary>
public sealed class CrabRagePower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => Who.IsEnemy(owner) ? OutcomeRules.KillsAnother(owner) : null;

    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // Any ally on its side, whatever its own move is (a Buff intent too: a dev review report, Crusher's 99 block missing).
        if (dead == owner || !Who.IsEnemy(dead) || state.Enemy(owner) is not { } enemy || !enemy.Powers.Has(ThisPower)) return;
        state.LogFired(Name, amount: 0, owner);
        var strength = enemy.Powers[ThisPower];
        enemy.Powers = enemy.Powers.Without(ThisPower).Add(PowerId.Strength, strength);
        // Frozen with one change: SimEnemy.CrabRageBlock, the adapter's read of its Block value, is gone: read here as that value.
        enemy.Block += SimEngine.Var(state, owner, Name, "Block", fallback: 99);
    }
}

/// <summary>
/// GremlinHorn.AfterDeath: an enemy's death gives its owner its Energy (PlayerCmd.GainEnergy), then draws its Cards (CardPileCmd.Draw),
/// queued to run once the hit or action that killed it is over (SimEngine.Raise). No tab of its own here: its tab is judged by the
/// play's outcome (a kill in every branch: its OutcomeTab); this model makes the energy and the draw happen in the simulation
/// (the play check compares the energy after each play: a dev-mode report, Unleash and Debilitate killing a segment).
/// </summary>
public sealed class GremlinHorn : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => owner == Who.You ? OutcomeRules.KillsOne : null;

    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        if (dead < 0 || !Who.IsPlayer(owner)) return;
        SimEngine.Raise(state, CardEvent.EnergyGained, owner, SimEngine.Var(state, owner, Name, "Energy", fallback: 1));
        SimEngine.Raise(state, CardEvent.Drawn, owner, SimEngine.Var(state, owner, Name, "Cards", fallback: 1));
    }
}

// ---- stars (round four: Sim/Models/EndOfTurnModels.cs, ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>LunarPastry.AfterSideTurnEnd: its owner gains stars (Black Hole reacts: AfterStarsGained).</summary>
public sealed class LunarPastry : EndOfTurnRelic
{
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) ? SimEngine.ProcCardEvent(state, CardEvent.StarsGained, count: 1, owner, indirect: false) : One(state);
}

/// <summary>TheSealedThronePower.BeforeCardPlayed: each card its owner plays gains them stars (Black Hole reacts).</summary>
public sealed class TheSealedThronePower : ProcModel
{
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && Amount(state, owner) > 0 ? Cause(Fire(state, owner), CardEvent.StarsGained, count: 1, owner) : One(state);
}
/// <summary>ChildOfTheStarsPower.AfterStarsSpent: its amount of block per star spent (one gain).</summary>
public sealed class ChildOfTheStarsPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.StarsSpent && player == owner && state.CurrentPlay?.Card.Stars is > 0 and var stars
            ? Block(state, owner, Amount(state, owner) * stars) : One(state);
}

/// <summary>GalacticDust.AfterStarsSpent: block for every Stars value of stars spent (Amount: StarsSpent so far, kept below it).</summary>
public sealed class GalacticDust : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        var stars = state.CurrentPlay?.Card.Stars ?? 0;
        if (cardEvent != CardEvent.StarsSpent || player != owner || stars <= 0) return One(state);
        var per = Var(state, owner, "Stars", fallback: 10);
        if (per <= 0) return One(state);
        var spent = Amount(state, owner) + stars;
        Set(state, owner, spent % per, Data(state, owner));
        return spent >= per ? Block(state, owner, spent / per * Var(state, owner, "Block", fallback: 0), Unpowered) : One(state);
    }
}

// ---- the turn number (round four: Sim/Models/EndOfTurnModels.cs, deleted 2026-11-24)

/// <summary>StoneCalendar.BeforeSideTurnEnd: its damage (amount) to every hittable enemy on its DamageTurn (Data: turns until then).</summary>
public sealed class StoneCalendar : EndOfTurnRelic
{
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) && Data(state, owner) == 0 && Amount(state, owner) > 0 ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

// ---- own plain fields and data, copies, AfterApplied (round five, deleted 2026-11-24)

/// <summary>
/// ConductorsBaton.AfterCardPlayed: once a turn (RelicUse.UsedThisTurn), the play that completes Wah, Cho and Ki applies
/// ConductorsBatonPower (1) to its owner.
/// </summary>
public sealed class ConductorsBaton : RelicProc
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || UsedThisTurn(state, owner)) return One(state);
        var (before, after) = Melodies.Finished(state, play);
        if (before >= 3 || after < 3) return One(state);
        MarkUsedThisTurn(state, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.ConductorsBaton, amount: 1, debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>
/// TheBombPower.BeforeSideTurnEnd: ticks down (amount: turns left); on its last its Damage to every hittable enemy, then it goes.
/// Each Bomb played is a copy of its own (instanced) with its own turns and Damage, each ticking on its own: the copies listed in
/// SimPlayer.Counters (Left: turns, Amount: Damage), or with none listed its Powers entry (amount: turns, Data: Damage).
/// </summary>
public sealed class TheBombPower : EndOfTurnModel
{
    public override bool Instanced => true;

    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner)) return One(state);
        var listed = CounterCopies.Listed(state, owner, ThisPower);
        var copies = listed ?? new List<CounterCopy> { new(ThisPower, Left: Amount(state, owner), Amount: Data(state, owner)) };
        var ticking = copies.Where(copy => copy.Left > 1).Select(copy => copy with { Left = copy.Left - 1 }).ToList();
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, ticking.Count == 0 ? powers.Without(ThisPower) : powers.With(ThisPower, ticking.Sum(copy => copy.Left), ticking[^1].Amount));
        if (listed != null) CounterCopies.SetListed(state, owner, ThisPower, ticking);
        // Each copy on its last turn goes off in the order the game holds them.
        IEnumerable<SimState> states = One(state);
        foreach (var copy in copies.Where(copy => copy.Left <= 1 && copy.Amount > 0))
            states = states.SelectMany(branch => DamageAll(branch, owner, copy.Amount)).ToList();
        return states;
    }

    /// <summary>
    /// A Bomb played (TheBomb.OnPlay: its Turns, then SetDamage) lands beside the ones before it. Its Damage is set after it lands,
    /// outside what the play carries: 0 here, as it can't go off before its turns (3) run out, past the turn simulated.
    /// </summary>
    public override void AfterApplied(SimState state, int owner, int applier, int amount)
    {
        if (state.Player(owner) is null) return;
        var before = CounterCopies.Listed(state, owner, ThisPower)
                     ?? (Amount(state, owner) > amount ? new List<CounterCopy> { new(ThisPower, Left: Amount(state, owner) - amount, Amount: Data(state, owner)) } : null);
        if (before == null) return; // the first: its entry is the copy
        CounterCopies.SetListed(state, owner, ThisPower, before.Append(new CounterCopy(ThisPower, Left: amount, Amount: 0)));
    }
}

/// <summary>
/// EchoFormPower.ModifyCardPlayCount: a card its owner plays is played once more while fewer than its amount of their card plays this
/// turn were the first of their series (the fight's log, decision #191: CardPlayStartedEntry, IsFirstInSeries). Its tag is the
/// double-play tag (CardPlays), not a proc: it logs no firing.
/// </summary>
public sealed class EchoFormPower : SimModel
{
    /// <summary>EchoFormPower.ModifyCardPlayCount's question: CardPlayStartedEntry, this turn, its owner's, IsFirstInSeries.</summary>
    public static readonly HistoryQuery FirstPlaysStarted =
        new(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.FirstInSeries };

    public override IReadOnlyList<HistoryQuery> History => new[] { FirstPlaysStarted };

    public override int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count)
    {
        if (play.Owner != owner) return count;
        if (SimEngine.HistoryCount(state, owner, FirstPlaysStarted) is not { } started)
        {
            state.Unmodelled ??= SimEngine.HistoryUnknown;
            return count;
        }
        return started >= SimEngine.PowerOn(state, owner, ThisPower) ? count : count + 1;
    }
}

/// <summary>AutomationPower.AfterCardDrawn: each copy gives its amount of energy for every 10 cards drawn (AutomationPower._baseCardsLeft).</summary>
public sealed class AutomationPower : EventCountdownPower
{
    public override TabKind? Tab => TabKind.Energy;
    protected override CardEvent Event => CardEvent.Drawn;
    protected override int Period => 10;
    protected override IEnumerable<SimState> OnZero(SimState state, int owner, int amount) => Cause(Fire(state, owner), CardEvent.EnergyGained, amount, owner);
}

/// <summary>CacophonyPower.AfterCardDrawn: each copy deals its amount to a random hittable enemy for every 33 cards drawn (its Cards reset).</summary>
public sealed class CacophonyPower : EventCountdownPower
{
    public override TabKind? Tab => TabKind.Damage;
    protected override CardEvent Event => CardEvent.Drawn;
    protected override int Period => 33;
    protected override IEnumerable<SimState> OnZero(SimState state, int owner, int amount) => DamageRandom(state, owner, amount);
}

/// <summary>
/// PanachePower.AfterCardPlayed: every card its owner plays counts its CardsLeft down (Data; 0 = just applied: the card that
/// applied it doesn't count); at 0, its amount to every hittable enemy (unpowered), and the count starts over at 5.
/// </summary>
public sealed class PanachePower : CounterPower
{
    /// <summary>Where its count starts (PanachePower._baseCardsLeft).</summary>
    private const int CardsLeftAtStart = 5;
    public override TabKind? Tab => TabKind.Damage;
    public override int StartCount => 0;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner)) return One(state);
        var damage = new List<int>();
        var next = Copies(state, owner).Select(copy =>
        {
            if (copy.Left <= 0) return copy with { Left = CardsLeftAtStart }; // just applied: this card doesn't count
            if (copy.Left > 1) return copy with { Left = copy.Left - 1 };
            damage.Add(copy.Amount);
            return copy with { Left = CardsLeftAtStart };
        }).ToList();
        SetCopies(state, owner, next);
        IEnumerable<SimState> states = One(state);
        foreach (var amount in damage) states = states.SelectMany(branch => DamageAll(branch, owner, amount)).ToList();
        return states;
    }
}

/// <summary>OrbitPower.AfterEnergySpent: each copy gives its amount of energy for every 4 energy spent (OrbitPower._energyIncrement).</summary>
public sealed class OrbitPower : EventCountdownPower
{
    public override TabKind? Tab => TabKind.Energy;
    protected override CardEvent Event => CardEvent.EnergySpent;
    protected override int Period => 4;
    protected override IEnumerable<SimState> OnZero(SimState state, int owner, int amount) => Cause(Fire(state, owner), CardEvent.EnergyGained, amount, owner);
}

/// <summary>
/// MonologuePower: each card its owner plays gives Strength (its Strength value, DynamicVars.Strength kept as "StrengthPower", bound
/// at the play's start). Each Monologue played is a copy of its own (instanced), each binding and giving its own Strength: two
/// copies give 2 a card, so it binds the total over its copies.
/// </summary>
public sealed class MonologuePower : BoundPower
{
    public override bool Instanced => true;
    protected override int BoundAmount(SimState state, int owner) => VarTotal(state, owner, "StrengthPower", fallback: 1);
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount)
    {
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, amount, debuff: false);
        return Fire(state, owner);
    }
}

/// <summary>A power counting card events down (its DisplayAmount, Data) that fires when the count runs out.</summary>
public abstract class EventCountdownPower : CounterPower
{
    protected abstract CardEvent Event { get; }
    /// <summary>Where a copy's count starts, and starts again once it gets there.</summary>
    protected abstract int Period { get; }
    public override int StartCount => Period;
    /// <summary>A copy got there: what it gives, its own amount.</summary>
    protected abstract IEnumerable<SimState> OnZero(SimState state, int owner, int amount);
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != Event || player != owner) return One(state);
        var triggered = new List<int>();
        var next = Copies(state, owner).Select(copy =>
        {
            if (copy.Left <= 0) return copy; // its count isn't known
            if (copy.Left > 1) return copy with { Left = copy.Left - 1 };
            triggered.Add(copy.Amount);
            return copy with { Left = Period };
        }).ToList();
        SetCopies(state, owner, next);
        // Each copy that got there acts on its own, in the order the game holds them.
        IEnumerable<SimState> states = One(state);
        foreach (var amount in triggered) states = states.SelectMany(branch => OnZero(branch, owner, amount)).ToList();
        return states;
    }
}

/// <summary>
/// A power each application of which is a copy of its own (PowerInstanceType.Instanced), counting on its own: SimPlayer.Counters
/// holds the copies, or, with none listed, its entry in Powers is the one copy (amount, Data: what's left). SimReaders.Counters
/// reads each copy from the game; a copy applied during a simulation starts from StartCount (SimEngine.ApplyPower).
/// </summary>
public abstract class CounterPower : ProcModel
{
    public override bool Instanced => true;

    /// <summary>A new copy's count (Panache: 0, just applied: the card that applied it doesn't count).</summary>
    public abstract int StartCount { get; }

    protected IReadOnlyList<CounterCopy> Copies(SimState state, int owner) =>
        CounterCopies.Listed(state, owner, ThisPower) ?? new List<CounterCopy> { new(ThisPower, Data(state, owner), Amount(state, owner)) };

    protected void SetCopies(SimState state, int owner, IReadOnlyList<CounterCopy> copies)
    {
        if (CounterCopies.Listed(state, owner, ThisPower) != null)
        {
            CounterCopies.SetListed(state, owner, ThisPower, copies);
            return;
        }
        Set(state, owner, copies[0].Amount, copies[0].Left);
    }

}

/// <summary>One copy of a counter power (it was SimPlayer.Counters'): what it still has to count, and what it gives when it gets there.</summary>
public sealed record CounterCopy(PowerId Power, int Left, int Amount);

/// <summary>
/// The copies of an instanced power the frozen counter models list beside its Powers entry, each with its own count and amount; none
/// listed: its Powers entry is the one copy. The simulator keeps a read power's copies in its owner's fields (decision #196), so these
/// frozen models keep their list in the owner's fields too ("Power#count", "Power#i.Left", "Power#i.Amount"), which the parity test leaves
/// out of the branch key as it leaves out every model's fields. (They were SimPlayer.Counters, which only these models used.)
/// </summary>
internal static class CounterCopies
{
    private static string Count(PowerId power) => power.Name + "#count";
    private static string Left(PowerId power, int index) => $"{power.Name}#{index}.Left";
    private static string Amount(PowerId power, int index) => $"{power.Name}#{index}.Amount";

    public static List<CounterCopy>? Listed(SimState state, int owner, PowerId power)
    {
        if (state.Player(owner) is not { } player || !player.Fields.Has(Count(power))) return null;
        return Enumerable.Range(0, player.Fields[Count(power)]).Select(index => new CounterCopy(power, player.Fields[Left(power, index)], player.Fields[Amount(power, index)])).ToList();
    }

    /// <summary>Its copies now (none: it's gone), in place of the ones listed.</summary>
    public static void SetListed(SimState state, int owner, PowerId power, IEnumerable<CounterCopy> copies)
    {
        if (state.Player(owner) is null) return;
        var list = copies.ToList();
        var fields = SimEngine.FieldsOf(state, owner);
        foreach (var key in fields.Items.Select(item => item.Name).Where(name => name.StartsWith(power.Name + "#", StringComparison.Ordinal)).ToList()) fields = fields.Without(key);
        if (list.Count > 0)
        {
            fields = fields.With(Count(power), list.Count);
            for (var index = 0; index < list.Count; index++) fields = fields.With(Left(power, index), list[index].Left).With(Amount(power, index), list[index].Amount);
        }
        SimEngine.SetFields(state, owner, fields);
    }
}

// ---- the enemies' turn start (round six, deleted 2026-11-24)

/// <summary>
/// ConductorsBatonPower.ModifyDamageMultiplicative: its DamageDecrease (0.75) on powered attacks on its owner; it goes at the
/// start of the owner's next turn (AfterSideTurnStart), so it lasts through the enemy turn.
/// </summary>
public sealed class ConductorsBatonPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() ? 0.75m : 1m;
}

/// <summary>LullabyPower.AfterCardPlayed: once a turn (Data 1: already), the play that completes Wah, Cho and Ki gains its amount of block.</summary>
public sealed class LullabyPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || UsedThisTurn(state, owner)) return One(state);
        var (before, after) = Melodies.Finished(state, play);
        if (before >= 3 || after < 3) return One(state);
        MarkUsedThisTurn(state, owner);
        return Block(state, owner, Amount(state, owner));
    }
}

/// <summary>
/// InfernoPower.AfterDamageReceived: each time its owner loses HP while it's their side's turn, every hittable enemy takes its
/// amount (Unpowered: their block first).
/// </summary>
public sealed class InfernoPower : SimModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked <= 0 || state.EnemyTurnNow) return;
        var amount = SimEngine.PowerOn(state, owner, ThisPower);
        if (amount <= 0) return;
        state.LogFired(Name, amount * state.Targetable.Count(), owner);
        if (state.Log) state.EndOfTurnDamage.Add(("Inferno (all)", amount));
        SimEngine.DamageAllEnemies(state, amount, owner);
    }
}

// ---- the card's facts (round seven: Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>PagestormPower.AfterCardDrawn: each Ethereal card its owner draws draws its amount more, in its place among the listeners. No tab.</summary>
public sealed class PagestormPower : SimModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Drawn && player == owner && state.DrawnCard is { Ethereal: true }
            ? SimEngine.ProcCardEvent(state, CardEvent.Drawn, count: SimEngine.PowerOn(state, owner, ThisPower), owner, indirect: true)
            : One(state);
}

// ---- a power applied by its applier (round seven: Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>OblivionPower (on an enemy, Data = its applier + 100): each card the applier plays applies Doom to it.</summary>
public sealed class OblivionPower : ProcModel
{
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (DataCreature.In(Data(state, owner)) == play.Owner) Bind(state, owner, Amount(state, owner));
        return One(state);
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        TakeBound(state, owner) is not null ? Fire(state, owner) : One(state);
}

/// <summary>TenderPower.AfterCardPlayed: each card its owner plays takes 1 Strength and 1 Dexterity (Artifact can take them).</summary>
public sealed class TenderPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Owner != owner) return One(state);
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, amount: -1, debuff: true);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Dexterity, amount: -1, debuff: true);
        return One(state);
    }
}

// ---- the hit's result (round seven: Sim/Models/StatModels.cs, deleted 2026-11-24)

/// <summary>
/// Mighty Wings (relic): Amount is its Strength, Data its damage threshold. AfterDamageGiven: a powered hit by its owner (or
/// their Osty) whose TotalDamage is at least the threshold flashes and gives the owner that much Strength.
/// </summary>
public sealed class MightyWings : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (!hit.Props.IsPoweredAttack() || !(hit.Dealer == owner || (owner == Who.You && hit.Dealer == Who.YourOsty))) return;
        var relics = SimEngine.RelicsOf(state, owner);
        if (hit.Total < relics.DataOf(ThisRelic)) return;
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyPower(state, owner, owner, PowerId.Strength, relics[ThisRelic], debuff: false);
    }
}

/// <summary>ReaperFormPower.AfterDamageGiven: its owner's powered hits that get HP through apply Doom.</summary>
public sealed class ReaperFormPower : ProcModel
{
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer == owner && hit.Props.IsPoweredAttack() && hit.Unblocked > 0 && hit.Target >= 0) state.LogFired(Name, amount: 0, owner);
    }
}

// ---- orbs (round seven: Sim/Models/ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>Metronome.AfterOrbChanneled: damage to every hittable enemy once its OrbCount orbs are channeled this combat (Amount: OrbsChanneled).</summary>
public sealed class Metronome : RelicProc
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterOrbChanneled(SimState state, int owner, int player)
    {
        if (player != owner) return One(state);
        var needed = Var(state, owner, "OrbCount", fallback: 7);
        var count = Amount(state, owner);
        if (count >= needed) return One(state);
        Set(state, owner, count + 1, Data(state, owner));
        return count + 1 == needed ? RelicDamageAll(state, owner) : One(state);
    }
}

// ---- the card's facts: an Ethereal exhaust at the turn's end (Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>DarkEmbracePower.AfterCardExhausted: for each card its owner exhausts, draws its amount (CardPileCmd.Draw(Amount)).</summary>
public sealed class DarkEmbracePower : ProcModel
{
    public override TabKind? Tab => TabKind.Draw;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Exhausted && player == owner ? Cause(Fire(state, owner), CardEvent.Drawn, count: Amount(state, owner), owner) : One(state);
}

// ---- the HP-loss pipeline (Sim/Models/PlayerModels.cs and ReactionModels.cs, deleted 2026-11-24)

/// <summary>Tungsten Rod (relic, amount = HpLossReduction): ModifyHpLostAfterOsty takes that much off HP its owner loses; it flashes when it does.</summary>
public sealed class TungstenRod : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount) =>
        damage.Target != owner ? amount : Math.Max(0m, amount - SimEngine.RelicsOf(state, owner)[ThisRelic]);
}

/// <summary>
/// Beating Remnant (relic: amount = MaxHpLoss, Data = HP lost since its owner's turn started): ModifyHpLostAfterOsty caps HP lost
/// at what's left; AfterDamageReceived counts the HP actually lost (a hit Buffer stops counts nothing).
/// </summary>
public sealed class BeatingRemnant : SimModel
{
    public override decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount)
    {
        if (damage.Target != owner) return amount;
        var relics = SimEngine.RelicsOf(state, owner);
        return Math.Min(amount, relics[ThisRelic] - relics.DataOf(ThisRelic));
    }
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked == 0) return;
        var relics = SimEngine.RelicsOf(state, owner);
        SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], relics.DataOf(ThisRelic) + hit.Unblocked));
    }
}

/// <summary>The Boot (relic, amount = DamageMinimum): its owner's (or Osty's) powered hits that lose another creature 1+ HP lose it at least that. Its tab: a play with a hit it raises (one that gets past block for less than the minimum: 6 into 5 block loses the enemy 5, not 1).</summary>
public sealed class TheBoot : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;

    public override decimal ModifyHpLostAfterOstyLate(SimState state, int owner, DamageCtx damage, decimal amount)
    {
        if (!(damage.Dealer == owner || (owner == Who.You && damage.Dealer == Who.YourOsty)) || damage.Target == owner) return amount;
        if (!damage.Props.IsPoweredAttack() || amount < 1m) return amount;
        var min = SimEngine.RelicsOf(state, owner)[ThisRelic];
        if (amount >= min) return amount;
        state.LogFired(Name, amount: 0, owner);
        return min;
    }
}

/// <summary>
/// JossPaper.AfterCardExhausted: its owner's exhausts count toward its draws (Amount: CardsExhausted), a draw for each ExhaustAmount; an Ethereal
/// card its owner's turn end exhausts (causedByEthereal: SimState.EtherealNow) counts in its EtherealCount (Data) instead, added as the turn ends
/// (AfterSideTurnEnd), then the draws if the count is met: after the cards in hand acted. Frozen as it was when its code was read (decision #214: a let
/// keeps CardsExhausted before the store that takes the draws off).
/// </summary>
public sealed class JossPaper : RelicProc
{
    public override TabKind? Tab => TabKind.Draw;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Exhausted || player != owner) return One(state);
        if (state.EtherealNow)
        {
            Set(state, owner, Amount(state, owner), Data(state, owner) + 1);
            return One(state);
        }
        return DrawIfMet(state, owner, Amount(state, owner) + 1, Data(state, owner));
    }

    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) =>
        state.TakesPart(owner) && Data(state, owner) > 0 ? DrawIfMet(state, owner, Amount(state, owner) + Data(state, owner), ethereal: 0) : One(state);

    /// <summary>DrawIfThresholdMet: at ExhaustAmount or more, the count goes to its remainder and a card is drawn for each ExhaustAmount.</summary>
    private IEnumerable<SimState> DrawIfMet(SimState state, int owner, int count, int ethereal)
    {
        var needed = Math.Max(1, Var(state, owner, "ExhaustAmount", fallback: 5));
        if (count < needed) { Set(state, owner, count, ethereal); return One(state); }
        Set(state, owner, count % needed, ethereal);
        return Cause(Fire(state, owner), CardEvent.Drawn, count: count / needed, owner);
    }
}


/// <summary>HauntPower.AfterCardPlayed: each Soul its owner plays deals its amount to a random hittable enemy (unblockable, unpowered, no dealer).</summary>
public sealed class HauntPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Name == CardId.Soul.Name
            ? SimEngine.ProcDamageRandom(state, owner, Name, Amount(state, owner), SimProps.Unblockable | Unpowered, noDealer: true)
            : One(state);
}


/// <summary>
/// CentennialPuzzle.AfterDamageReceived: the first time this combat its owner takes damage past their block (UnblockedDamage &gt; 0),
/// draws its Cards (3), one at a time, queued until the hit is over (SimEngine.Raise). Used up for the combat (UsedThisCombat: the
/// relic's amount here). A draw tab: the cards it really draws (decision #132).
/// </summary>
public sealed class CentennialPuzzle : RelicProc
{
    public override TabKind? Tab => TabKind.Draw;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked <= 0 || !Who.IsPlayer(owner) || Amount(state, owner) != 0) return;
        Set(state, owner, amount: 1, Data(state, owner));
        state.LogFired(Name, amount: 0, owner);
        SimEngine.Raise(state, CardEvent.Drawn, owner, SimEngine.Var(state, owner, Name, "Cards", fallback: 3), Name);
    }
}


// ---- a card changed in its play (Sim/Models/ProcRelicModels.cs and ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>
/// RazorTooth.AfterCardPlayed: an Attack or Skill you play that can be upgraded is upgraded (CardCmd.Upgrade): a replay's later plays are the
/// upgraded card's (SimEngine.UpgradeCardInPlay), which can't be upgraded again.
/// </summary>
public sealed class RazorTooth : RelicProc
{
    public override bool UpgradesCardInPlay => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || play.Card.Type is not (SimCardType.Attack or SimCardType.Skill) || !play.Card.Upgradable) return One(state);
        SimEngine.UpgradeCardInPlay(state);
        return Fire(state, owner);
    }
}

/// <summary>MasterPlannerPower.AfterCardPlayed: each Skill its owner plays gains Sly.</summary>
public sealed class MasterPlannerPower : ProcModel
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Skill ? Fire(state, owner) : One(state);
}

// ---- a command on the player who played (Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>GalvanicPower.AfterCardPlayed: a Galvanized card deals its amount to the player who played it (unpowered Move, no dealer).</summary>
public sealed class GalvanicPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        play.Card.Affliction == SimAffliction.Galvanized && Who.IsPlayer(play.Owner)
            ? SimEngine.ProcDamagePlayer(state, owner, Name, play.Owner, Amount(state, owner), Unpowered | SimProps.Move, noDealer: true)
            : One(state);
}

// ---- a power on the player who played (Sim/Models/EnemyModels.cs, deleted 2026-11-24)

/// <summary>VitalSparkPower.AfterCardPlayed: playing a Tainted card gives its player Tainted (its amount: more damage from powered attacks).</summary>
public sealed class VitalSparkPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Card.Affliction != SimAffliction.Tainted) return One(state);
        state.LogFired(Name, amount: 0, owner);
        return SimEngine.ApplyAndTell(state, owner, play.Owner, PowerId.Tainted, SimEngine.PowerOn(state, owner, ThisPower), debuff: false);
    }
}

// ---- a card in the hand made free (Sim/Models/ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>
/// MummifiedHand.AfterCardPlayed: each Power you play makes a random other card in your hand free this turn (it prefers one that
/// still costs something; with none, nothing changes).
/// </summary>
public sealed class MummifiedHand : RelicProc
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Power && play.Card.OthersInHandCost ? Fire(state, owner) : One(state);
}

// ---- a copy of the card played made (Sim/Models/ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>MusicBox: once a turn, the first Attack you play (bound at BeforeCardPlayed) is copied into your hand, Ethereal.</summary>
public sealed class MusicBox : RelicProc
{
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (Mine(play, owner) && Armed(state, owner) && play.Card.Type == SimCardType.Attack && !state.Bound.Has(SimKeys.Owned(Name, owner))) Bind(state, owner, amount: 1);
        return One(state);
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || TakeBound(state, owner) is null) return One(state);
        Disarm(state, owner);
        return MakeInHand(Fire(state, owner), play.Card, count: 1, owner, ethereal: true); // a clone of the Attack played
    }
}

// ---- a flag of the props (Sim/Models/BlockModels.cs, deleted 2026-11-24)

/// <summary>NoBlockPower.ModifyBlockMultiplicative: its owner gains no block from cards (anything not Unpowered).</summary>
public sealed class NoBlockPower : SimModel
{
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block) =>
        block.Target == owner && !block.Props.HasFlag(SimProps.Unpowered) && block.Card != null ? 0m : 1m;
}

// ---- an attack's hooks (Sim/Models/StatModels.cs and ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>
/// Powers bound to one attack (BeforeAttack binds the first attack that qualifies, AfterAttack spends them). Data is the bound
/// attack's id and the amount when it started: (id &lt;&lt; 16) | amount. (Sim/Models/StatModels.cs' AttackBoundPower, as the frozen models had it.)
/// </summary>
public abstract class AttackBoundPower : SimModel
{
    protected static int BoundAttack(int data) => data >> 16;
    protected static int AmountAtStart(int data) => data & 0xFFFF;

    /// <summary>The attack qualifies: its dealer, props and card (the game's BeforeAttack checks).</summary>
    protected abstract bool Qualifies(SimState state, int owner, AttackInfo attack);

    public override IEnumerable<SimState> BeforeAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower) || powers.DataOf(ThisPower) != 0 || !Qualifies(state, owner, attack)) return One(state);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], (attack.Id << 16) | Math.Clamp(powers[ThisPower], 0, 0xFFFF)));
        return One(state);
    }

    /// <summary>It applies to this damage: not bound, or bound to the attack in progress.</summary>
    protected static bool AppliesNow(SimState state, int owner, PowerId name)
    {
        var bound = BoundAttack(SimEngine.PowersOf(state, owner).DataOf(name));
        return bound == 0 || bound == state.CurrentAttack;
    }
}

/// <summary>VigorPower: its amount on the owner's powered attack from a card; the attack that started with it spends that much (AfterAttack).</summary>
public sealed class VigorPower : AttackBoundPower
{
    public override TabKind? Tab => TabKind.Trigger;
    protected override bool Qualifies(SimState state, int owner, AttackInfo attack) => attack.Dealer == owner && attack.Props.IsPoweredAttack();
    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage) =>
        damage.Dealer == owner && damage.Props.IsPoweredAttack() && AppliesNow(state, owner, ThisPower) ? SimEngine.PowerOn(state, owner, ThisPower) : 0m;
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var data = powers.DataOf(ThisPower);
        if (!powers.Has(ThisPower) || BoundAttack(data) != attack.Id) return One(state);
        var left = powers[ThisPower] - AmountAtStart(data);
        SimEngine.SetPowers(state, owner, left == 0 ? powers.Without(ThisPower) : powers.With(ThisPower, left, data: 0));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

/// <summary>
/// GigantificationPower: triples the owner's powered attacks from an Attack card; the first such attack takes a stack
/// (AfterAttack: Decrement).
/// </summary>
public sealed class GigantificationPower : AttackBoundPower
{
    public override TabKind? Tab => TabKind.Trigger;
    protected override bool Qualifies(SimState state, int owner, AttackInfo attack) =>
        attack.Card is { Type: SimCardType.Attack } && state.CurrentPlay?.Owner == owner && attack.Props.IsPoweredAttack();
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Card != null && damage.Play?.Owner == owner && damage.Props.IsPoweredAttack() && AppliesNow(state, owner, ThisPower) ? 3m : 1m;
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower) || BoundAttack(powers.DataOf(ThisPower)) != attack.Id) return One(state);
        var left = powers[ThisPower] - 1;
        SimEngine.SetPowers(state, owner, left <= 0 ? powers.Without(ThisPower) : powers.With(ThisPower, left, data: 0));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

/// <summary>BoneFlute.AfterAttack: block for each attack your Osty makes.</summary>
public sealed class BoneFlute : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack) =>
        owner == Who.You && attack.Dealer == Who.YourOsty && state.You.OstyHp > 0 ? RelicBlock(state, owner) : One(state);
}

// ---- the damage cap and AfterModifyingDamageAmount (Sim/Models/TargetModels.cs and StatModels.cs, deleted 2026-11-24)

/// <summary>HardToKillPower.ModifyDamageCap: at most its amount per damage to its owner; it flashes when it caps.</summary>
public sealed class HardToKillPower : SimModel
{
    public override bool FlashesOnDamageModified => true;
    public override decimal ModifyDamageCap(SimState state, int owner, DamageCtx damage) => damage.Target == owner ? SimEngine.PowerOn(state, owner, ThisPower) : decimal.MaxValue;
}

/// <summary>IntangiblePower.ModifyDamageCap: at most 1 per damage to its owner (its HP-loss cap is in the HP-loss pipeline).</summary>
public sealed class IntangiblePower : SimModel
{
    public override bool FlashesOnDamageModified => true;
    public override decimal ModifyDamageCap(SimState state, int owner, DamageCtx damage) => damage.Target == owner ? 1m : decimal.MaxValue;
    /// <summary>ModifyHpLostAfterOsty: at most 1 HP per damage to its owner (it flashes when it changes one).</summary>
    public override decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount) =>
        damage.Target != owner || amount < 1m ? amount : 1m;
}

/// <summary>
/// SlowPower: powered attacks on its owner deal 10% more per card played this turn (SlowAmount, Data: AfterCardPlayed adds 1
/// for every card played; reset when its side's turn starts). It flashes when it changes damage.
/// </summary>
public sealed class SlowPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override bool FlashesOnDamageModified => true;
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() ? 1m + 0.1m * SimEngine.PowersOf(state, owner).DataOf(ThisPower) : 1m;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower)) return One(state);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers.DataOf(ThisPower) + 1));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

// ---- multiplayer scaling never called (Sim/Models/PlayerModels.cs, deleted 2026-11-24)

/// <summary>
/// BufferPower.ModifyHpLostAfterOstyLate: HP its owner would lose becomes 0 (beta: not from Brightest Flame); when that changes the amount, it
/// loses a stack (AfterModifyingHpLostAfterOsty: Decrement) instead of flashing. (Main's way, MainRule.BufferStopsBrightestFlame, went with it:
/// each branch's own code is read now; the parity board plays beta's, as the installed game is.)
/// </summary>
public sealed class BufferPower : SimModel
{
    public override decimal ModifyHpLostAfterOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) =>
        damage.Target != owner || damage.Card?.Name == CardId.BrightestFlame.Name ? amount : 0m;
    public override void AfterModifyingHpLost(SimState state, int owner, bool afterOsty)
    {
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, powers[ThisPower] <= 1 ? powers.Without(ThisPower) : powers.With(ThisPower, powers[ThisPower] - 1));
        state.LogFired(Name, amount: 0, owner);
    }
}

// ---- where the damage's card is (Sim/Models/StatModels.cs, deleted 2026-11-24)

/// <summary>
/// LethalityPower.ModifyDamageMultiplicative: 1 + amount/100 on the owner's first Attack play each turn (a replay's later
/// plays don't get it; attack plays started this turn: the owner's Turn "Started:Attack").
/// </summary>
public sealed class LethalityPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (!damage.Props.IsPoweredAttack() || damage.Card == null || damage.Play?.Owner != owner) return 1m;
        if (damage.Play.PlayIndex > 0) return 1m;
        var started = SimEngine.TurnOf(state, owner)[SimKeys.Plays(PlayStage.Started, SimCardType.Attack)];
        return started > 1 ? 1m : 1m + SimEngine.PowerOn(state, owner, ThisPower) / 100m;
    }
}

// ---- a card's own method (Sim/Models/StatModels.cs, deleted 2026-11-24)

/// <summary>
/// AimPower: like Vigor, on the owner's powered arrow attacks (FromArrow); Heavy Shot multiplies it by its AimMultiplier.
/// </summary>
public sealed class AimPower : AttackBoundPower
{
    protected override bool Qualifies(SimState state, int owner, AttackInfo attack) =>
        attack.Dealer == owner && attack.Props.IsPoweredAttack() && attack.Props.HasFlag(SimProps.FromArrow);
    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Dealer != owner || !damage.Props.IsPoweredAttack() || !damage.Props.HasFlag(SimProps.FromArrow) || !AppliesNow(state, owner, ThisPower)) return 0m;
        decimal num = SimEngine.PowerOn(state, owner, ThisPower);
        if (damage.Card is { } heavy && heavy.Name == CardId.HeavyShot.Name && heavy.Vars.TryGetValue("AimMultiplier", out var mul)) num *= mul;
        return num;
    }
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var data = powers.DataOf(ThisPower);
        if (!powers.Has(ThisPower) || BoundAttack(data) != attack.Id) return One(state);
        var left = powers[ThisPower] - AmountAtStart(data);
        SimEngine.SetPowers(state, owner, left == 0 ? powers.Without(ThisPower) : powers.With(ThisPower, left, data: 0));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

// ---- an arrow's owner (round fourteen: Sim/Models/ProcPowerModels.cs, ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>YahPower.AfterArrowDislodged: energy the first time each turn (Data 1: already) one of your arrows comes loose.</summary>
public sealed class YahPower : ProcModel
{
    public override TabKind? Tab => TabKind.Energy;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.ArrowDislodged || player != owner || UsedThisTurn(state, owner)) return One(state);
        MarkUsedThisTurn(state, owner);
        return Cause(Fire(state, owner), CardEvent.EnergyGained, Amount(state, owner), owner);
    }
}

/// <summary>Twine.AfterArrowDislodged: block for each of your arrows that comes loose.</summary>
public sealed class Twine : RelicProc
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.ArrowDislodged && player == owner ? RelicBlock(state, owner) : One(state);
}

// ---- a hit's reactions (Sim/Models/EnemyModels.cs, deleted 2026-11-24)

/// <summary>
/// MonarchsGazePower.AfterDamageGiven: each powered hit its owner deals takes its amount of Strength from the target for the turn
/// (MonarchsGazeStrengthDownPower: a temporary Strength loss; Artifact can take it).
/// </summary>
public sealed class MonarchsGazePower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer != owner || !hit.Props.IsPoweredAttack() || hit.Target < 0) return;
        state.LogFired(Name, amount: 0, owner);
        SimEngine.ApplyInHit(state, owner, hit.Target, PowerId.Strength, -SimEngine.PowerOn(state, owner, ThisPower), debuff: true);
    }
}

// ---- reactions to losing HP (Sim/Models/OutcomeModels.cs and ReactionModels.cs, deleted 2026-11-24; Rupture and their base with OutcomeRules.YouLoseHp
// in round sixteen)

/// <summary>The outcome rules only the frozen models still use (Sim/Models/OutcomeModels.cs' OutcomeRules, as they were).</summary>
public static class FrozenRules
{
    /// <summary>You lose HP during the play (its own HP cost, Thorns hitting back), in every branch of an aim: a bonus.</summary>
    public static readonly OutcomeRule YouLoseHp = new(Harmful: false, outcome => outcome.PlayHpLossesMin > 0);
}

/// <summary>A relic or power of yours that reacts to HP you lose (AfterDamageReceived with UnblockedDamage &gt; 0, after Tungsten Rod).</summary>
public abstract class ReactsToYourHpLoss : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => owner == Who.You ? FrozenRules.YouLoseHp : null;
}

/// <summary>RupturePower: Strength when you lose HP on your turn.</summary>
public sealed class RupturePower : ReactsToYourHpLoss { }

/// <summary>SelfFormingClay: block next turn.</summary>
public sealed class SelfFormingClay : ReactsToYourHpLoss { }

/// <summary>EmotionChip: the front orb's passive next turn.</summary>
public sealed class EmotionChip : ReactsToYourHpLoss { }

/// <summary>
/// DemonTongue.AfterDamageReceived: once a turn (RelicUse.UsedThisTurn), on its owner's side's turn, heals the HP they just lost
/// (the HP-loss modifiers already applied).
/// </summary>
public sealed class DemonTongue : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        owner == Who.You && !((RelicUse)SimEngine.RelicsOf(start, owner).DataOf(ThisRelic)).HasFlag(RelicUse.UsedThisTurn) ? FrozenRules.YouLoseHp : null;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked <= 0 || state.EnemyTurnNow || state.Player(owner) is not { Died: false, Hp: < int.MaxValue }) return;
        var relics = SimEngine.RelicsOf(state, owner);
        if (((RelicUse)relics.DataOf(ThisRelic)).HasFlag(RelicUse.UsedThisTurn)) return;
        SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], relics.DataOf(ThisRelic) | (int)RelicUse.UsedThisTurn));
        var player = state.MutablePlayer(owner);
        player.Hp = (int)Math.Min(player.MaxHp, (long)player.Hp + hit.Unblocked);
        state.LogFired(Name, hit.Unblocked, owner);
    }
}

/// <summary>SlipperyPower: at most 1 HP per damage to its owner (AfterOsty); each that loses HP flashes and takes a charge.</summary>
public sealed class SlipperyPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        Who.IsEnemy(owner) && !now.InSome(branch => Triggered(branch, owner)) ? new(Harmful: true, outcome => outcome.InSome(branch => Triggered(branch, owner)), branch => Triggered(branch, owner)) : null;

    /// <summary>Its enemy's flag that a hit took HP through it (SimEnemy.SlipperyTriggered, the engine's until it went: kept in its owner's fields now).</summary>
    private const string TriggeredField = "SlipperyPower.Triggered";

    private static bool Triggered(SimState branch, int owner) => SimEngine.FieldsOf(branch, owner).Has(TriggeredField);

    public override decimal ModifyHpLostAfterOsty(SimState state, int owner, DamageCtx damage, decimal amount) =>
        damage.Target != owner || amount < 1m ? amount : 1m;
    public override void AfterModifyingHpLost(SimState state, int owner, bool afterOsty) { } // it flashes when the damage lands
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked < 1) return;
        state.LogFired(Name, amount: 0, owner);
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, powers[ThisPower] <= 1 ? powers.Without(ThisPower) : powers.With(ThisPower, powers[ThisPower] - 1));
        if (state.Enemy(owner) != null) SimEngine.SetField(state, owner, TriggeredField, 1);
    }
}

// ---- a bonus a play gives up or sets up (Sim/Models/ProcRelicModels.cs and EndOfTurnModels.cs, deleted 2026-11-24)

/// <summary>ArtOfWar / RippleBasin.AfterCardPlayed: the turn's first Attack gives up their end-of-turn bonus (bad for you).</summary>
public abstract class FirstAttackGivesUp : RelicProc
{
    public override bool Harmful => true;
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Attack && SimEngine.TurnOf(state, owner)[SimKeys.Plays(PlayStage.Started, SimCardType.Attack)] == 0 ? Fire(state, owner) : One(state);
}

public sealed class ArtOfWar : FirstAttackGivesUp { }
/// <summary>RippleBasin: also BeforeSideTurnEnd: its block (amount) when its owner played no Attack this turn.</summary>
public sealed class RippleBasin : FirstAttackGivesUp
{
    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner) =>
        // Its owner's Attacks this turn (SimPlayer.AttacksThisTurn, the engine's count until it went: the turn's count of Attack plays now).
        state.TakesPart(owner) && SimEngine.TurnOf(state, owner)[SimKeys.Plays(PlayStage.Started, SimCardType.Attack)] == 0 && Amount(state, owner) > 0 ? Block(state, owner, Amount(state, owner)) : One(state);
}

/// <inheritdoc cref="SpireQoL.Sim.Models.EndOfTurnModel"/>
public abstract class EndOfTurnRelic : RelicProc
{
    public override TabKind? Tab => null;
}

/// <summary>ParryingShield.AfterSideTurnEnd: its damage (amount) to a random hittable enemy when its owner has at least its Block (Data).</summary>
public sealed class ParryingShield : EndOfTurnRelic
{
    /// <summary>Plain when this play makes it fire for sure and ending the turn now might not; crossed when it would for sure now and the play can stop it.</summary>
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        owner != Who.You ? null
        : !now.InEvery(Fired) ? new(Harmful: false, outcome => outcome.InEvery(Fired), InPlay: false)
        : new(Harmful: true, outcome => !outcome.InEvery(Fired), branch => !Fired(branch), InPlay: false);

    /// <summary>It fired as your turn ended (SimState.ParryingShieldFired, the engine's until it went: kept in your fields now).</summary>
    private const string FiredField = "ParryingShield.Fired";

    private static bool Fired(SimState branch) => SimEngine.FieldsOf(branch, Who.You).Has(FiredField);

    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner) || Amount(state, owner) <= 0 || state.Player(owner) is not { } player || player.Block < Data(state, owner)) return One(state);
        if (owner == Who.You) SimEngine.SetField(state, Who.You, FiredField, 1);
        return DamageRandom(state, owner, Amount(state, owner));
    }
}

// ---- a hit's reaction before it lands (round sixteen: Sim/Models/ReactionModels.cs, deleted 2026-11-24). SimEngine.LandOnPlayer, its
// landing, went with it: the same landing is SimEngine.Lands with no dealer and Unpowered, as LandOnPlayer's LandBlockable called it.

/// <summary>
/// ThornsPower.BeforeDamageReceived: a powered attack on its owner (with a dealer) hits the dealer back for its amount
/// (Unpowered | SkipHurtAnim, through the damage math), before the hit lands. You and your teammates take it on block; Osty
/// on his HP. (Your Thorns against an enemy's attack is the enemy turn's.)
/// </summary>
public sealed class ThornsPower : SimModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override bool Harmful => true;
    public override void BeforeDamageReceived(SimState state, int owner, DamageCtx damage, int amount)
    {
        // Main's Thorns answers Omnislice's unpowered splash too (cardSource is Omnislice: MainRule.SplashIsUnpowered).
        var answers = damage.Props.IsPoweredAttack() || state.MainRules.HasFlag(MainRule.SplashIsUnpowered) && damage.Card?.Name == CardId.Omnislice.Name;
        if (damage.Target != owner || owner < 0 || damage.Dealer is not { } dealer || !answers) return;
        var thorns = SimEngine.PowerOn(state, owner, ThisPower);
        if (thorns <= 0) return;
        var name = (state.Enemy(owner)?.Name ?? "Enemy") + " Thorns";
        var hit = SimEngine.CalcDamage(state, thorns, new DamageCtx(owner, dealer == Who.YourOsty ? Who.You : dealer, SimProps.Unpowered | SimProps.SkipHurtAnim, Card: null, Play: null));
        state.LogFired(Name, hit, owner);
        if (dealer == Who.YourOsty)
        {
            SimEngine.OstyLoses(state, Who.You, hit);
        }
        else if (Who.IsPlayer(dealer) && hit > 0) SimEngine.Lands(state, name, dealer, hit, SimProps.Unpowered, dealer: null, card: null);
    }
}

// ---- arrows (round sixteen: Sim/Models/ProcPowerModels.cs and StatModels.cs, deleted 2026-11-24)

/// <summary>ExplosiveArrowsPower.AfterArrowImpaled: its owner's arrow impales an enemy: its amount to every hittable enemy (unpowered).</summary>
public sealed class ExplosiveArrowsPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterArrowImpaled(SimState state, int owner, int target, int shooter) =>
        shooter == owner ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>CoveringFirePower.AfterArrowShot: each shot its owner tries from a card (arrow or not) gives every other living player its amount of block (unpowered). No tab.</summary>
public sealed class CoveringFirePower : ProcModel
{
    public override TabKind? Tab => null; // no tab: the block is your teammates' (decision #25)
    public override IEnumerable<SimState> AfterArrowShot(SimState state, int owner, int shooter)
    {
        if (shooter != owner || state.CurrentPlay == null) return One(state);
        IEnumerable<SimState> states = One(state);
        var amount = Amount(state, owner);
        for (var teammateIndex = 0; teammateIndex < state.Teammates.Count; teammateIndex++)
        {
            var mate = Who.Teammate(teammateIndex);
            if (mate == owner) continue;
            states = states.SelectMany(branch => SimEngine.ProcBlockFor(branch, owner, Name, mate, amount, Unpowered)).ToList();
        }
        if (owner != Who.You) states = states.SelectMany(branch => SimEngine.ProcBlockFor(branch, owner, Name, Who.You, amount, Unpowered)).ToList();
        return states;
    }
}

/// <summary>QuietusPower: multiplies the owner's powered arrow attack by its amount; the attack bound to it removes it.</summary>
public sealed class QuietusPower : AttackBoundPower
{
    protected override bool Qualifies(SimState state, int owner, AttackInfo attack) =>
        attack.Dealer == owner && attack.Props.IsPoweredAttack() && attack.Props.HasFlag(SimProps.FromArrow);
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Dealer == owner && damage.Props.IsPoweredAttack() && damage.Props.HasFlag(SimProps.FromArrow) && AppliesNow(state, owner, ThisPower)
            ? SimEngine.PowerOn(state, owner, ThisPower) : 1m;
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower) || BoundAttack(powers.DataOf(ThisPower)) != attack.Id) return One(state);
        SimEngine.SetPowers(state, owner, powers.Without(ThisPower));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

// ---- a damage term that changes the play (Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>
/// ConquerorPower (on an enemy): Sovereign Blade deals it double (ModifyDamageMultiplicative: `cardSource is SovereignBlade`, a powered attack,
/// on its owner: 2), and its tab shows on a Sovereign Blade played (its code reads whole: the tab is what keeps this model).
/// </summary>
public sealed class ConquerorPower : ProcModel
{
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        owner >= 0 && play.Card.Name == CardId.SovereignBlade.Name && play.PlayIndex == 0 ? Fire(state, owner) : One(state);
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Card?.Name == CardId.SovereignBlade.Name && damage.Props.IsPoweredAttack() && damage.Target == owner ? 2m : 1m;
}

// ---- the stars a play spent, a play's last (round seventeen: Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>
/// BlackHolePower: its amount to every hittable enemy (unpowered) each time its owner gains stars (AfterStarsGained), and after
/// the last play of a card that spent stars (AfterCardPlayed, IsLastInSeries).
/// </summary>
public sealed class BlackHolePower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.StarsGained && player == owner ? DamageAll(state, owner, Amount(state, owner)) : One(state);
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Stars > 0 && play.PlayIndex == play.PlayCount - 1 ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

// ---- a stun of its owner (round seventeen: Sim/Models/ReactionModels.cs, TargetModels.cs and EnemyModels.cs, deleted 2026-11-24)

/// <summary>The outcome rules the frozen stun models use (Sim/Models/OutcomeModels.cs' OutcomeRules.Stuns and KillsAnother, as they were).</summary>
public static class FrozenStunRules
{
    public static OutcomeRule? Stuns(SimOutcome now, int enemy) =>
        Who.IsEnemy(enemy) && !now.StunnedInAll(enemy) ? new(Harmful: false, outcome => outcome.StunnedInAll(enemy)) : null;
    public static OutcomeRule KillsAnother(int enemy) => new(Harmful: true, outcome => outcome.KilledByPlayInAny.Any(killed => killed != enemy));
}

/// <summary>ShriekPower.AfterDamageReceived: HP through that leaves its owner at or below its amount stuns it; the power goes.</summary>
public sealed class ShriekPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => FrozenStunRules.Stuns(now, owner);

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked <= 0 || state.Enemy(owner) is not { Alive: true } enemy || enemy.Hp > enemy.Powers[ThisPower]) return;
        state.LogFired(Name, amount: 0, owner);
        enemy.Powers = enemy.Powers.Without(ThisPower);
        SimEngine.Stun(enemy);
    }
}

/// <summary>
/// FlutterPower: powered attacks on its owner deal its DamageDecrease% (Data; 50 by default); each that gets HP through takes a
/// stack (AfterDamageReceived), and the last stuns it.
/// </summary>
public sealed class FlutterPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => FrozenStunRules.Stuns(now, owner);

    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Target != owner || !damage.Props.IsPoweredAttack()) return 1m;
        var pct = SimEngine.PowersOf(state, owner).DataOf(ThisPower);
        return (pct == 0 ? 50 : pct) / 100m;
    }
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked == 0 || !hit.Props.IsPoweredAttack() || owner < 0) return;
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower)) return;
        var left = powers[ThisPower] - 1;
        SimEngine.SetPowers(state, owner, left <= 0 ? powers.Without(ThisPower) : powers.With(ThisPower, left));
        if (left <= 0 && state.Enemy(owner) is { Alive: true } enemy)
        {
            enemy.Stunned = true;
            enemy.StunnedThisTurn = true;
            state.LogFired(Name, amount: 0, owner);
        }
    }
}

/// <summary>RavenousPower (AfterDeath of an ally): it's stunned.</summary>
public sealed class RavenousPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => Who.IsEnemy(owner) ? FrozenStunRules.KillsAnother(owner) : null;

    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        if (removalPrevented || dead == owner || dead < 0 || state.Enemy(owner) is not { } enemy || enemy.Stunned) return;
        state.LogFired(Name, amount: 0, owner);
        SimEngine.Stun(enemy);
    }
}

// ---- a copy of a card event's card (round seventeen: Sim/Models/ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>BurningSticks.AfterCardExhausted: once a combat, a Skill you exhaust is copied into your hand.</summary>
public sealed class BurningSticks : RelicProc
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Exhausted || player != owner || !Armed(state, owner) || state.EventCard?.Type != SimCardType.Skill) return One(state);
        Disarm(state, owner);
        return MakeInHand(Fire(state, owner), state.EventCard, count: 1, owner); // a clone of the card exhausted
    }
}

// ---- the first play with a melody this turn (round seventeen: Sim/Models/ProcPowerModels.cs, deleted 2026-11-24)

/// <summary>ViolentChordPower.AfterCardPlayed: the first Wah each turn deals its amount to every hittable enemy (unpowered).</summary>
public sealed class ViolentChordPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && Melodies.First(state, play, SimCardTag.Wah) ? DamageAll(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>SongPathPower.AfterCardPlayed: the first Cho each turn gains its amount of block (unpowered).</summary>
public sealed class SongPathPower : ProcModel
{
    public override TabKind? Tab => TabKind.Block;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && Melodies.First(state, play, SimCardTag.Cho) ? Block(state, owner, Amount(state, owner)) : One(state);
}

// ---- a kill of its owner (round eighteen: Sim/Models/ReactionModels.cs, deleted 2026-11-24)

/// <summary>TheGambitPower.AfterDamageReceived: a powered attack that gets HP through kills its owner.</summary>
public sealed class TheGambitPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        Who.IsEnemy(owner) && !now.KilledByItsPowerInAll(owner) ? new(Harmful: false, outcome => outcome.KilledByItsPowerInAll(owner)) : null;

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || !hit.Props.IsPoweredAttack() || hit.Unblocked <= 0 || state.Enemy(owner) is not { } enemy) return;
        enemy.Powers = enemy.Powers.Without(ThisPower);
        state.LogFired(Name, amount: 0, owner);
        enemy.KilledByItsPower = true;
        enemy.Hp = 0;
    }
}

// ---- cards made into a draw pile (round eighteen: Sim/Models/ProcPowerModels.cs and ProcRelicModels.cs, deleted 2026-11-24)

/// <summary>
/// PersonalHivePower.AfterDamageReceived: each powered attack hit on it from a player puts its amount of Dazed into their draw pile at
/// random spots (bad for you), where a later draw can find them. Its tab counts them (decision #161): the hits of the play times its amount.
/// </summary>
public sealed class PersonalHivePower : ProcModel
{
    public override TabKind? Tab => TabKind.CardsMade;
    public override bool Harmful => true;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Dealer is not { } dealer || !Who.IsPlayer(dealer) || !hit.Props.IsPoweredAttack()) return;
        var amount = Amount(state, owner);
        state.LogFired(Name, amount, owner);
        // Each Dazed goes into the attacker's draw pile at a random spot (CardPilePosition.Random), once the hit is over (no created-card hook told).
        for (var i = 0; i < amount; i++) state.PendingIntoDraw = state.PendingIntoDraw.Add(new PendingMade(dealer, CardId.Dazed.Name, Who.None, Made: null));
    }
}

/// <summary>BiiigHug.AfterShuffle: a Soot into your draw pile at a random spot on every shuffle (bad for you), where a later draw can find it.</summary>
public sealed class BiiigHug : RelicProc
{
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Shuffled && player == owner ? Fire(state, owner).SelectMany(branch => SimEngine.IntoDrawPile(branch, owner, CardId.Soot.Name)).ToList() : One(state);
}
// ---- summons (round nineteen: Sim/Models/ProcPowerModels.cs, deleted 2026-11-25)

/// <summary>DevourLifePower.AfterCardPlayed: each Soul its owner plays summons its amount (Osty).</summary>
public sealed class DevourLifePower : ProcModel
{
    public override TabKind? Tab => TabKind.Summon;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Name == CardId.Soul.Name ? Fire(state, owner, Amount(state, owner)) : One(state);
}

/// <summary>
/// SicEmPower (yours, on an enemy; InstancedPerApplier).AfterDamageGiven: each time its applier's Osty damages the enemy that has it,
/// its applier summons its amount (OstyCmd.Summon). Owner: the enemy. Only yours is read (SimReaders.Powers: a teammate's instance
/// reacts to their Osty, whose hits aren't simulated in your turn).
/// </summary>
public sealed class SicEmPower : ProcModel
{
    public override TabKind? Tab => TabKind.Summon;
    public override void AfterDamageGiven(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer == Who.YourOsty && hit.Target == owner && hit.Total > 0 && Amount(state, owner) > 0) state.LogFired(Name, Amount(state, owner), owner);
    }
}

// ---- round twenty-one: what a model keeps in its own data, a card or a play (Sim/Models/ProcPowerModels.cs, BlockModels.cs), deleted 2026-11-25

/// <summary>SerpentFormPower: damage (unpowered) to a random hittable enemy for each card its owner plays.</summary>
public sealed class SerpentFormPower : BoundPower
{
    public override TabKind? Tab => TabKind.Damage;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => amount > 0 ? DamageRandom(state, owner, amount) : One(state);
}

/// <summary>CalamityPower: each Attack its owner plays adds its amount of random Attacks to their hand (cards created).</summary>
public sealed class CalamityPower : BoundPower
{
    protected override bool Binds(SimCardPlay play) => play.Card.Type == SimCardType.Attack;
    protected override IEnumerable<SimState> Act(SimState state, int owner, SimCardPlay play, int amount) => MakeInHand(Fire(state, owner), card: null, amount, owner); // random Attacks: no class to tell
}

/// <summary>
/// JugglingPower: the third Attack its owner plays each turn (its own count, Data) is copied into their hand, its amount of times
/// (BeforeCardPlayed counts and binds the third; AfterCardPlayed adds the copies). (Main's way, MainRule.JugglingCopiesBeforeThePlay, went with
/// it: each branch's own code is read now; the parity board plays beta's, as the installed game is.)
/// </summary>
public sealed class JugglingPower : ProcModel
{
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || play.Card.Type != SimCardType.Attack) return One(state);
        var count = Data(state, owner) + 1;
        Set(state, owner, Amount(state, owner), count);
        if (count != 3) return One(state);
        Bind(state, owner, Amount(state, owner));
        return One(state);
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && TakeBound(state, owner) is { } bound ? MakeInHand(Fire(state, owner), play.Card, bound, owner) : One(state);
}

/// <summary>
/// StretchPower: BeforeCardPlayed binds the first play of its owner's that gains block (Data 1: bound to the play in progress);
/// that play's powered block gets the amount it had when the play started (ModifyBlockAdditive, v0.114.0: amountWhenCardStarted); AfterCardPlayed of that play spends the amount it had when
/// the play started, if the bonus was given (Data 2: bound and given). The amount at the start lives in the high bits. (Its GainsBlock was the card's
/// or its enchantment's then: SimCard.GainsBlock is the card's own now, SimCard.EnchantmentGainsBlock its enchantment's.)
/// </summary>
public sealed class StretchPower : SimModel
{
    public override TabKind? Tab => TabKind.Trigger;
    private const int Bound = 1, Gave = 2;

    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (play.Owner != owner || !play.Card.GainsBlock || !powers.Has(ThisPower) || (powers.DataOf(ThisPower) & Bound) != 0) return One(state);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], Bound | (powers[ThisPower] << 4)));
        return One(state);
    }

    public override decimal ModifyBlockAdditive(SimState state, int owner, BlockCtx block)
    {
        if (block.Card == null || block.Play?.Owner != owner || !block.Props.IsPoweredBlock()) return 0m;
        var powers = SimEngine.PowersOf(state, owner);
        // v0.114.0: the amount it had when the play started (internalData.amountWhenCardStarted), whatever the play gave it since.
        var data = powers.DataOf(ThisPower);
        return (data & Bound) != 0 ? data >> 4 : 0m;
    }

    public override void AfterModifyingBlockAmount(SimState state, int owner, int amount, SimCardPlay? play)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if ((powers.DataOf(ThisPower) & Bound) != 0) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers.DataOf(ThisPower) | Gave));
    }

    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var data = powers.DataOf(ThisPower);
        if (play.Owner != owner || (data & Bound) == 0) return One(state);
        if ((data & Gave) == 0)
        {
            SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data: 0));
            return One(state);
        }
        var left = powers[ThisPower] - (data >> 4);
        SimEngine.SetPowers(state, owner, left <= 0 ? powers.Without(ThisPower) : powers.With(ThisPower, left, data: 0));
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

/// <summary>
/// InterceptPower.ModifyDamageMultiplicative: powered attacks on its owner deal × (players covered + 1): its amount is the count. (Sim/Models/
/// TargetModels.cs, deleted 2026-11-25: its count is its own data's coveredCreatures.Count now, which CoveredPower.AfterApplied adds to.)
/// </summary>
public sealed class InterceptPower : SimModel
{
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() ? SimEngine.PowerOn(state, owner, ThisPower) + 1 : 1m;
}

/// <summary>
/// Pael's Legion (relic): Amount is its cooldown (turns), Data 1 while a play is bound. Off cooldown, a card's block from its
/// owner is doubled (ModifyBlockMultiplicative) for the first play whose block lands (AfterModifyingBlockAmount binds it);
/// AfterCardPlayed of that play flashes and starts the cooldown (its Turns var: the counter's own value when read).
/// </summary>
public sealed class PaelsLegion : SimModel
{
    /// <summary>Its Data: a play is bound to have its block doubled (the game's AffectedCardPlay).</summary>
    public const int BoundToPlay = 1;
    public override TabKind? Tab => TabKind.Trigger;
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block)
    {
        if (!block.Props.IsCardOrMonsterMove() || block.Card == null || block.Play?.Owner != owner) return 1m;
        var relics = SimEngine.RelicsOf(state, owner);
        return relics[ThisRelic] > 0 ? 1m : 2m; // bound or not: within one play, the play in progress is the bound one
    }
    public override void AfterModifyingBlockAmount(SimState state, int owner, int amount, SimCardPlay? play)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        if (amount > 0 && play != null && relics[ThisRelic] <= 0) SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], data: BoundToPlay));
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        if (relics.DataOf(ThisRelic) != BoundToPlay) return One(state);
        state.LogFired(Name, amount: 0, owner);
        SimEngine.SetRelics(state, owner, relics.With(ThisRelic, amount: 2, data: 0)); // Turns: 2 (PaelsLegion.CanonicalVars)
        return One(state);
    }
}

// ---- round twenty-two: a monster's own state set (Sim/Models/OutcomeModels.cs), deleted 2026-11-25
// ImbalancedPower's frozen copy went in round twenty-three with what it judged (the engine's SimEnemy.FirstHitFullyBlocked, decision #273): its
// parity was proven in round twenty-two, and its tabs stay held to the recording made with it (MonsterStateTabParityTests).

// ---- round twenty-two: a card kept as its card play's identity (Sim/Models/StatModels.cs, BlockModels.cs), deleted 2026-11-25

/// <summary>
/// Pen Nib (relic): Amount is AttacksPlayed (0-9). Data 1 while a card the game is playing right now is bound to be doubled
/// (AttackToDouble, read mid-play: no card simulated here is that card, so none is doubled), 2 while a play simulated here is.
/// BeforeCardPlayed counts your Attack plays (each play of a replay); the one that brings it to 0 binds itself (and flashes);
/// its powered hits from that play deal double (ModifyDamageMultiplicative); AfterCardPlayed of that play unbinds.
/// </summary>
public sealed class PenNib : SimModel
{
    /// <summary>Its Data: the card the game is playing right now is the doubled one (AttackToDouble), or a play simulated here is.</summary>
    public const int GameCardBound = 1, SimulatedPlayBound = 2;
    public override TabKind? Tab => TabKind.Trigger;
    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (!damage.Props.IsPoweredAttack() || damage.Card == null) return 1m;
        if (!(damage.Dealer == owner || (owner == Who.You && damage.Dealer == Who.YourOsty))) return 1m;
        var relics = SimEngine.RelicsOf(state, owner);
        if (relics.DataOf(ThisRelic) == SimulatedPlayBound) return damage.Play != null ? 2m : 1m;
        if (relics.DataOf(ThisRelic) == GameCardBound) return 1m; // the game's card mid-play is the doubled one
        return damage.Play == null && relics[ThisRelic] == 9 ? 2m : 1m; // not being played (a preview): the next attack is the 10th
    }
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Card.Type != SimCardType.Attack || play.Owner != owner) return One(state);
        var relics = SimEngine.RelicsOf(state, owner);
        var count = (relics[ThisRelic] + 1) % 10;
        SimEngine.SetRelics(state, owner, relics.With(ThisRelic, count, count == 0 ? SimulatedPlayBound : relics.DataOf(ThisRelic)));
        if (count == 0) state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        if (relics.DataOf(ThisRelic) == SimulatedPlayBound && play.Owner == owner) SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], data: 0));
        return One(state);
    }
}

/// <summary>
/// Vambrace (relic): Data bit 1 = a card is bound (its block was doubled), bit 2 = block gained this combat. Until then, a card's
/// block from its owner is doubled; the first time that lands it flashes and binds the card (AfterModifyingBlockAmount);
/// AfterCardPlayed of that card marks block gained this combat (so a replay's later plays aren't doubled).
/// </summary>
public sealed class Vambrace : SimModel
{
    /// <summary>Its Data: a card is bound (its block was doubled: the game's TriggeringCard), block gained this combat.</summary>
    public const int Bound = 1, GainedThisCombat = 2;
    public override TabKind? Tab => TabKind.Trigger;
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block)
    {
        if (!block.Props.IsCardOrMonsterMove() || block.Card == null || block.Play?.Owner != owner) return 1m;
        return (SimEngine.RelicsOf(state, owner).DataOf(ThisRelic) & GainedThisCombat) != 0 ? 1m : 2m;
    }
    public override void AfterModifyingBlockAmount(SimState state, int owner, int amount, SimCardPlay? play)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        if (amount <= 0 || play == null) return;
        if ((relics.DataOf(ThisRelic) & Bound) == 0) state.LogFired(Name, amount: 0, owner);
        SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], relics.DataOf(ThisRelic) | Bound));
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        var relics = SimEngine.RelicsOf(state, owner);
        var data = relics.DataOf(ThisRelic);
        if (play.Owner == owner && (data & Bound) != 0 && (data & GainedThisCombat) == 0) SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], data: GainedThisCombat));
        return One(state);
    }
}

// ---- round twenty-three: a card kept from a damage's card (Sim/Models/ReactionModels.cs), deleted 2026-11-25

/// <summary>
/// CurlUpPower: a powered hit from a card on its owner binds that card (Data 1: the play in progress); AfterCardPlayed of that
/// play gives it its amount of block (unpowered) and the power goes.
/// </summary>
public sealed class CurlUpPower : SimModel
{
    /// <summary>Its Data: a card in play hit it (the one whose play gives it block).</summary>
    private const int BoundToPlay = 1;
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || !hit.Props.IsPoweredAttack() || hit.Card == null || state.CurrentPlay == null) return;
        var powers = SimEngine.PowersOf(state, owner);
        if (powers.Has(ThisPower)) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data: BoundToPlay));
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (state.Enemy(owner) is not { } enemy || enemy.Powers.DataOf(ThisPower) != BoundToPlay) return One(state);
        enemy.Block += enemy.Powers[ThisPower];
        enemy.Powers = enemy.Powers.Without(ThisPower);
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }
}

// ---- round twenty-three: a monster's own method, its other powers removed (Sim/Models/ReactionModels.cs), deleted 2026-11-25

/// <summary>
/// PlowPower.AfterDamageReceived: HP through that leaves its owner at or below its amount: it flashes, loses its Strength,
/// is stunned, and the power goes.
/// </summary>
public sealed class PlowPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => OutcomeRules.Stuns(now, owner);

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked <= 0 || state.Enemy(owner) is not { Alive: true } enemy || enemy.Hp > enemy.Powers[ThisPower]) return;
        state.LogFired(Name, amount: 0, owner);
        enemy.Powers = enemy.Powers.Without(PowerId.Strength).Without(ThisPower);
        SimEngine.Stun(enemy);
    }
}

// ---- round twenty-four: creatures a death adds and a revive (Sim/Models/OutcomeModels.cs), deleted 2026-11-25

/// <summary>InfestedPower: its death releases what infests it.</summary>
public sealed class InfestedPower : DeathSetsOff { }

/// <summary>SteamEruptionPower: its death erupts.</summary>
public sealed class SteamEruptionPower : DeathSetsOff { }

/// <summary>StockPower: while stock is left, a new Axebot takes its place when it dies (and attacks this enemy turn).</summary>
public sealed class StockPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        Who.IsEnemy(owner) && SimEngine.PowerOn(start, owner, ThisPower) > 0 ? OutcomeRules.KillsIt(owner) : null;
}

// ---- round twenty-four: a command on another creature (Sim/Models/OutcomeModels.cs), deleted 2026-11-25

/// <summary>CompostPower.AfterDeath (yours or a teammate's): its amount of energy for every living player on your side when an enemy dies.</summary>
public sealed class CompostPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => Who.IsPlayer(owner) ? OutcomeRules.KillsOne : null;
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        if (!Who.IsPlayer(owner) || !Who.IsEnemy(dead)) return;
        var amount = SimEngine.PowerOn(state, owner, ThisPower);
        if (amount <= 0) return;
        state.LogFired(Name, amount, owner);
        foreach (var player in state.PlayerIds.Where(id => state.Player(id) is { Died: false }).ToList()) SimEngine.Raise(state, CardEvent.EnergyGained, player, amount, Name);
    }
}

// ---- round twenty-five: a parity proof of a class read whole (Sim/Models/ReactionModels.cs), deleted 2026-11-25

/// <summary>HardenedShellPower: at most what's left this turn (Data) of HP lost (BeforeOstyLate); HP it loses uses that up (AfterDamageReceived).</summary>
public sealed class HardenedShellPower : SimModel
{
    public override decimal ModifyHpLostBeforeOstyLate(SimState state, int owner, DamageCtx damage, decimal amount) =>
        damage.Target != owner || amount == 0m ? amount : Math.Min(amount, Math.Max(0, SimEngine.PowersOf(state, owner).DataOf(ThisPower)));
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked == 0) return;
        var powers = SimEngine.PowersOf(state, owner);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], Math.Max(0, powers.DataOf(ThisPower) - hit.Unblocked)));
    }
    /// <summary>BeforeSideTurnStart: what it took this turn starts over as any side's turn starts (no test of the side), before any AfterSideTurnStart.</summary>
    public override IEnumerable<SimState> BeforeSideTurnStart(SimState state, int owner)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (powers.Has(ThisPower)) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers[ThisPower]));
        return One(state);
    }
}

// ---- round twenty-five: a parity proof of a class read whole (Sim/Models/EndOfTurnModels.cs), deleted 2026-11-25

/// <summary>MagicBombPower.AfterSideTurnEnd: while its applier lives, its amount to its owner (unpowered, dealt by its owner), then it goes.</summary>
public sealed class MagicBombPower : TurnEndDebuff
{
    /// <summary>Instanced, but nothing in the game applies it (Magi Knight's MAGIC_BOMB is an attack): it's never on anyone twice.</summary>
    public override bool Instanced => true;
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner) || ApplierDead(state, owner, ThisPower)) return One(state);
        var amount = Amount(state, owner);
        SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).Without(ThisPower));
        return Hurt(state, owner, amount, Unpowered, selfDealt: true);
    }
}


// ---- round twenty-five: a value the reader can't follow, Math.Pow (Sim/Models/BlockModels.cs), deleted 2026-11-25

/// <summary>ShadowmeldPower.ModifyBlockMultiplicative: 2^amount on its owner's block.</summary>
public sealed class ShadowmeldPower : SimModel
{
    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block) =>
        block.Target == owner ? (decimal)Math.Pow(2.0, SimEngine.PowerOn(state, owner, ThisPower)) : 1m;
}

// ---- round twenty-six: a value the reader can't follow, a nullable's GetValueOrDefault (Sim/Models/EndOfTurnModels.cs), deleted 2026-11-25

/// <summary>InsatiableDominionPower.AfterSideTurnEndLate: its Damage (2 + its owner's turn number, unpowered, no dealer) to its owner.</summary>
public sealed class InsatiableDominionPower : TurnEndDebuff
{
    public override IEnumerable<SimState> AfterSideTurnEndLate(SimState state, int owner) =>
        state.TakesPart(owner) ? Hurt(state, owner, SimEngine.Var(state, owner, Name, "Damage", fallback: 0), Unpowered, selfDealt: false) : One(state);
}

// ---- round twenty-seven: the block hooks, AfterBlockBroken and ShouldClearBlock (Sim/Models/OutcomeModels.cs, ReactionModels.cs), deleted 2026-11-25

/// <summary>
/// HandDrill.AfterBlockBroken: Vulnerable (its VulnerablePower value) on an enemy whose block its owner (or their Osty) breaks, so
/// the rest of the attack hits harder. A bonus when every branch of an aim breaks one.
/// </summary>
public sealed class HandDrill : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        owner == Who.You ? new(Harmful: false, outcome => outcome.PlayBreaksBlockInAll) : null;
    public override void AfterBlockBroken(SimState state, int owner, int target, int? breaker)
    {
        if (!Who.IsEnemy(target) || !(breaker == owner || (owner == Who.You && breaker == Who.YourOsty))) return;
        SimEngine.ApplyInHit(state, owner, target, PowerId.Vulnerable, SimEngine.Var(state, owner, Name, "VulnerablePower", fallback: 2), debuff: true);
        state.LogFired(Name, amount: 0, owner);
    }
}

/// <summary>BurrowedPower.AfterBlockBroken: breaking its owner's block stuns it, and the power goes (with its block-keeping).</summary>
public sealed class BurrowedPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => FrozenStunRules.Stuns(now, owner);

    public override void AfterBlockBroken(SimState state, int owner, int target, int? breaker)
    {
        if (target != owner || state.Enemy(owner) is not { } enemy) return;
        SimEngine.Stun(enemy);
        enemy.Powers = enemy.Powers.Without(ThisPower);
        state.LogFired(Name, amount: 0, owner);
    }

    /// <summary>
    /// BurrowedPower.ShouldClearBlock, as the engine kept it before the conversion (SimEnemy.Barricade was Barricade or Burrowed): its owner's
    /// block is kept as its turn starts.
    /// </summary>
    public override bool ShouldClearBlock(SimState state, int owner, int creature) => creature != owner;
}

// ---- round twenty-seven: the play's result location (Sim/Models/ProcPowerModels.cs), deleted 2026-11-25

/// <summary>
/// ReboundPower.ModifyCardPlayResultLocation, decided once before a card play's plays: its owner's card bound for their discard pile goes on
/// top of their draw pile; AfterModifyingCardPlayResultLocation uses a stack (PowerCmd.Decrement). Where the card lands isn't followed
/// further, as Nostalgia's.
/// </summary>
public sealed class ReboundPower : SimModel
{
    public override SimResultLocation ModifyCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location) =>
        play.Owner == owner && location == SimResultLocation.Default ? SimResultLocation.DrawTop : location;

    public override void AfterModifyingCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location)
    {
        if (play.Owner == owner) SimEngine.DecrementPowerHere(state, owner, ThisPower);
    }
}

// ---- round twenty-seven: the power amount given (Sim/Models/ReactionModels.cs), deleted 2026-11-25

/// <summary>
/// Snecko Skull (relic, amount = its Poison var, as the adapter read it: SimReaders.RelicAmountVars): poison its owner gives gets that much more
/// (ModifyPowerAmountGivenAdditive). Answered in the engine's one pass of ModifyPowerAmountGiven then (now its multiplicative pass's).
/// </summary>
public sealed class SneckoSkull : SimModel
{
    public override int ModifyPowerAmountGiven(SimState state, int owner, PowerId power, int amount, int? applier, int target, bool debuff)
    {
        if (power != PowerId.Poison || applier != owner) return amount;
        state.LogFired(Name, amount: 0, owner);
        return amount + SimEngine.RelicsOf(state, owner)[ThisRelic];
    }
}

// ---- round twenty-eight: the round number and the players' count (Sim/Models/EndOfTurnModels.cs), deleted 2026-11-25

/// <summary>PlatingPower.BeforeSideTurnEndEarly: its amount of block (unpowered).</summary>
public sealed class PlatingPower : EndOfTurnModel
{
    public override IEnumerable<SimState> BeforeSideTurnEndEarly(SimState state, int owner) =>
        state.TakesPart(owner) && Amount(state, owner) > 0 ? Block(state, owner, Amount(state, owner)) : One(state);
}

// ---- round twenty-eight: the fight's log asked of two card types in one question (Sim/Models/ProcPowerModels.cs), deleted 2026-11-25

/// <summary>
/// NostalgiaPower.ModifyCardPlayResultLocation, decided once before a card play's plays: its owner's Attack or Skill bound for their
/// discard pile (not exhausting, not sent elsewhere) goes on top of their draw pile while fewer than its amount of their Attack and Skill
/// plays started this turn; AfterModifyingCardPlayResultLocation flashes. Where the card lands isn't followed further (its tag).
/// </summary>
public sealed class NostalgiaPower : ProcModel
{
    public override SimResultLocation ModifyCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location)
    {
        if (!Mine(play, owner) || play.Card.Type is not (SimCardType.Attack or SimCardType.Skill) || play.Card.ExhaustsSelf || location != SimResultLocation.Default) return location;
        var turn = SimEngine.TurnOf(state, owner);
        var started = turn[SimKeys.Plays(PlayStage.Started, SimCardType.Attack)] + turn[SimKeys.Plays(PlayStage.Started, SimCardType.Skill)];
        return started < Amount(state, owner) ? SimResultLocation.DrawTop : location;
    }

    public override void AfterModifyingCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location) => Fire(state, owner);
}

// ---- round twenty-eight: an orb evoked by a power (Sim/Models/EndOfTurnModels.cs), deleted 2026-11-25

/// <summary>ConsumingShadowPower.AfterSideTurnEnd: its owner's last orb is evoked, its amount of times (OrbCmd.EvokeLast).</summary>
public sealed class ConsumingShadowPower : EndOfTurnModel
{
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner)
    {
        if (!state.TakesPart(owner)) return One(state);
        IEnumerable<SimState> states = One(state);
        for (var i = 0; i < Amount(state, owner); i++) states = states.SelectMany(branch => SimEngine.EvokeLast(branch, owner)).ToList();
        return states;
    }
}

// ---- Asleep and Slumber (Sim/Models/ReactionModels.cs, deleted 2026-11-25)

/// <summary>AsleepPower.AfterDamageReceived: HP through its owner's block (any source) wakes it: Plating goes, it's stunned, the power goes.</summary>
public sealed class AsleepPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        Who.IsEnemy(owner) && now.UnblockedMax(owner) < 1 ? new(Harmful: true, outcome => outcome.UnblockedMax(owner) >= 1, branch => (branch.Enemy(owner)?.UnblockedInstances ?? 0) >= 1) : null;

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked == 0 || state.Enemy(owner) is not { } enemy) return;
        enemy.Powers = enemy.Powers.Without(PowerId.Plating).Without(ThisPower);
        SimEngine.Stun(enemy);
        state.LogFired(Name, amount: 0, owner);
    }

    /// <summary>BeforeSideTurnEndVeryEarly: as its owner's side's turn ends on its last stack, its Plating goes (PowerCmd.Remove).</summary>
    public override IEnumerable<SimState> BeforeSideTurnEndVeryEarly(SimState state, int owner)
    {
        if (state.EndsTheirTurn(owner) && SimEngine.PowersOf(state, owner) is var powers && powers[ThisPower] <= 1 && powers.Has(PowerId.Plating))
            SimEngine.RemovePower(state, owner, PowerId.Plating);
        return One(state);
    }

    /// <summary>
    /// AfterSideTurnEnd: as its owner's side's turn ends, it goes down by one (PowerCmd.Decrement); the last stack going wakes it
    /// (LagavulinMatriarch.WakeUpMove), which isn't followed.
    /// </summary>
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) => SlumberPower.TickDown(state, owner, ThisPower, Name);
}

/// <summary>SlumberPower.AfterDamageReceived: each damage that gets HP through takes a stack; the last stuns it.</summary>
public sealed class SlumberPower : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) =>
        Who.IsEnemy(owner) && SimEngine.PowerOn(start, owner, ThisPower) is var stacks && now.UnblockedMax(owner) < stacks
            ? new(Harmful: true, outcome => outcome.UnblockedMax(owner) >= stacks, branch => (branch.Enemy(owner)?.UnblockedInstances ?? 0) >= stacks) : null;

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Unblocked == 0 || state.Enemy(owner) is not { } enemy) return;
        var left = enemy.Powers[ThisPower] - 1;
        enemy.Powers = left <= 0 ? enemy.Powers.Without(ThisPower) : enemy.Powers.With(ThisPower, left);
        if (left <= 0)
        {
            SimEngine.Stun(enemy);
            state.LogFired(Name, amount: 0, owner);
        }
    }

    /// <summary>
    /// AfterSideTurnEnd: as its owner's side's turn ends, it goes down by one (PowerCmd.Decrement); the last stack going wakes it
    /// (SlumberingBeetle.WakeUpMove), which isn't followed.
    /// </summary>
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner) => TickDown(state, owner, ThisPower, Name);

    /// <summary>
    /// Asleep's and Slumber's turn's end (their AfterSideTurnEnd, participants.Contains(base.Owner)): a stack less; at none, the wake move their
    /// code sets on its monster is unknown there (SimState.UnmodelledAtTheirTurnEnd).
    /// </summary>
    internal static IEnumerable<SimState> TickDown(SimState state, int owner, PowerId power, string name)
    {
        if (!state.EndsTheirTurn(owner) || !SimEngine.PowersOf(state, owner).Has(power)) return One(state);
        SimEngine.DecrementPowerHere(state, owner, power);
        if (!SimEngine.PowersOf(state, owner).Has(power)) state.Unmodelled ??= $"{name}'s last stack goes as its side's turn ends: the wake move its code sets isn't followed";
        return One(state);
    }
}

// ---- round fifty-nine: the attack's results (Sim/Models/ReactionModels.cs), deleted 2026-11-28

/// <summary>
/// SkittishPower: once per turn (Data bit 1), after an attack from a card (a Move) whose first hit on its owner got HP through
/// (bit 4; bit 2 marks the first hit seen this attack), it gains its amount of block (AfterAttack).
/// </summary>
public sealed class SkittishPower : SimModel
{
    /// <summary>Its Data: block gained this turn (HasGainedBlockThisTurn); this attack's first hit was seen, and it got HP through.</summary>
    public const int UsedThisTurn = 1;
    private const int FirstHitSeen = 2, FirstHitGotThrough = 4;
    public override TabKind? Tab => TabKind.Trigger;
    public override bool Harmful => true;
    public override IEnumerable<SimState> BeforeAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (powers.Has(ThisPower)) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers.DataOf(ThisPower) & UsedThisTurn));
        return One(state);
    }
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || state.CurrentAttack == 0) return;
        var powers = SimEngine.PowersOf(state, owner);
        var data = powers.DataOf(ThisPower);
        if (!powers.Has(ThisPower) || (data & FirstHitSeen) != 0) return;
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data | FirstHitSeen | (hit.Unblocked != 0 ? FirstHitGotThrough : 0)));
    }
    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        if (state.Enemy(owner) is not { } enemy) return One(state);
        var data = enemy.Powers.DataOf(ThisPower);
        if ((data & UsedThisTurn) != 0 || (data & FirstHitGotThrough) == 0 || !attack.Props.Has(SimProps.Move) || attack.Card == null) return One(state);
        enemy.Block += enemy.Powers[ThisPower];
        enemy.Powers = enemy.Powers.With(ThisPower, enemy.Powers[ThisPower], data: UsedThisTurn);
        state.LogFired(Name, amount: 0, owner);
        return One(state);
    }

    /// <summary>Its AfterSideTurnEnd acts on the other side's turn ending: never on its owner's, an enemy's.</summary>
    public override bool MayActOnTheEnemiesSide(SimState state, string hook, int owner) => Overrides(hook) && !Who.IsEnemy(owner);

    /// <summary>AfterSideTurnEnd: the other side's turn ending (side != base.Owner.Side) clears HasGainedBlockThisTurn.</summary>
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner)
    {
        if (Who.IsEnemy(owner) == state.EnemiesSideNow || SimEngine.PowersOf(state, owner) is not { } powers || !powers.Has(ThisPower)) return One(state);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers.DataOf(ThisPower) & ~UsedThisTurn));
        return One(state);
    }
}

// ---- round sixty: the attack's hits, a local counter and a list's removal (Sim/Models/ReactionModels.cs), deleted 2026-11-28

/// <summary>
/// SuckPower (decompile v0.114.0: Fossil Stalker's): after its owner's own attack on the other side (AfterAttack, a powered attack: a move's), Strength of
/// its amount for each of the attack's hits that got HP through on anyone it hit (each hit's results over every player; a hit on a pet leaves out its
/// owner's result). A dev review: Lash's two hits got through, Fossil Stalker gained 6 Strength, and its next Latch hit for 18 where 12 was projected.
/// Its Data while the attack runs: the hit being followed (index + 1, bits 16 to 23), the hits counted (bits 24 and up), and that hit's players: those it
/// got HP through to (bits 0 to 7: you 0, teammate k k + 1), those whose pet it landed on (bits 8 to 15). Cleared as the attack ends.
/// </summary>
public sealed class SuckPower : SimModel
{
    private const int HitShift = 16, CountShift = 24, PetShift = 8, PlayersMask = 0xFF, HitMask = 0xFF << HitShift, OneHit = 1;
    /// <summary>A pet's own result through (its owner's place among the players' bits, never masked by a pet's hit).</summary>
    private const int PetThrough = 1 << 7;

    private static int PlayerBit(int player) => 1 << (player == Who.You ? 0 : 1 + Who.TeammateIndex(player));

    /// <summary>A hit's results through to anyone, its pets' owners left out (a pet's own result counts, in its owner's place).</summary>
    private static bool HitGotThrough(int data) => (data & PlayersMask & ~((data >> PetShift) & PlayersMask)) != 0;

    /// <summary>The followed hit closed: counted when it got through, its players cleared.</summary>
    private static int Closed(int data) =>
        ((data >> CountShift) + (HitGotThrough(data) ? OneHit : 0)) << CountShift | (data & HitMask);

    public override IEnumerable<SimState> BeforeAttack(SimState state, int owner, AttackInfo attack)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (attack.Dealer == owner && powers.Has(ThisPower)) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data: 0));
        return One(state);
    }

    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Dealer != owner || state.CurrentAttack == 0 || !Who.IsEnemy(owner) || Who.IsEnemy(hit.Target)) return;
        var powers = SimEngine.PowersOf(state, owner);
        if (!powers.Has(ThisPower)) return;
        var data = powers.DataOf(ThisPower);
        if ((data & HitMask) >> HitShift != state.CurrentHit + OneHit) data = Closed(data) & ~HitMask | (state.CurrentHit + OneHit) << HitShift;
        if (Who.IsPet(hit.Target))
        {
            var petOwner = Who.PetOwnerOf(hit.Target);
            if (petOwner != Who.None) data |= PlayerBit(petOwner) << PetShift;
            // The pet's own result: through when it lost HP, standing in for its owner's.
            if (hit.Unblocked > 0 && petOwner != Who.None) data |= PetThrough;
        }
        else if (hit.Unblocked > 0 && Who.IsPlayer(hit.Target)) data |= PlayerBit(hit.Target);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data));
    }

    public override IEnumerable<SimState> AfterAttack(SimState state, int owner, AttackInfo attack)
    {
        if (attack.Dealer != owner || !attack.Props.Has(SimProps.Move) || state.Enemy(owner) is not { } enemy || !enemy.Powers.Has(ThisPower)) return One(state);
        var data = enemy.Powers.DataOf(ThisPower);
        var hits = data == 0 ? 0 : Closed(data) >> CountShift;
        enemy.Powers = enemy.Powers.With(ThisPower, enemy.Powers[ThisPower], data: 0);
        if (hits == 0) return One(state);
        state.LogFired(Name, amount: 0, owner);
        return SimEngine.ApplyAndTell(state, owner, owner, PowerId.Strength, enemy.Powers[ThisPower] * hits, debuff: false);
    }
}

// ---- round sixty-one: every HP change told (Sim/Models/OutcomeModels.cs, ProcPowerModels.cs), deleted 2026-11-28

/// <summary>
/// RedSkull: Strength once your HP is at or below its threshold (AfterCurrentHpChanged), worked out on your max HP as it stands (Threshold); a
/// bonus when every branch of an aim takes you there from above it.
/// </summary>
public sealed class RedSkull : SimModel
{
    /// <summary>Its Data once its Strength is given (RedSkull.StrengthApplied); 0 before.</summary>
    public const int StrengthGiven = 1;

    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner)
    {
        if (owner != Who.You) return null;
        var hp = start.You.Hp;
        var threshold = Threshold(start, owner, start.You);
        return hp > threshold ? new(Harmful: false, outcome => outcome.PlayHpLostMin > 0 && hp - outcome.PlayHpLostMin <= threshold) : null;
    }

    /// <summary>
    /// The HP at or below which it gives its Strength: RedSkull.ModifyStrengthIfNecessary's owner is above it while CurrentHp &gt; MaxHp × HpThreshold / 100, on
    /// their max HP as it stands, so a max HP lost or gained in the simulation (Brightest Flame, Paper Cuts) moves it; from its HpThreshold value (the
    /// adapter reads every relic's values), the whole HP below it (HP is whole). Without that value (a test's, an older report's) or a max HP known, the HP
    /// the adapter worked it out to (its amount).
    /// </summary>
    private int Threshold(SimState state, int owner, SimPlayer player) =>
        player.MaxHp != int.MaxValue && SimEngine.VarValue(state, owner, Name, "HpThreshold", fallback: -1m) is var percent and >= 0m
            ? (int)Math.Floor(player.MaxHp * percent / 100m)
            : SimEngine.RelicsOf(state, owner)[ThisRelic];

    /// <summary>
    /// RedSkull.AfterCurrentHpChanged (ModifyStrengthIfNecessary), on any creature's HP change (decision #424: a hit's, a heal's, a kill's, an HP set; it
    /// asks its owner's HP, decision #342): its owner's HP at its threshold or below with no Strength given gives it at once (StrengthApplied: Data),
    /// so a hit after it in the same play has it (Hemokinesis' own HP cost, then its attack: a dev review report, Hemokinesis at 42/80 hit for 28,
    /// predicted 24); back above it with its Strength given takes the Strength off (PowerCmd.Apply of minus it) and clears StrengthApplied.
    /// </summary>
    public override void AfterCurrentHpChanged(SimState state, int owner, int creature, int delta)
    {
        if (!Who.IsPlayer(owner) || state.Player(owner) is not { } player || player.Hp == int.MaxValue) return;
        var relics = SimEngine.RelicsOf(state, owner);
        var above = player.Hp > Threshold(state, owner, player);
        var given = relics.DataOf(ThisRelic) != 0;
        if (above == given)
        {
            var strength = SimEngine.Var(state, owner, Name, "StrengthPower", fallback: 3);
            SimEngine.SetRelics(state, owner, relics.With(ThisRelic, relics[ThisRelic], above ? 0 : StrengthGiven));
            // Minus its Strength lands as Strength's type at that amount: a debuff (PowerModel.GetTypeForAmount of a power that can go below 0).
            SimEngine.ApplyInHit(state, owner, owner, PowerId.Strength, above ? -strength : strength, debuff: above);
        }
    }
}

/// <summary>
/// NecroMasteryPower.AfterCurrentHpChanged: when its owner's Osty loses HP (a hit for them, Thorns on his attack, his death), every
/// hittable enemy takes that much times its amount (unblockable, unpowered).
/// </summary>
public sealed class NecroMasteryPower : ProcModel
{
    public override TabKind? Tab => TabKind.Damage;
    public override void AfterCurrentHpChanged(SimState state, int owner, int creature, int delta)
    {
        if (delta >= 0 || creature != Who.OstyOf(owner)) return;
        SimEngine.ProcDamageAll(state, owner, Name, -delta * Amount(state, owner), SimProps.Unblockable | Unpowered);
    }
}

// ---- round seventy-two: another power's own method a power calls (Sim/Models/TargetModels.cs), deleted 2026-11-28

/// <summary>
/// CoveredPower (on a teammate covered with Intercept): powered attacks on its owner deal nothing. Each Intercept played on them
/// is a copy of its own (instanced), each zeroing the same attacks; Data holds the players covering them, a bit each (CovererBit).
/// Each copy gives its applier Intercept (PowerCmd.Apply of 1 when they have none) and counts its owner once in it (CoveredPower.AfterApplied:
/// InterceptPower.AddCoveredCreature skips a creature it already covers; Intercept, read from its code, keeps the count in its own data's
/// coveredCreatures.Count: decision #270), so a second player's Intercept on them gives that player Intercept too.
/// </summary>
public sealed class CoveredPower : SimModel
{
    public override bool Instanced => true;

    /// <summary>A covering player's bit in Data (you: 1, teammate i: 2 &lt;&lt; i, from their ids -1, -2 - i); 0 for anyone else.</summary>
    public static int CovererBit(int player) => Who.IsPlayer(player) && -1 - player is var bit and < 30 ? 1 << bit : 0;

    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage) =>
        damage.Target == owner && damage.Props.IsPoweredAttack() ? 0m : 1m;
    public override void AfterApplied(SimState state, int owner, int applier, int amount)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var bit = CovererBit(applier);
        if ((powers.DataOf(ThisPower) & bit) != 0) return;
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], powers.DataOf(ThisPower) | bit));
        var otherPowers = SimEngine.PowersOf(state, applier);
        if (!otherPowers.Has(PowerId.Intercept)) SimEngine.SetPowers(state, applier, otherPowers.With(PowerId.Intercept, amount: 1));
        SimEngine.SetField(state, applier, CoveredCount, SimEngine.FieldsOf(state, applier)[CoveredCount] + 1);
    }

    /// <summary>AfterSideTurnEnd: the enemies' side's turn ending (side == CombatSide.Enemy), every copy on its owner goes (PowerCmd.Remove).</summary>
    public override IEnumerable<SimState> AfterSideTurnEnd(SimState state, int owner)
    {
        if (state.EnemiesSideNow) SimEngine.RemovePower(state, owner, ThisPower);
        return One(state);
    }

    /// <summary>Intercept's count of the creatures it covers (its own data's coveredCreatures.Count, its read model's state).</summary>
    public static readonly string CoveredCount = PowerId.Intercept.Name + ".Data.coveredCreatures.Count";
}

// ---- round seventy-three: the play's energy and a replay's copy in ModifyCardPlayResultLocation (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>
/// FeralPower (Data: its zeroCostAttacksPlayed). ModifyCardPlayResultLocation, decided once before a card play's plays: an Attack its
/// owner plays for 0 energy (not a copy) goes back to the top of their hand while fewer than its amount came back this turn;
/// AfterModifyingCardPlayResultLocation counts it and flashes. A new Feral starts its count at the 0-cost Attacks its owner started this
/// turn (AfterApplied: the fight's log, decision #191); more Feral on it only raises its amount (PowerCmd.Apply).
/// </summary>
public sealed class FeralPower : ProcModel
{
    /// <summary>FeralPower.AfterApplied's question: CardPlayStartedEntry, this turn, its owner's, an Attack, Resources.EnergyValue == 0.</summary>
    public static readonly HistoryQuery FreeAttacksStarted =
        new(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.ZeroEnergy, CardType = SimCardType.Attack };

    public override IReadOnlyList<HistoryQuery> History => new[] { FreeAttacksStarted };

    public override void AfterApplied(SimState state, int owner, int applier, int amount)
    {
        if (SimEngine.HistoryCount(state, owner, FreeAttacksStarted) is { } started) Set(state, owner, Amount(state, owner), started);
        else state.Unmodelled ??= SimEngine.HistoryUnknown;
    }

    public override SimResultLocation ModifyCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location)
    {
        if (!Mine(play, owner) || play.Card.Type != SimCardType.Attack || play.Card.Energy > 0 || play.Card.Dupe) return location;
        return Data(state, owner) >= Amount(state, owner) ? location : SimResultLocation.HandTop;
    }

    public override void AfterModifyingCardPlayResultLocation(SimState state, int owner, SimCardPlay play, SimResultLocation location)
    {
        Set(state, owner, Amount(state, owner), Data(state, owner) + 1);
        Fire(state, owner);
    }
}

// ---- round seventy-four: the fight's log's block gains, each card play once, the play in progress apart (Sim/Models/BlockModels.cs), deleted 2026-12-02

/// <summary>
/// UnmovablePower.ModifyBlockMultiplicative: doubles its owner's block from cards (Move) while their card plays this turn that gained block, other
/// than the play in progress, are fewer than its amount (v0.114.0: DistinctBy the entries' CardPlay, so a play gaining block twice counts once).
/// Unchanged but for the engine's scratch it read: its count (SimKeys.CardBlock, "CardBlock") and the play in progress's block gains, which the engine
/// now keeps as what the play logged of the fight's log (SimState.PlayLogged); the engine no longer counts the former.
/// </summary>
public sealed class UnmovablePower : SimModel
{
    /// <summary>The count it read (SimKeys.CardBlock, deleted with it): card plays this turn that gained block, each once.</summary>
    public const string CardBlock = "CardBlock";

    public override decimal ModifyBlockMultiplicative(SimState state, int owner, BlockCtx block)
    {
        if (block.Target >= 0 || !block.Props.IsCardOrMonsterMove()) return 1m;
        if (block.Play != null && block.Play.Owner != owner) return 1m;
        var turn = SimEngine.TurnOf(state, owner);
        var earlier = turn[CardBlock] - (block.Play != null && state.PlayLogged.Count > 0 ? 1 : 0);
        return earlier >= SimEngine.PowerOn(state, owner, ThisPower) ? 1m : 2m;
    }
}

// ---- round seventy-four: a power made and applied to a creature its death adds (Sim/Models/OutcomeModels.cs), deleted 2026-12-02

/// <summary>An enemy's power whose death sets something off: a warning on a play that can kill it (the base of Infested, Steam Eruption and Surprise).</summary>
public abstract class DeathSetsOff : SimModel
{
    public override OutcomeRule? OutcomeTab(SimState start, SimOutcome now, int owner) => Who.IsEnemy(owner) ? OutcomeRules.KillsIt(owner) : null;
}

/// <summary>
/// SurprisePower: its death springs the surprise (AfterDeath: CreatureCmd.Add of a Sneaky Gremlin and a Fat Gremlin, whose HP is a
/// roll): their creatures (SimEnemy.Spawns) join once the hit is over (SimEngine.Spawn), so later hits and random targets count them.
/// </summary>
public sealed class SurprisePower : DeathSetsOff
{
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // wasRemovalPrevented || base.Owner != target returns.
        if (removalPrevented || dead != owner || state.Enemy(owner)?.Spawns is not { } spawns) return;
        var ordinal = 0;
        foreach (var spawn in spawns)
            if (spawn.Source == ThisPower) state.PendingSpawns = state.PendingSpawns.Add(new PendingSpawn(owner, ThisPower, ordinal++));
    }

    /// <summary>SurprisePower.ShouldStopCombatFromEnding: true (its gremlins come in).</summary>
    public override bool ShouldStopCombatFromEnding(SimState state, int owner) => true;
}

// ---- round seventy-five: an instanced power whose copies each change a play's count (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>
/// TagTeamPower on an enemy, one copy per applier as the game's (PowerInstanceType.Instanced): Data holds each applier's amount, 4 bits each
/// (you, each teammate, no one: DataFor), the power's amount their total. ModifyCardPlayCount: an Attack aimed at this enemy or at every
/// enemy (TargetType AnyEnemy at it, AllEnemies) plays each other applier's amount more times (card.Owner.Creature == base.Applier: not its
/// own); AfterModifyingCardPlayCount removes each copy that did (PowerCmd.Remove(this)). Its tag is the double-play tag (CardPlays).
/// </summary>
public sealed class TagTeamPower : SimModel
{
    public override bool Instanced => true;

    private const int Bits = 4;
    private const int Most = (1 << Bits) - 1;
    private const int Slots = 8;

    /// <summary>The applier's slot in Data: you 0, each teammate 1 to 6, anyone else (no one) 7.</summary>
    private static int SlotOf(int applier) => applier == Who.You ? 0 : Who.TeammateIndex(applier) is var teammateIndex and >= 0 and < Slots - 2 ? teammateIndex + 1 : Slots - 1;

    private static int AmountIn(int data, int slot) => (data >> (Bits * slot)) & Most;

    /// <summary>The Data of a copy applied by <paramref name="applier"/> with this amount (several copies' Data or together).</summary>
    public static int DataFor(int applier, int amount) => Math.Min(Most, Math.Max(0, amount)) << (Bits * SlotOf(applier));

    /// <summary>A new copy is its applier's (the game's PowerCmd.Apply of an instanced power sets its Applier).</summary>
    public override void AfterApplied(SimState state, int owner, int applier, int amount)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var data = powers.DataOf(ThisPower);
        var slot = SlotOf(applier);
        var now = Math.Min(Most, AmountIn(data, slot) + amount);
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data & ~(Most << (Bits * slot)) | now << (Bits * slot)));
    }

    /// <summary>The amounts of the copies another player than <paramref name="player"/> applied.</summary>
    private static int OthersAmount(int data, int player)
    {
        var own = SlotOf(player);
        var total = 0;
        for (var slot = 0; slot < Slots; slot++)
            if (slot != own) total += AmountIn(data, slot);
        return total;
    }

    public override int ModifyCardPlayCount(SimState state, int owner, SimCardPlay play, int count)
    {
        var powers = SimEngine.PowersOf(state, owner);
        if (play.Card.Type != SimCardType.Attack) return count;
        if (play.Card.Targets == SimPlay.Target.Single ? play.Target != owner : play.Card.Targets != SimPlay.Target.All) return count;
        return count + OthersAmount(powers.DataOf(ThisPower), play.Owner);
    }

    public override void AfterModifyingCardPlayCount(SimState state, int owner, SimCardPlay play, int countBefore)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var slot = SlotOf(play.Owner);
        var kept = AmountIn(powers.DataOf(ThisPower), slot);
        SimEngine.SetPowers(state, owner, kept > 0 ? powers.With(ThisPower, kept, kept << (Bits * slot)) : powers.Without(ThisPower));
    }
}

// ---- round eighty: cards of a class made into the hand of the player who played the card (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>
/// WitheringPresencePower (on an enemy): each card its target plays counts its CardsLeft down (Data); at 0 a Wither (a Status) goes
/// into their hand (CardPileCmd.AddToCombatAndPreview: bad for you) and the count starts over at 6. Made with no creator (its creator argument null),
/// so no created-card hook hears it as anyone's (Pillar of Creation gives no block for it).
/// </summary>
public sealed class WitheringPresencePower : ProcModel
{
    /// <summary>One copy per player (Aeonglass.AfterAddedToRoom), each counting its Target's cards: only yours is read (SimReaders.Powers).</summary>
    public override bool Instanced => true;
    public override bool Harmful => true;
    private static readonly SimCard Wither = new(CardId.Wither.Name, SimCardType.Status);
    public override IReadOnlyList<string> CardsMadeIntoHand => new[] { CardId.Wither.Name };
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (owner < 0 || play.Owner != Who.You) return One(state);
        var left = Data(state, owner);
        if (left <= 0) return One(state);
        left--;
        Set(state, owner, Amount(state, owner), left <= 0 ? 6 : left);
        return left <= 0 ? MakeInHand(Fire(state, owner), Wither, count: 1, play.Owner, creator: Who.None) : One(state);
    }
}

// ---- round eighty-one: the play's and the potion's target, every hittable enemy and the first of them (Sim/Models/TargetModels.cs), deleted 2026-12-02

/// <summary>
/// SurroundedPower (you, Kaiser Crab): Data is the way you face (0 right, 1 left). A dealer behind you (BackAttackLeftPower
/// while you face right, BackAttackRightPower while you face left) deals 1.5×. A card of yours aimed at the crab behind you
/// turns you to face it (BeforeCardPlayed), and so does a death that leaves every enemy on one side (AfterDeath).
/// </summary>
public sealed class SurroundedPower : SimModel
{
    /// <summary>Its Data: which way you face (the game's Facing).</summary>
    public const int FacingRight = 0, FacingLeft = 1;
    private static PowerId BehindPower(int facing) => facing == FacingRight ? PowerId.BackAttackLeft : PowerId.BackAttackRight;

    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Dealer is not { } dealer || damage.Target != owner) return 1m;
        return SimEngine.PowersOf(state, dealer).Has(BehindPower(SimEngine.PowersOf(state, owner).DataOf(ThisPower))) ? 1.5m : 1m;
    }

    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Owner != owner || play.Target < 0) return One(state);
        Face(state, owner, play.Target);
        return One(state);
    }

    /// <summary>
    /// BeforePotionUsed (decision #313): a potion of its owner's with a target (potion.Owner == base.Owner.Player, target != null) turns them to face
    /// it, as a card aimed at it does (UpdateDirection).
    /// </summary>
    public override IEnumerable<SimState> BeforePotionUsed(SimState state, int owner, SimPotionUse use)
    {
        if (use.Owner != owner || use.Target == Who.None) return One(state);
        Face(state, owner, use.Target);
        return One(state);
    }

    /// <summary>UpdateDirection: a target behind you (its back-attack power for the way you face) turns you round; any other leaves you as you are.</summary>
    private void Face(SimState state, int owner, int target)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var facing = powers.DataOf(ThisPower);
        if (SimEngine.PowersOf(state, target).Has(BehindPower(facing))) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], facing == FacingRight ? FacingLeft : FacingRight));
    }

    /// <summary>
    /// AfterDeath of an enemy: when every hittable enemy left is on one side (all BackAttackLeftPower or all
    /// BackAttackRightPower), you turn to face the first of them if it's behind you.
    /// </summary>
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // !wasRemovalPrevented && creature.Side != base.Owner.Side.
        if (removalPrevented || state.Enemy(dead) == null || !SimEngine.PowersOf(state, owner).Has(ThisPower)) return;
        var left = state.Targetable.ToList();
        if (left.Count == 0) return;
        if (!left.All(enemy => enemy.Powers.Has(PowerId.BackAttackLeft)) && !left.All(enemy => enemy.Powers.Has(PowerId.BackAttackRight))) return;
        var powers = SimEngine.PowersOf(state, owner);
        var facing = powers.DataOf(ThisPower);
        if (left[0].Powers.Has(BehindPower(facing))) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], 1 - facing));
    }
}

// ---- round eighty-one: a loop over its owner's cards afflicting them, and ShouldPlay (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>SmoggyPower.AfterCardPlayed: each Skill its owner plays afflicts their other Skills with Smog (bad for you).</summary>
public sealed class SmoggyPower : ProcModel
{
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.Card.Type == SimCardType.Skill ? Fire(state, owner) : One(state);
}
// ---- round eighty-two: Impaled, one copy per applier with its own arrows (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02. They kept your arrows as
// Impaled's amount and its hit counter as its Data, and a teammate's as the simulator's own ImpaledPowerOther; SimEngine.TakeArrows is kept with them.

/// <summary>
/// ImpaledPower (yours, on an enemy: Amount = your arrows in it, Data = its HitCounter): every third powered hit from a card of yours knocks an
/// arrow out (v0.114.0: source.Owner.Creature == Applier, whoever deals it: Osty's hits from your cards count, a hit from no card doesn't) (AfterDamageReceived: the counter starts over at 3), and its death lets all of them go (AfterDeath). Each comes back to
/// you and sets off AfterArrowDislodged, once the hit is over.
/// </summary>
public sealed class ImpaledPower : SimModel
{
    /// <summary>The hits each arrow takes to come loose (ImpaledPower's HitCounter, CanonicalVars).</summary>
    private const int HitsPerArrow = 3;
    public override void AfterDamageReceived(SimState state, int owner, DamageEvent hit)
    {
        if (hit.Target != owner || hit.Dealer == null || hit.Card == null || state.CurrentPlay is not { Owner: Who.You } || !hit.Props.IsPoweredAttack()) return;
        var powers = SimEngine.PowersOf(state, owner);
        if (powers[ThisPower] <= 0) return;
        var counter = powers.DataOf(ThisPower) - 1;
        if (counter > 0) { SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], counter)); return; }
        SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], data: HitsPerArrow));
        HandWrittenArrows.TakeArrows(state, owner, count: 1);
        SimEngine.Raise(state, CardEvent.ArrowDislodged, Who.You);
    }
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        var arrows = SimEngine.PowerOn(state, owner, ThisPower);
        if (dead != owner || arrows <= 0) return;
        HandWrittenArrows.TakeArrows(state, owner, arrows);
        SimEngine.Raise(state, CardEvent.ArrowDislodged, Who.You, arrows);
    }
}

/// <summary>
/// Teammates' Impaled on an enemy ("ImpaledPowerOther": Data holds each teammate's arrows in it, 4 bits per teammate index). Your
/// hits don't count it down (ImpaledPower.AfterDamageReceived: only its applier's hits), but the enemy's death lets every arrow go
/// (AfterDeath): back to each teammate, each through AfterArrowDislodged (their Twine, their Yah).
/// </summary>
public sealed class TeammatesImpaledPower : SimModel
{
    public override string Name => "ImpaledPowerOther";
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        if (dead != owner) return;
        var powers = SimEngine.PowersOf(state, owner);
        var bits = powers.DataOf(ThisPower);
        SimEngine.SetPowers(state, owner, powers.Without(ThisPower));
        for (var teammateIndex = 0; teammateIndex < state.Teammates.Count && bits != 0; teammateIndex++, bits >>= 4)
        {
            var arrows = bits & 15;
            if (arrows == 0 || state.Teammates[teammateIndex].Hp <= 0) continue;
            state.MutableTeammate(teammateIndex).Arrows += arrows;
            SimEngine.Raise(state, CardEvent.ArrowDislodged, Who.Teammate(teammateIndex), arrows);
        }
    }
}

/// <summary>SimEngine.TakeArrows as the hand-written Impaled used it (deleted with it).</summary>
internal static class HandWrittenArrows
{
    /// <summary>Takes arrows out of an enemy's Impaled (gone with the last) and gives them back to you.</summary>
    public static void TakeArrows(SimState state, int enemy, int count)
    {
        var powers = SimEngine.PowersOf(state, enemy);
        var left = powers[PowerId.Impaled] - count;
        SimEngine.SetPowers(state, enemy, left > 0 ? powers.With(PowerId.Impaled, left) : powers.Without(PowerId.Impaled));
        state.You.Arrows += count;
    }
}

// ---- round eighty-three: an orb made first, a random one (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>TrashToTreasurePower.AfterCardGeneratedForCombat: its amount of random orbs for each status its owner creates.</summary>
public sealed class TrashToTreasurePower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Generated && state.EventCard?.Type == SimCardType.Status && player == owner ? Channel(Fire(state, owner), owner, OrbKind.Random, Amount(state, owner)) : One(state);
}

// ---- round eighty-five: a bonus the next turn pays, judged on the turn's outcome (Sim/Models/ProcRelicModels.cs), deleted 2026-12-02. ActedSeen's
// CounterPassedLimit and SimModel.LimitVar went with Pocketwatch (its tab is after the play, which the play check doesn't hold: decision #484), so its
// Seen and LimitVar overrides are left out here.

/// <summary>
/// Pocketwatch (ModifyHandDraw: 3 more cards at the start of your next turn when you played no more than its CardThreshold this
/// turn; AfterCardPlayed counts each card its owner plays, auto-plays and each play of a replay included): the play that takes the
/// count past the threshold gives that up (bad for you). Amount: cards played this turn (its counter); Data: the threshold.
/// </summary>
public sealed class Pocketwatch : RelicProc
{
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner)) return One(state);
        var count = Amount(state, owner) + 1;
        Set(state, owner, count, Data(state, owner));
        return count == Data(state, owner) + 1 ? Fire(state, owner) : One(state);
    }
}

/// <summary>
/// PaelsTears (BeforeSideTurnEnd: any energy left gives energy next turn): a play that spends energy and leaves you with none gives
/// that up (bad for you). Judged once the play has resolved (AfterPlayResolved), so energy the play gets back first (Orbit, Ivory
/// Tile, Subroutine, the card's own) keeps the bonus and shows no warning. Data: energy was spent during this play (1), not the armed bit.
/// ActedSeen's NoEnergyLeft went with it (decision #485): its Seen override is left out here.
/// </summary>
public sealed class PaelsTears : RelicProc
{
    /// <summary>Its Data: energy was spent during the play under way (none: 0).</summary>
    private const int SpentThisPlay = 1;
    public override bool Harmful => true;
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent == CardEvent.EnergySpent && player == owner && Data(state, owner) == 0) Set(state, owner, Amount(state, owner), data: SpentThisPlay);
        return One(state);
    }
    public override IEnumerable<SimState> AfterPlayResolved(SimState state, int owner, int player)
    {
        if (player != owner || Data(state, owner) == 0) return One(state);
        Set(state, owner, Amount(state, owner), data: 0);
        return state.Player(owner) is { Energy: <= 0 } ? Fire(state, owner) : One(state);
    }
}

/// <summary>
/// PaelsEye.BeforeCardPlayed: while armed, the turn's first card you play (not an auto-play) gives up its extra turn (bad for you). SimPlayer.PaelsEyeExhaust
/// (its Data's armed bit, which the engine also cleared as a card of yours that isn't an auto-play resolved) went with it (decision #486): read here from
/// the bit (HandWrittenPaelsEye.Armed). The turn's first card cleared its Active status (BeforeCardPlayed: Status = Normal), which the play check held
/// its tab to until no bonus given up was a play's tab (decision #512).
/// </summary>
public sealed class PaelsEye : RelicProc
{
    public override bool Harmful => true;
    /// <summary>Its BeforeSideTurnEndEarly waits on its owner, a player, taking part: never as the enemies' turn ends.</summary>
    public override bool MayActOnTheEnemiesSide(SimState state, string hook, int owner) => false;

    /// <summary>
    /// ShouldTakeExtraTurnEarly: still armed as the players' turn is over (unused this combat, its owner took part and played no card this turn:
    /// SimPlayer.PaelsEyeExhaust), its owner takes another turn before the enemies act.
    /// </summary>
    public override bool ShouldTakeExtraTurnEarly(SimState state, int owner, int player) => player == owner && HandWrittenPaelsEye.Armed(state.Player(owner));

    /// <summary>
    /// BeforeSideTurnEndEarly: still armed (no card played this turn: SimPlayer.PaelsEyeExhaust), its owner's whole hand is
    /// exhausted (Feel No Pain, Charon's Ashes... react to each card); nothing is left to act in hand or exhaust as Ethereal.
    /// </summary>
    public override IEnumerable<SimState> BeforeSideTurnEndEarly(SimState state, int owner)
    {
        if (!state.EndsTheirTurn(owner) || state.Player(owner) is not { HandCount: > 0 } player || !HandWrittenPaelsEye.Armed(player)) return One(state);
        var cards = SimEngine.ReadsHandSize(state, player).HandCount;
        return SimEngine.ProcCardEvent(state, CardEvent.Exhausted, cards, owner, indirect: false).Select(branch =>
        {
            var simPlayer = branch.MutablePlayer(owner);
            simPlayer.HandCount = 0;
            simPlayer.Fading = 0;
            simPlayer.FadingCleared();
            simPlayer.TurnEndCards = new();
            return branch;
        }).ToList();
    }
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || play.AutoPlay || !Armed(state, owner) || SimEngine.TurnOf(state, owner)[SimKeys.Plays(PlayStage.Started)] != 0) return One(state);
        Disarm(state, owner);
        return Fire(state, owner);
    }
}

/// <summary>SimPlayer.PaelsEyeExhaust as the hand-written Pael's Eye read it (deleted with it): its Data's armed bit.</summary>
internal static class HandWrittenPaelsEye
{
    public static bool Armed(SimPlayer? player) => player != null && player.Relics.Has(RelicId.PaelsEye) && (player.Relics.DataOf(RelicId.PaelsEye) & 1) != 0;
}

// ---- round eighty-six: a pick from the draw pile into the hand (Sim/Models/ProcPowerModels.cs), deleted 2026-12-02

/// <summary>StratagemPower.AfterShuffle: a pick from the draw pile on each shuffle.</summary>
public sealed class StratagemPower : ProcModel
{
    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player) =>
        cardEvent == CardEvent.Shuffled && player == owner ? Fire(state, owner) : One(state);
}

// ---- round eighty-seven: an X pass that changes the X of the card played (Sim/Models/ProcRelicModels.cs), deleted 2026-12-02

/// <summary>ChemicalX.ModifyXValue: X-cost cards (energy or stars) get more.</summary>
public sealed class ChemicalX : RelicProc
{
    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play) =>
        Mine(play, owner) && play.PlayIndex == 0 && (play.Card.CostsX || play.Card.StarCostX) ? Fire(state, owner) : One(state);
}

// ---- round eighty-seven: a damage's card's tags, its owner's Shivs given Retain (Sim/Models/StatModels.cs), deleted 2026-12-02

/// <summary>PhantomBladesPower.ModifyDamageAdditive: its amount on the owner's first Shiv each turn (no Shiv play finished yet).</summary>
public sealed class PhantomBladesPower : SimModel
{
    public override decimal ModifyDamageAdditive(SimState state, int owner, DamageCtx damage)
    {
        if (!damage.Props.IsPoweredAttack() || damage.Card == null || !damage.Card.Is(SimCardTag.Shiv) || damage.Dealer != owner) return 0m;
        var player = state.Player(owner);
        return player != null && player.Turn[SimKeys.Plays(PlayStage.Finished, SimCardTag.Shiv)] > 0 ? 0m : SimEngine.PowerOn(state, owner, ThisPower);
    }
}

// ---- round eighty-eight: a power application's card and the powers it doubled (Sim/Models/ProcRelicModels.cs), deleted 2026-12-02

/// <summary>
/// UnsettlingLamp: while armed, the first card of yours that applies a debuff to an enemy without Artifact (BeforePowerAmountChanged)
/// has its debuffs doubled (ModifyPowerAmountGivenMultiplicative); AfterCardPlayed of that card uses it up. Data bit 2: bound.
/// </summary>
public sealed class UnsettlingLamp : RelicProc
{
    private const int BoundBit = 2;
    public override int ModifyPowerAmountGiven(SimState state, int owner, PowerId power, int amount, int? applier, int target, bool debuff)
    {
        if (!debuff || applier != owner || target < 0 || state.CurrentPlay is not { } play || play.Owner != owner) return amount;
        var data = Data(state, owner);
        if ((data & BoundBit) == 0)
        {
            if (!Armed(state, owner) || SimEngine.PowerOn(state, target, PowerId.Artifact) > 0) return amount;
            Set(state, owner, Amount(state, owner), data | BoundBit);
        }
        return amount * 2;
    }
    public override IEnumerable<SimState> AfterCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (!Mine(play, owner) || (Data(state, owner) & BoundBit) == 0) return One(state);
        Set(state, owner, Amount(state, owner), data: 0);
        return Fire(state, owner);
    }
}

// ---- round ninety-one: a card's own hook (Sim/Models/CardModels.cs), deleted 2026-12-02. The draw profile no longer carries the energy a card
// takes as it's drawn (SimDrawCard.EnergyLostOnDraw, read by name from the card's code: CardEnergy.LostWhenDrawn); a profile names the card class it
// listens as (SimDrawCard.Listens, decision #500), so the frozen model reads that, and Void's Energy, 1 (its canonical EnergyVar: Void can't be upgraded).

/// <summary>
/// Void.AfterCardDrawn: the card drawn is this one, so its owner loses its Energy (PlayerCmd.LoseEnergy: no hooks, never below 0),
/// after their powers' and relics' draw reactions (Automation's energy, Iteration's and Pagestorm's draws).
/// </summary>
public sealed class VoidCard : CardListener
{
    private const int EnergyLostOnDraw = 1;

    public override string Name => CardId.Void.Name;

    public override IEnumerable<SimState> AfterCardEvent(SimState state, int owner, CardEvent cardEvent, int player)
    {
        if (cardEvent != CardEvent.Drawn || player != owner || state.DrawnCard is not { Listens: var listens } || listens != Name) return One(state);
        var simPlayer = state.MutablePlayer(owner);
        simPlayer.Energy = Math.Max(0, simPlayer.Energy - EnergyLostOnDraw);
        return One(state);
    }
}

// ---- round ninety-two: a card's own hook (Sim/Models/CardModels.cs), deleted 2026-12-02. A copy's count is no longer its TurnEndCard's Amount, which the
// engine dealt by a rule of its own (SimEngine.HandAtTurnEnd's HandSize); it is that copy's own field (TurnEndCard.Fields, decision #503), which its read
// OnTurnEndInHand deals, so the frozen model stores it there.

/// <summary>
/// Regret.BeforeSideTurnEnd: a Regret in its owner's hand counts the cards there as their side's turn ends (after their powers' and
/// relics' BeforeSideTurnEnd), and its OnTurnEndInHand deals that many later (SimEngine.CardsActInHand), whatever the hand holds by
/// then (its Ethereal cards exhausted, what their exhausts drew).
/// </summary>
public sealed class RegretCard : CardListener
{
    /// <summary>The copy's own field its count is kept in (TurnEndCard.Fields).</summary>
    public const string CardsInHand = "CardsInHand";

    public override string Name => CardId.Regret.Name;

    /// <summary>Its BeforeSideTurnEnd waits on its owner, a player, taking part: never as the enemies' turn ends.</summary>
    public override bool MayActOnTheEnemiesSide(SimState state, string hook, int owner) => false;

    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.EndsTheirTurn(owner) || state.Player(owner) is not { } player || !player.TurnEndCards.Any(card => card.Card == Name)) return One(state);
        var hand = Math.Max(0, SimEngine.ReadsHandSize(state, player).HandCount);
        state.MutablePlayer(owner).TurnEndCards = player.TurnEndCards
            .Select(card => card.Card == Name ? card with { Fields = hand == 0 ? null : (card.Fields ?? NamedCounts.Empty).With(CardsInHand, hand) } : card).ToList();
        return One(state);
    }
}

// ---- round one hundred fourteen: your hand emptied (Sim/Models/ProcRelicModels.cs), deleted 2026-12-04 (decision #573)

/// <summary>
/// UnceasingTop.AfterHandEmptied: a draw (CardPileCmd.Draw) when a play or a potion leaves your hand empty (SimEngine.HandEmptied tells it where the
/// game's CombatManager.CheckForEmptyHand runs: decision #436), in your turn's auto-pre-play, play and auto-post-play phases (IsValidPhase).
/// </summary>
public sealed class UnceasingTop : RelicProc
{
    public override IEnumerable<SimState> AfterHandEmptied(SimState state, int owner, int player) =>
        player == owner && SimEngine.TurnPhaseOf(state) is SimTurnPhase.AutoPrePlay or SimTurnPhase.Play or SimTurnPhase.AutoPostPlay
            ? Cause(Fire(state, owner), CardEvent.Drawn, count: 1, owner)
            : One(state);
}
