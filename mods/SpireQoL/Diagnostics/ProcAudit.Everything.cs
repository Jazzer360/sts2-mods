using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Data;
using Sts2Mods.Core.Game;
using MegaCrit.Sts2.Core.Models.Relics;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: Everything else the play changed that no code that ran explains (energy, HP, cards, relics), and shuffles.</summary>
public sealed partial class ProcAudit
{
    // ------------------------------------------------------------------ everything else

    /// <summary>
    /// Energy, stars, gold, HP, max HP, your cards and relics before and after the play (PlaySnapshot):
    /// a change no code that ran explains is reported with the sources present that could have made it.
    /// </summary>
    private static void EverythingIssues(Window window, Player me, List<CombatHistoryEntry> entries, List<AbstractModel> flashed, List<string> issues, ModelLines model)
    {
        if (window.FullBefore != null && window.FullAfter == null && window.AfterSkipped != null) model.Skip("your cards, relics and resources after the play", window.AfterSkipped);
        if (window.FullBefore == null || window.FullAfter == null) return;
        var combat = Sts2State.Combat;
        if (combat == null) return;
        var present = new List<AbstractModel>();
        present.AddRange(me.Relics);
        foreach (var creature in combat.Creatures)
        {
            present.AddRange(creature.Powers);
            if (creature.Monster != null) present.Add(creature.Monster);
        }
        foreach (var card in window.FullBefore.Cards.Keys)
        {
            present.Add(card);
            if (card.Enchantment != null) present.Add(card.Enchantment);
            if (card.Affliction != null) present.Add(card.Affliction);
        }
        var tabbed = window.Predicted.Select(tab => tab.Key.Contains(':') ? Sim.CardTabs.SourceClassOf(tab.Key) : tab.Key).ToHashSet();
        // Code that ran: the card, sources with a tab, sources that flashed, cards it auto-played, cards
        // it drew (and their enchantments), sources that react to draws when it drew, and cards it exhausted that react to that.
        var autoPlayed = entries.OfType<CardPlayStartedEntry>().Where(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay).Select(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.Card).ToList();
        var drawn = entries.OfType<CardDrawnEntry>().Where(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me).Select(cardDrawnEntry => cardDrawnEntry.Card).ToList();
        // Cards it exhausted that act when exhausted run their own AfterCardExhausted (Drum of Battle's energy); not their play's code.
        var exhaustReactors = entries.OfType<CardExhaustedEntry>().Where(cardExhaustedEntry => cardExhaustedEntry.Card.Owner == me).Select(cardExhaustedEntry => cardExhaustedEntry.Card.GetType())
            .Where(type => CodeIndex.Does(type, Array.Empty<string>(), new[] { nameof(AbstractModel.AfterCardExhausted) }));
        var drawReactors = drawn.Count == 0 ? Enumerable.Empty<AbstractModel>()
            : present.Where(otherModel => CodeIndex.Does(otherModel.GetType(), Array.Empty<string>(), new[] { "AfterCardDrawn", "AfterCardDrawnEarly" }));
        // A death in the play runs death hooks, including those of powers gone by its end (Dampen comes
        // off you when its caster dies and upgrades your cards back).
        var deathReactors = !DiedInPlay(window, entries) ? Enumerable.Empty<Type>()
            : present.Select(otherModel => otherModel.GetType())
                .Concat(window.PowersBefore?.Keys.Select(key => PowerTypeNamed(key.Item2)).OfType<Type>() ?? Enumerable.Empty<Type>())
                .Where(type => CodeIndex.Does(type, Array.Empty<string>(), DeathHooks));
        var explainers = TabbedSources(present, window.PowersBefore?.Keys.Select(key => key.Item2), tabbed)
            .Concat(flashed.Select(otherModel => otherModel.GetType())).Append(window.Card.GetType())
            .Concat(autoPlayed.Select(card => card.GetType()))
            .Concat(drawn.Select(card => card.GetType())).Concat(drawn.Where(card => card.Enchantment != null).Select(card => card.Enchantment!.GetType()))
            .Concat(drawReactors.Select(drawReactor => drawReactor.GetType()))
            .Concat(exhaustReactors)
            // Orbs the play may have evoked (channelling into full slots, evoke cards): Plasma's energy.
            .Concat(entries.OfType<OrbChanneledEntry>().Any() || CodeIndex.Does(window.Card.GetType(), new[] { "OrbCmd.Evoke*" }, Array.Empty<string>()) ? window.FullBefore.Orbs : Enumerable.Empty<Type>())
            .Concat(deathReactors)
            // Powers the play applied (decision #758): their AfterApplied ran and their passes act from then on (Phantom Blades' Retain on its owner's Shivs).
            .Concat(AppliedInThePlay(entries.OfType<PowerReceivedEntry>().Select(received => (received.Power.GetType(), received.Amount))))
            // Your powers a play uses up (Free Attack, Free Skill, Free Power): the costs they lowered go back up.
            .Concat(window.PowersBefore?.Keys.Where(key => key.Item1 == me.Creature && SpentByAnyPlay.Contains(key.Item2)).Select(key => PowerTypeNamed(key.Item2)).OfType<Type>() ?? Enumerable.Empty<Type>())
            .Distinct().ToList();
        var tracked = new HashSet<string>(tabbed);
        foreach (var relicCounterSpec in RelicSpecs.All) tracked.Add(relicCounterSpec.TypeName);
        tracked.UnionWith(RelicTracking.CountsForLater);
        // Random auto-plays (The Fool) can change any relic's state the way their own plays would (Ripple Basin
        // armed until an attack is played): which cards they were is a roll.
        if (UnpredictedAutoPlay(window, entries, me)) foreach (var relic in me.Relics) tracked.Add(relic.GetType().Name);
        issues.AddRange(PlaySnapshot.Unexplained(window.FullBefore, window.FullAfter, window.Card, entries, window.Shuffles, explainers, present, me, tracked));

        // ---- Cards that come back to your hand by their own hooks (decision #549: Make It So, Right Hand Hand, Whistling Arrows, read from their code):
        // what moved back during the play against the copies its simulation brought back (its log, SimKeys.Returned: the return tabs' source). A card
        // moving itself always explains its own move, so this is the only check on them.
        if (window.FullBefore != null && window.FullAfter != null)
        {
            var drawnNow = entries.OfType<CardDrawnEntry>().Select(cardDrawnEntry => cardDrawnEntry.Card).ToHashSet(ReferenceEqualityComparer.Instance);
            var cameBack = window.FullAfter.Cards
                .Where(entry => SpireQoL.Sim.SimEngine.FollowsCopies(entry.Key.GetType().Name) && entry.Value.Pile == PileType.Hand && !ReferenceEquals(entry.Key, window.Card)
                             && window.FullBefore.Cards.TryGetValue(entry.Key, out var was) && was.Pile != PileType.Hand && !drawnNow.Contains(entry.Key))
                .GroupBy(entry => entry.Key.GetType().Name).ToDictionary(group => group.Key, group => group.Count());
            var simulated = window.Prediction?.OutcomeAt(window.Target) is { } outcome
                ? outcome.PlayFiredAny.Items.Select(entry => entry.Name).Where(name => name.StartsWith(SpireQoL.Sim.SimKeys.ReturnedPrefix, StringComparison.Ordinal) && !name.Contains('@'))
                    .Select(name => name[SpireQoL.Sim.SimKeys.ReturnedPrefix.Length..])
                : Enumerable.Empty<string>();
            var randomPlays = UnpredictedAutoPlay(window, entries, me);
            foreach (var name in cameBack.Keys.Union(simulated).ToList())
            {
                var came = cameBack.GetValueOrDefault(name);
                if (window.Prediction?.Logged(SpireQoL.Sim.SimKeys.Returned(name), window.Target) is not (var least, var most))
                {
                    model.Skip("returned", SkipReason.SimulationNoOutcome, $"{name} came back to your hand {came} times");
                    continue;
                }
                if (came >= least && came <= most) continue;
                if (randomPlays) model.Skip("returned", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays), $"{name} came back to your hand {came} times");
                else issues.Add(came > most
                    ? $"no tab: {name} came back to your hand {came} times, predicted at most {most}"
                    : $"didn't fire: {name} came back to your hand {came} times, predicted at least {least}");
            }
        }
    }

    /// <summary>
    /// The powers a play applied, each received with a positive amount (decision #758): code that ran, so what it changes is explained. A power lands with
    /// its AfterApplied (main's Phantom Blades gives its owner's Shivs Retain there with CardCmd.ApplyKeyword), and its passes act from then on (beta's
    /// Phantom Blades gives it in TryModifyKeywordsInCombat): issue #583's "untracked card keywords: Shiv [Exhaust]→[Exhaust,Retain]" on Phantom Blades' play.
    /// </summary>
    internal static IEnumerable<Type> AppliedInThePlay(IEnumerable<(Type Power, decimal Amount)> received)
        => received.Where(power => power.Amount > 0).Select(power => power.Power).Distinct();

    /// <summary>
    /// The classes of the sources with a tab, which ran in the play: the models present after it, and the powers present as it began, whose
    /// creature may have died in it. Sic 'Em's summon on the hit that kills its enemy: CreatureCmd.Damage tells AfterDamageGiven before the death
    /// takes the dead creature's powers off (Creature.RemoveAllPowersAfterDeath), so the power did its part and is gone by the play's end.
    /// </summary>
    internal static IEnumerable<Type> TabbedSources(IEnumerable<AbstractModel> present, IEnumerable<string>? powersBefore, IReadOnlySet<string> tabbed)
        => present.Select(otherModel => otherModel.GetType()).Where(type => tabbed.Contains(type.Name))
            .Concat((powersBefore ?? Enumerable.Empty<string>()).Where(tabbed.Contains).Select(PowerTypeNamed).OfType<Type>())
            .Distinct();

    // ------------------------------------------------------------------ shuffles

    /// <summary>
    /// Shuffles during the play (CardPileCmd.Shuffle prefix) against its simulation's (the Shuffle Tag and shuffle procs): at the target it
    /// was played at, a shuffle in every outcome is predicted, one in none not (decision #193).
    /// </summary>
    private static void ShuffleIssues(Window window, Player me, List<CombatHistoryEntry> entries, List<AbstractModel> flashed, List<string> issues, ModelLines model)
    {
        var prediction = window.Prediction;
        if (prediction == null) return;
        if (prediction.Sim?.AimFor(window.Target) is not { } aim || prediction.OutcomeByAim is not { } outcomes || !outcomes.TryGetValue(aim, out var outcome) || outcome.Truncated)
        {
            model.Skip("shuffle", SkipReason.SimulationNoOutcome);
            return;
        }
        var shuffled = window.Shuffles > 0;
        var key = SpireQoL.Sim.SimKeys.PlayEvent(SpireQoL.Sim.CardEvent.Shuffled);
        if (shuffled ? outcome.PlayFiredAny[key] > 0 : outcome.PlayFiredEvery[key] == 0) return;
        var autoPlayed = UnpredictedAutoPlay(window, entries, me);
        var drawReactive = flashed.Any(otherModel => DrawReactive(otherModel.GetType()) && (prediction.Unmodelled.Count > 0 || DrawReactiveUnfollowed(otherModel.GetType())) || otherModel.GetType().Name is nameof(GremlinHorn) or nameof(UnceasingTop));
        var draws = entries.OfType<CardDrawnEntry>().Count(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me);
        var why = $"(draws: predicted {outcome.PlayFiredEvery[SpireQoL.Sim.SimKeys.PlayEvent(SpireQoL.Sim.CardEvent.Drawn)]}-{outcome.PlayFiredAny[SpireQoL.Sim.SimKeys.PlayEvent(SpireQoL.Sim.CardEvent.Drawn)]}{(prediction.Logged(nameof(MegaCrit.Sts2.Core.Models.Powers.NoDrawPower), window.Target) is { Most: > 0 } ? ", blocked" : "")}, actual {draws})";
        if (!shuffled && window.FightEnded)
        {
            // The play's hit ended the fight (Compile Driver on the last enemy): its draws, and their shuffle, never came.
            model.Skip("shuffle", SkipReason.FightEnded, $"didn't happen {why}");
            return;
        }
        if (autoPlayed || (shuffled && drawReactive))
        {
            model.Skip("shuffle", SkipReason.AfterAutoPlaysOrDrawReactive, $"{(shuffled ? "happened" : "didn't happen")} {why}");
            return;
        }
        issues.Add(shuffled
            ? $"shuffle: not predicted, but the discard pile was shuffled {why}"
            : $"shuffle: predicted, but no shuffle happened {why}");
    }
}
