using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using Sts2Mods.Core.Game;

namespace SpireQoL.Procs;

/// <summary>
/// Powers that make your next card of a type from hand free and are used up by playing one (decompile v0.114.0). Each one's
/// TryModifyEnergyCostInCombatLate sets the cost of your cards in your hand (or being played) to 0, and its
/// BeforeCardPlayed takes a charge for any such card, whatever it cost:
///  - Free Attack (Unrelenting), Attacks; Free Skill (Pounce), Skills; Free Power (Synthesis), Powers.
/// So a card that already costs 0, or an X-cost card (its X is your energy, never 0 from these), wastes the charge.
///
/// Under a free power the card shows 0, so what it saves is only shown when a player could know the cost anyway
/// (decisions #54, #531): they saw it in hand, with no free power on it, and it hasn't left the hand or changed since; or no roll could
/// have changed its cost unseen (Snecko Oil drunk at you this turn, Mummified Hand, Bookmark: RandomCostSources) and no copy
/// that looks the same has had its cost changed for the rest of the combat (Snecko Eye's re-roll: ConfusedPower.AfterCardDrawn,
/// SetThisCombat; Frantic Escape's +1 per play: AddThisCombat), so every such copy costs what the game's rules make it. Otherwise the
/// tab says "?" and is never crossed.
/// </summary>
internal static class FreeCards
{
    public static readonly string[] Powers = { nameof(FreeAttackPower), nameof(FreeSkillPower), nameof(FreePowerPower) };

    public const string Prefix = "free:";

    /// <summary>What one free power does for this card: the energy it saves, "?" when that's hidden, or crossed (wasted).</summary>
    public readonly record struct Use(PowerModel Power, int? Saved, bool Hidden, bool Wasted);

    /// <summary>Whether <paramref name="power"/> takes a charge when <paramref name="card"/> is played from your hand.</summary>
    public static bool Applies(PowerModel power, CardModel card) => power switch
    {
        FreeAttackPower => card.Type == CardType.Attack,
        FreeSkillPower => card.Type == CardType.Skill,
        FreePowerPower => card.Type == CardType.Power,
        _ => false,
    };

    /// <summary>
    /// The free powers playing <paramref name="card"/> from your hand uses up, in the game's hook order. <paramref name="start"/>: the board's start
    /// state (TurnEndModel.ForecastStart.State), from which the energy saved is worked out by the simulator's cost rule; null for the game's own passes.
    /// </summary>
    public static List<Use> Uses(CardModel card, Player me, Sim.SimState? start = null)
    {
        var uses = new List<Use>();
        if (card.Pile?.Type != PileType.Hand || card.EnergyCost.Canonical < 0) return uses;
        var powers = ActiveOn(card, me);
        if (powers.Count == 0) return uses;
        var costsX = card.EnergyCost.CostsX;
        var hidden = !costsX && CostHidden(card, me);
        var saved = costsX || hidden ? 0 : CostWithoutFree(card, start);
        // One play makes the card free once: the first of them saves the energy, the others are spent for nothing.
        var savedYet = false;
        foreach (var power in powers)
        {
            if (costsX) { uses.Add(new Use(power, Saved: null, Hidden: false, Wasted: true)); continue; }
            if (hidden) { uses.Add(new Use(power, Saved: null, Hidden: true, Wasted: false)); continue; }
            if (saved > 0 && !savedYet) { uses.Add(new Use(power, saved, Hidden: false, Wasted: false)); savedYet = true; }
            else uses.Add(new Use(power, Saved: null, Hidden: false, Wasted: true));
        }
        return uses;
    }

    private static readonly List<CardModel> Gone = new();

    private static bool InHand(IReadOnlyList<CardModel> hand, CardModel card)
    {
        for (var i = 0; i < hand.Count; i++)
            if (ReferenceEquals(hand[i], card)) return true;
        return false;
    }

    /// <summary>ActiveOn(card, me).Count > 0, without the list (Observe, every frame).</summary>
    private static bool AnyActiveOn(CardModel card, Player me)
    {
        var powers = me.Creature.Powers;
        for (var i = 0; i < powers.Count; i++)
            if (powers[i].Amount > 0 && Powers.Contains(powers[i].GetType().Name) && Applies(powers[i], card)) return true;
        return false;
    }

    private static List<PowerModel> ActiveOn(CardModel card, Player me) =>
        me.Creature.Powers.Where(power => power.Amount > 0 && Powers.Contains(power.GetType().Name) && Applies(power, card)).ToList();

    // ------------------------------------------------------------------ what the player could know

