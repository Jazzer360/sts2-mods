using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Data;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Features;

/// <summary>
/// The checks for card relics outside fights (docs/CARD_ODDS.md phase 4, decision #63):
///  - Card rules: after an event option or a card reward pick, each card that joined your deck against the rules of the relics
///    that change cards (the eggs, Fresnel Lens). Every card joining the deck, transforms included, goes through
///    Hook.ModifyCardBeingAddedToDeck, so a card the rule says the relic changes but that arrived unchanged is a wrong rule:
///    reported (<c>card-rule</c>). The rule is asked of the card as it came to that hook, and whether the relic changed it is the hook's own word
///    (decisions #602, #886: CardAddModifiers), so a card the rule says it doesn't change that the relic did is reported too, and a card the egg had
///    upgraded as the reward offered it is one it doesn't change as it joins. Where the add wasn't seen, the rule is asked of the card before any
///    change, and a changed card is judged by its look and only logged (it may have come upgraded or enchanted some other way: a reward's upgrade
///    roll, Glitter).
///  - Odds: for each icon with a chance, whether one of its cards came up (among the cards offered while the option ran, or
///    the cards it added). Logged only (<c>[audit] [odds]</c>): a chance can't be checked on one choice, only across many.
/// </summary>
public sealed partial class RunReminders
{
    private static void CheckCardRules(Player me, List<CardModel> added, bool givesUpgraded, ICollection<RelicModel>? shown, string where)
    {
        var cards = added.Where(card => card.Type != CardType.Curse).ToList();
        if (cards.Count == 0) return;
        foreach (var relic in me.Relics)
        {
            var name = relic.GetType().Name;
            if (CardAffinity.For(name) is not { Kind: AffinityKind.Modifies, Shows: { } shows } rule) continue;
            foreach (var card in cards)
            {
                // What the rule said of the card as it came, and whether the hook says the relic changed it, where its add was seen (decision #886).
                var joining = JoiningWith(relic, card);
                if (joining == null && CardAddModifiers.Of(card) != null) continue; // seen, before you had the relic: it had no part in it
                // Not seen: cards the option upgrades itself (Astrolabe) can't tell an egg's upgrade apart, and a card that arrived with another
                // enchantment (Glitter, an event's) can't take Fresnel Lens' Nimble.
                if (joining == null && (givesUpgraded && rule.Change == CardChange.Upgrade || rule.Change == CardChange.Enchant && card.Enchantment != null && !shows(card))) continue;
                bool predicted, changed;
                try
                {
                    (predicted, changed) = joining ?? (CardAffinity.AppliesTo(rule, card.IsCanonical ? card : card.CanonicalInstance), shows(card));
                }
                catch (Exception ex)
                {
                    // The rule or the card's state couldn't be read: reported as the exception it is, and counted, rather than passed.
                    Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, $"reminders:card-rule:{name}");
                    Telemetry.Audits.Skipped(Telemetry.Audits.Reminders, SkipReason.CardRuleUnread, $"{name} on {card.GetType().Name}");
                    continue;
                }
                var what = $"{where}: {name} on {card.GetType().Name}: rule says {(predicted ? "changes" : "doesn't change")}, card {(changed ? "changed" : "unchanged")}"
                    + (shown != null ? $", icon {(shown.Contains(relic) ? "shown" : "not shown")}" : "");
                if (predicted == changed)
                {
                    ModEntry.Log.Detail($"[audit] [card-rule] {what}, matched");
                    Telemetry.Audits.Done(Telemetry.Audits.Reminders, matched: true, "card rule");
                    continue;
                }
                ModEntry.Log.Detail($"[audit] [card-rule] {what}");
                // The rule said no change and the card looks changed, its add not seen: something else may have changed it (a reward's upgrade roll,
                // an event's enchantment), so logged only, and counted. With the hook's word, the relic changed it: a wrong rule.
                if (!predicted && joining == null)
                {
                    Telemetry.Audits.Skipped(Telemetry.Audits.Reminders, SkipReason.CardRuleCardChanged, $"{name} on {card.GetType().Name}");
                    continue;
                }
                Telemetry.Audits.Done(Telemetry.Audits.Reminders, matched: false, "card-rule");
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("reminders", predicted
                        ? $"{name}'s card rule says it changes {card.GetType().Name}, but it arrived unchanged"
                        : $"{name}'s card rule says it doesn't change {card.GetType().Name}, but it changed it",
                    new[] { "card-rule", name, card.GetType().Name }, what);
            }
        }
    }

    /// <summary>
    /// How a card joined the deck as far as one relic goes (CardAddModifiers): whether its card rule said it changes the card as it came, and whether the
    /// game's hook says it did; null where the add wasn't seen, or the relic wasn't yet held then (one the same option gave).
    /// </summary>
    internal static (bool Predicted, bool Changed)? JoiningWith(RelicModel relic, CardModel card) =>
        CardAddModifiers.Of(card) is { } joining && joining.RulesSay.TryGetValue(relic, out var says) ? (says, joining.ChangedBy.Contains(relic)) : null;

    /// <summary>Whether a card that came up (offered as it was, or added) is one a relic's icon was about.</summary>
    private static bool CameUp(CardAffinityRule rule, CardModel card, List<CardAffinityRule> held, bool givesUpgraded)
    {
        var canonical = card.IsCanonical ? card : card.CanonicalInstance;
        // A modifier is judged on the card before it changed it; a boost on the card as you got it, or as a modifier would change it.
        if (rule.Kind == AffinityKind.Modifies) return CardAffinity.AppliesWith(rule, canonical, held, givesUpgraded);
        return CardAffinity.AppliesTo(rule, card) || CardAffinity.Made(card).Any(otherCard => CardAffinity.AppliesTo(rule, otherCard))
            || CardAffinity.AppliesWith(rule, canonical, held, givesUpgraded);
    }

    private static void LogOdds(Window window, List<CardModel> added)
    {
        if (ReadyCardsOf(window.Option) is not { } read) return;
        var held = Held(window.Me);
        foreach (var relic in window.Shown)
        {
            if (CardAffinity.For(relic.GetType().Name) is not { } rule) continue;
            (double Low, double High)? chance;
            try { chance = read.Chance(window.Me, card => CardAffinity.AppliesWith(rule, card, held, read.GivesUpgraded)); }
            catch { continue; }
            if (chance is not { } lowHigh || lowHigh.Low >= 1) continue;
            var seen = window.Offered.Concat(added).ToList();
            var cameUp = seen.Any(card => CameUp(rule, card, held, read.GivesUpgraded));
            ModEntry.Log.Detail($"[audit] [odds] {window.Option.TextKey} {relic.GetType().Name}: predicted {lowHigh.Low:P0}"
                + (lowHigh.High > lowHigh.Low ? $"–{lowHigh.High:P0}" : "") + $", came up: {(cameUp ? "yes" : "no")} ({window.Offered.Count} offered, {added.Count} added)");
        }
    }
}
