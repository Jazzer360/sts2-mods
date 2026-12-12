using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;

namespace SpireQoL;

/// <summary>
/// The value keys the mod names itself (decisions #805, #806): a model's value read by its key (Sts2State.Var, DynamicVars) where the value its code
/// gives isn't read (the adapter's fallback, SimAdapter.Number), where the adapter works a calculated card's value out itself (its base, its extra per
/// count, the calculated var it reads), and where a proc rule, an audit, the card scan or an out-of-fight feature (Relic Counters, Run Reminders, Rest
/// Site Preview) reads a model's value. A key the game renamed would read nothing there, and the fallback would stand. Each is given by game classes: a
/// DynamicVar class's own key (CardsVar's "Cards", for a key read from any card that has one), or a model's own var (Judgement's "Threshold", Lucky
/// Fysh's "Gold"). ModelValueKeyTests holds each against those classes' code on both branches (the relic counters' thresholds against each relic of
/// RelicSpecs), and that no file of the mod names a key by a literal outside this table. The simulator's models name their own keys, read from their
/// code by ModelValueKeyCheck.
/// </summary>
internal static class ValueKeys
{
    public const string Block = "Block";
    public const string CalculatedBlock = "CalculatedBlock";
    public const string CalculatedDamage = "CalculatedDamage";
    public const string CalculatedHits = "CalculatedHits";
    public const string CalculationBase = "CalculationBase";
    public const string CalculationExtra = "CalculationExtra";
    public const string CardThreshold = "CardThreshold";
    public const string Cards = "Cards";
    public const string Damage = "Damage";
    public const string DamageTurn = "DamageTurn";
    public const string Energy = "Energy";
    public const string ExhaustAmount = "ExhaustAmount";
    public const string Gold = "Gold";
    public const string Heal = "Heal";
    public const string HitCount = "HitCount";
    public const string HpLoss = "HpLoss";
    public const string HpThreshold = "HpThreshold";
    public const string Increase = "Increase";
    public const string MaxHp = "MaxHp";
    public const string OrbCount = "OrbCount";
    public const string OstyDamage = "OstyDamage";
    public const string Repeat = "Repeat";
    public const string Stars = "Stars";
    public const string Summon = "Summon";
    public const string Threshold = "Threshold";
    public const string Turns = "Turns";

    /// <summary>
    /// Each key and the game classes whose code gives it: a DynamicVar class (its own key) or a model (one of its CanonicalVars). A key read from a
    /// particular model names that model too, so a model that changes the var it holds fails, not only a var class that renames its key. The relic
    /// counters' thresholds are held against their relic (RelicSpecs) besides.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> GivenBy = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Block] = new[] { nameof(BlockVar) },
        [CalculatedBlock] = new[] { nameof(CalculatedBlockVar) },
        [CalculatedDamage] = new[] { nameof(CalculatedDamageVar) },
        // The hit count a calculated attack makes (CalculatedHitCountVar takes its key from the card): Barrage's, as every such card's, on both branches.
        [CalculatedHits] = new[] { nameof(Barrage) },
        [CalculationBase] = new[] { nameof(CalculationBaseVar) },
        [CalculationExtra] = new[] { nameof(CalculationExtraVar) },
        // A draw's or a look's count where its program's isn't read (BoardCounts: Ki Chant's), Make It So's Skills (Relic Counters), Book of Five
        // Rings' cards (Run Reminders).
        [Cards] = new[] { nameof(CardsVar), nameof(KiChant), nameof(MakeItSo), nameof(BookOfFiveRings) },
        // A card's damage (the audits, the card scan), The Bomb's power's (Relic Counters).
        [Damage] = new[] { nameof(DamageVar), nameof(TheBombPower) },
        // Pael's Tears' energy (Relic Counters).
        [Energy] = new[] { nameof(EnergyVar), nameof(PaelsTears) },
        // Lucky Fysh's gold for a card taken (Run Reminders).
        [Gold] = new[] { nameof(GoldVar), nameof(LuckyFysh) },
        // Meat on the Bone's heal (Relic Counters), Pantograph's (Rest Site Preview), Book of Five Rings' (Run Reminders).
        [Heal] = new[] { nameof(HealVar), nameof(MeatOnTheBone), nameof(Pantograph), nameof(BookOfFiveRings) },
        [HitCount] = new[] { nameof(HitCountVar) },
        [HpLoss] = new[] { nameof(HpLossVar) },
        // What a card's own play adds to its damage or block (PlayGrowth): each card whose code adds it.
        [Increase] = new[] { nameof(Claw), nameof(GeneticAlgorithm), nameof(KinglyPunch), nameof(Maul), nameof(Rampage) },
        // Stone Humidifier's max HP at a rest (Rest Site Preview).
        [MaxHp] = new[] { nameof(MaxHpVar), nameof(StoneHumidifier) },
        [OstyDamage] = new[] { nameof(OstyDamageVar) },
        // A card's repeat count (BoardCounts, the card scan), Decisions, Decisions' plays (CardPlays).
        [Repeat] = new[] { nameof(RepeatVar), nameof(DecisionsDecisions) },
        [Summon] = new[] { nameof(SummonVar) },
        // A card's HP threshold under which its play sets the target's HP (SimAdapter.ThresholdOf): Judgement's own IntVar.
        [Threshold] = new[] { nameof(Judgement) },
        // The Bomb's turns, the length of its power's countdown (Relic Counters).
        [Turns] = new[] { nameof(TheBomb) },
    };
}