    /// <summary>
    /// Cards in your hand whose cost you saw unmasked: their local cost modifiers then, by count and the last one (a modifier is appended as it's
    /// made, CardEnergyCost; one made since is a new last one, or a new count).
    /// </summary>
    private static readonly Dictionary<CardModel, (int Count, LocalCostModifier? Last)> Seen = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Each frame: remembers the cards in your hand whose cost is on screen (not masked: <see cref="Masked"/>), and forgets the ones that left your hand.
    /// </summary>
    public static void Observe(Player me, IReadOnlyList<CardModel> hand)
    {
        try
        {
            // Every frame: nothing made unless a card left your hand (Gone, kept between frames).
            Gone.Clear();
            foreach (var card in Seen.Keys)
                if (!InHand(hand, card)) Gone.Add(card);
            foreach (var card in Gone) Seen.Remove(card);
            var scarf = ScarfMasks(me);
            for (var i = 0; i < hand.Count; i++)
                if (!scarf && !AnyActiveOn(hand[i], me) && LocalModifiers(hand[i]) is { } mods) Seen[hand[i]] = (mods.Count, mods.Count > 0 ? mods[^1] : null);
        }
        catch
        {
            Seen.Clear(); // unsure what was on screen: show nothing as known
        }
    }

    /// <summary>
    /// Your hand card shows a cost of 0 whatever it costs, a mask a play can lift this turn: a free power applies to it (spent by the next card of its
    /// type), or Brilliant Scarf's next card is free (BrilliantScarf.TryModifyEnergyCostInCombatLate: every card in your hand while you've played one
    /// fewer than its Cards this turn, until you play it). A cost pass that never lifts this turn (Corruption's Skills) masks nothing a play could show.
    /// </summary>
    public static bool Masked(CardModel card, Player me) => ScarfMasks(me) || AnyActiveOn(card, me);

    /// <summary>Brilliant Scarf's next card is free: its count (DisplayAmount, its CardsPlayedThisTurn) one short of its Cards. Every frame: no list made.</summary>
    private static bool ScarfMasks(Player me)
    {
        var relics = me.Relics;
        for (var i = 0; i < relics.Count; i++)
            if (relics[i] is BrilliantScarf scarf && scarf.DisplayAmount == scarf.DynamicVars.Cards.IntValue - 1) return true;
        return false;
    }

    /// <summary>
    /// The game's classes that change the cost of a card in your hand by a roll (a random cost, or a random card of your hand), each with whether it
    /// could have rolled a cost on your hand this turn: such a change made while a card is masked is one you couldn't see. FreeCardsScanTests (catalog
    /// tests) finds every class whose code reads the fight's cost or card-selection roll and sets a card's local cost, and holds it to this list.
    /// <list type="bullet">
    /// <item>Snecko Oil (SneckoOil.OnUse: every card in the target's hand but X costs, SetThisTurnOrUntilPlayed of Rng.CombatEnergyCosts.NextInt(4)): drunk
    /// at you this turn (the game's log, PotionUsedEntry; its cost lasts the turn).</item>
    /// <item>Mummified Hand (AfterCardPlayed of its owner's Power: SetToFreeThisTurn of a random card in their hand), Bookmark (AfterFlush: AddUntilPlayed(-1)
    /// of a random card they retained): you hold it.</item>
    /// <item>Confused (AfterCardDrawn: SetThisCombat of a random cost on its owner's drawn card): on you; Slither (AfterCardDrawn: its card's): on the card.
    /// Both last the combat, so a copy that looks the same hides the card's cost too (CostHidden's look-alikes).</item>
    /// </list>
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, Func<CardModel, Player, bool>> RandomCostSources = new Dictionary<string, Func<CardModel, Player, bool>>
    {
        [nameof(SneckoOil)] = SneckoOilAtYouThisTurn,
        [nameof(MummifiedHand)] = (_, me) => me.Relics.Any(relic => relic is MummifiedHand),
        [nameof(Bookmark)] = (_, me) => me.Relics.Any(relic => relic is Bookmark),
        [nameof(ConfusedPower)] = (_, me) => me.Creature.Powers.Any(power => power is ConfusedPower),
        [nameof(Slither)] = (card, _) => card.Enchantment is Slither,
    };

    /// <summary>
    /// Classes whose code reads a roll and sets a card's cost but changes no cost you couldn't see, each with why (FreeCardsScanTests holds the scan to
    /// these and <see cref="RandomCostSources"/>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> NotRandomCosts = new Dictionary<string, string>
    {
        [nameof(JeweledMask)] = "its roll picks a Power of your draw pile, made free for the combat as it moves into your hand (BeforeHandDraw, your first turn): you see which card, and its cost is 0",
    };

