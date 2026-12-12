using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Cards;

namespace SpireQoL.Sim;

/// <summary>
/// The value keys the adapter names itself (decision #805): a card's or an enchantment's value read by its key (Sts2State.Var, DynamicVars) where the
/// value its code gives isn't read (the fallback SimAdapter.Number takes), or where the adapter works a calculated card's value out itself (its base,
/// its extra per count, the calculated var it reads). A key the game renamed would read nothing there, and the fallback would stand. Each is given by a
/// game class: a DynamicVar class's own key (CardsVar's "Cards"), or a model's own var (Judgement's "Threshold"). ModelValueKeyTests holds each against
/// that class's code on both branches, and that no file of the adapter names a key by a literal outside this table.
/// </summary>
internal static class AdapterKeys
{
    public const string Block = "Block";
    public const string CalculatedBlock = "CalculatedBlock";
    public const string CalculatedDamage = "CalculatedDamage";
    public const string CalculatedHits = "CalculatedHits";
    public const string CalculationBase = "CalculationBase";
    public const string CalculationExtra = "CalculationExtra";
    public const string Cards = "Cards";
    public const string Damage = "Damage";
    public const string Energy = "Energy";
    public const string Heal = "Heal";
    public const string HpLoss = "HpLoss";
    public const string MaxHp = "MaxHp";
    public const string OstyDamage = "OstyDamage";
    public const string Summon = "Summon";
    public const string Threshold = "Threshold";

    /// <summary>Each key and the game class whose code gives it: a DynamicVar class (its own key) or a model (one of its CanonicalVars).</summary>
    public static readonly IReadOnlyDictionary<string, string> GivenBy = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Block] = nameof(BlockVar),
        [CalculatedBlock] = nameof(CalculatedBlockVar),
        [CalculatedDamage] = nameof(CalculatedDamageVar),
        // The hit count a calculated attack makes (CalculatedHitCountVar takes its key from the card): Barrage's, as every such card's, on both branches.
        [CalculatedHits] = nameof(Barrage),
        [CalculationBase] = nameof(CalculationBaseVar),
        [CalculationExtra] = nameof(CalculationExtraVar),
        [Cards] = nameof(CardsVar),
        [Damage] = nameof(DamageVar),
        [Energy] = nameof(EnergyVar),
        [Heal] = nameof(HealVar),
        [HpLoss] = nameof(HpLossVar),
        [MaxHp] = nameof(MaxHpVar),
        [OstyDamage] = nameof(OstyDamageVar),
        [Summon] = nameof(SummonVar),
        // A card's HP threshold under which its play sets the target's HP (SimAdapter.ThresholdOf): Judgement's own IntVar.
        [Threshold] = nameof(Judgement),
    };
}
