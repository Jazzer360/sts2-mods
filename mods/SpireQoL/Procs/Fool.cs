using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using Sts2Mods.Core.Game;

using SpireQoL.Sim;

namespace SpireQoL.Procs;

/// <summary>
/// The Fool's arrows (game v0.113.0), read by name so the mod still runs on v0.111.0, which has none of these types
/// (decision #32): ArrowCmd, PlayerCombatState.Arrows. Impaled is read from its code (decision #477), and so are the melodies
/// (card tags Wah, Cho and Ki; MelodyCmd: HookReader).
///
/// Arrows: a Shoot card shoots one of your available arrows with its attack (ArrowCmd.ShootArrowAtTarget);
/// with none available it does nothing at all. The target is then Impaled by you (one ImpaledPower per
/// applier, holding its arrows, HitCounter 3): each of your powered hits on it counts down, and at 0 an arrow
/// is dislodged (back to you; Twine, Yah, Epic Retrieval react) and the counter resets to 3. Its death
/// dislodges them all.
/// </summary>
internal static class Fool
{
    /// <summary>The card has the tag, matched by name (Sim.SimReaders.TagsOf: main's CardTag has no Wah, Cho, Ki or Shoot).</summary>
    public static bool HasTag(CardModel card, SimCardTag tag) => SimReaders.TagsOf(card).Contains(tag);

    /// <summary>A Shoot card: its attack needs an available arrow (none: the card does nothing).</summary>
    public static bool IsShot(CardModel card) => HasTag(card, SimCardTag.Shoot);

    /// <summary>
    /// Playing it now tries a shot (ArrowCmd.TryShootArrow, which calls AfterArrowShot even with no arrow: Covering Fire).
    /// An X-cost shot at X 0 doesn't (Repeat Shot: no hits, no shot).
    /// </summary>
    public static bool TriesShot(CardModel card)
    {
        if (!IsShot(card)) return false;
        try
        {
            if (!card.EnergyCost.CostsX) return true;
            var combat = card.CombatState;
            var spent = card.EnergyCost.GetAmountToSpend();
            return (combat == null ? spent : MegaCrit.Sts2.Core.Hooks.Hook.ModifyXValue(combat, card, spent)) > 0;
        }
        catch { return true; }
    }

    /// <summary>
    /// Playing it now shoots an actual arrow: it tries a shot and you have an arrow to shoot (Whistling Arrows, Quietus,
    /// Impaled and Explosive Arrows need one; with none the card does nothing at all).
    /// </summary>
    public static bool Shoots(CardModel card, Player me) => TriesShot(card) && ArrowsAvailable(me) > 0;

    /// <summary>Arrows you can shoot now (PlayerCombatState.AvailableArrowCount): beta only (decision #163); main has no arrows.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int AvailableArrows(MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState combatState) => combatState.AvailableArrowCount;

    internal static readonly Func<MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState, int>? ArrowCount =
        BetaOnly.Gate<Func<MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState, int>>(AvailableArrows);

    /// <summary>Arrows you can shoot now (0 on main).</summary>
    public static int ArrowsAvailable(Player me) => me.PlayerCombatState is { } combatState ? ArrowCount?.Invoke(combatState) ?? 0 : 0;

    // Impaled's arrows and hit counter, each player's copy, are its reading's (decision #477), run through its read model (decision #479: SimEngine.PlaysStartingImpaled).

    // The Fool's powers a play changes outside its own PowerCmd.Apply calls (a shot's Impaled, Aim and Quietus, an attack's count on Impaled, Recall's
    // arrows, a block card's Stretch) are its simulation's, for the play audit (SimOutcome.PlayPowersChanged, decision #479).

    /// <summary>The card's enchantment gains block on play (Adroit's powered Move block), so the play gets and spends Stretch.</summary>
    public static bool EnchantmentGainsBlock(CardModel card) => card.Enchantment is { } enchantment && EnchantmentGainsBlockOf?.Invoke(enchantment) == true;

    /// <summary>EnchantmentModel.GainsBlock: beta only (decision #163); main has no such enchantments.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool EnchantmentFlag(MegaCrit.Sts2.Core.Models.EnchantmentModel enchantment) => enchantment.GainsBlock;

    private static readonly Func<MegaCrit.Sts2.Core.Models.EnchantmentModel, bool>? EnchantmentGainsBlockOf =
        BetaOnly.Gate<Func<MegaCrit.Sts2.Core.Models.EnchantmentModel, bool>>(EnchantmentFlag);

    /// <summary>The props of the card's block value (a BlockVar, or a CalculatedBlockVar: Stack, Mimic), or null without one.</summary>
    public static MegaCrit.Sts2.Core.ValueProps.ValueProp? BlockProps(CardModel card)
    {
        foreach (var dynamicVar in card.DynamicVars.Values)
        {
            if (dynamicVar is MegaCrit.Sts2.Core.Localization.DynamicVars.BlockVar blockVar) return blockVar.Props;
            if (dynamicVar is MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedBlockVar calculatedBlockVar) return calculatedBlockVar.Props;
        }
        return null;
    }
}