    private static bool SneckoOilAtYouThisTurn(CardModel card, Player me)
    {
        if (card.CombatState is not { } combat || CombatManager.Instance?.History is not { } history) return true; // can't tell: hide
        foreach (var entry in history.Entries)
            if (entry is PotionUsedEntry { Potion: SneckoOil } used && used.Target == me.Creature && used.HappenedThisTurn(combat)) return true;
        return false;
    }

    /// <summary>
    /// What this copy costs is something you couldn't know while it's masked (a free power or Brilliant Scarf shows it as 0): you haven't seen it
    /// unchanged in your hand since its last cost change, and either a roll could have made a change on it you couldn't see (a cost change made while
    /// it was masked, or before you saw it: <see cref="RandomCostSources"/>, whatever the change lasts), or it or a copy that looks the same had its
    /// cost changed for the rest of the combat. A change none of those could make is the game's rule on a cost you knew (Enlightenment's 1, Bullet
    /// Time's 0, a card made free as it joins your hand): known.
    /// </summary>
    public static bool CostHidden(CardModel card, Player me)
    {
        var mods = LocalModifiers(card);
        // Unknown (a game change): hide it rather than risk showing what the player can't know.
        if (mods == null) return true;
        if (Seen.TryGetValue(card, out var seen) && seen.Count == mods.Count && ReferenceEquals(seen.Last, mods.Count > 0 ? mods[^1] : null)) return false;
        try
        {
            if (mods.Count > 0 && RandomCostSources.Values.Any(rolled => rolled(card, me))) return true;
        }
        catch
        {
            return true; // can't tell whether a roll made it: hide
        }
        return LookAlikes(card, me).Any(lookAlike => LocalModifiers(lookAlike) is not { } localCostModifiers || localCostModifiers.Any(localCostModifier => localCostModifier.Expiration == LocalCostModifierExpiration.EndOfCombat));
    }

    private static List<LocalCostModifier>? LocalModifiers(CardModel card) =>
        Sts2State.Private<List<LocalCostModifier>?>(card.EnergyCost, "_localModifiers", fallback: null);

    /// <summary>The card and every copy of yours this fight you can't tell apart from it (same card, upgrade and enchantment).</summary>
    private static IEnumerable<CardModel> LookAlikes(CardModel card, Player me)
    {
        yield return card;
        foreach (var pile in new[] { PileType.Hand, PileType.Draw, PileType.Discard, PileType.Exhaust, PileType.Play })
        {
            IReadOnlyList<CardModel> cards;
            try { cards = pile.GetPile(me).Cards.ToList(); }
            catch { continue; }
            foreach (var otherCard in cards)
                if (!ReferenceEquals(otherCard, card) && otherCard.GetType() == card.GetType() && otherCard.CurrentUpgradeLevel == card.CurrentUpgradeLevel
                    && otherCard.Enchantment?.GetType() == card.Enchantment?.GetType())
                    yield return otherCard;
        }
    }

    /// <summary>
    /// What the card would cost without the free powers: its own cost modifiers, then every model's cost hooks
    /// (Hook.ModifyEnergyCostInCombat, both passes) except the free powers'. Worked out through the simulator's cost rule (SimEngine.HandCost,
    /// decision #381) on the board's start state; the game's own passes where that isn't known (a pass the simulator doesn't run:
    /// SimState.CostsUnknown) or there's no start state.
    /// </summary>
    public static int CostWithoutFree(CardModel card, Sim.SimState? start = null)
    {
        try
        {
            // A copy of the start state: working out a cost caches its listeners on the state, which the simulations share (decision #107).
            if (start != null && Sim.SimAdapter.LocalCostOf(card) is { } local
                && Sim.SimEngine.LiveCost(start.Clone(), Sim.Who.You, local, Sim.SimReaders.CostedFacts(card), without: Powers) is { } simulated)
                return simulated;
            decimal cost = card.EnergyCost.GetWithModifiers(CostModifiers.Local);
            if (card.CombatState is not { } combat || cost < 0) return Math.Max(0, (int)cost);
            var listeners = combat.IterateHookListeners().Where(model => !Powers.Contains(model.GetType().Name)).ToList();
            foreach (var model in listeners) model.TryModifyEnergyCostInCombat(card, cost, out cost);
            foreach (var model in listeners) model.TryModifyEnergyCostInCombatLate(card, cost, out cost);
            return Math.Max(0, (int)cost);
        }
        catch
        {
            return 0;
        }
    }
}
