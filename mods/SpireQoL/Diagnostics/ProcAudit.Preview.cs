using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

public sealed partial class ProcAudit
{
    /// <summary>
    /// Play Preview (decision #183) held to the play: what it showed for the card at the target it was played at against the board the
    /// play left. That board is one of the play's outcomes, so the damage you take from it at the end of the turn must lie in the
    /// preview's range, and each enemy's intent on it (a hit's damage on you) in the range the preview drew on its intent.
    /// </summary>
    private static void PreviewIssues(Window window, List<CombatHistoryEntry> entries, List<string> issues, ModelLines model)
    {
        var sim = window.Prediction?.Sim;
        if (sim == null || window.Prediction?.OutcomeByAim is not { } outcomes || sim.AimFor(window.Target) is not { } aim || !outcomes.TryGetValue(aim, out var preview))
        {
            model.Skip("preview", SkipReason.NoOutcomeForTarget);
            return;
        }
        if (preview.Truncated || preview.AnyUnmodelled)
        {
            model.Skip("preview", preview.Truncated ? SkipReason.OutcomeCapOrUnmodelled : UnmodelledOr(preview.UnmodelledReasons, SkipReason.OutcomeCapOrUnmodelled));
            return;
        }
        if (AutoPlayedUnheld(window, entries))
        {
            model.Skip("preview", AutoPlayReason(window, entries, SkipReason.AutoPlayedCards));
            return;
        }
        if (window.FightEnded)
        {
            FightEndPreviewIssues(window, entries, sim, preview, issues, model);
            return;
        }
        if (window.After == null || window.AfterIds == null)
        {
            model.Skip("preview", window.AfterSkipped ?? SkipReason.BoardAfterNotCaptured);
            return;
        }
        if (PostPlay(window, out var postSkipped) is not { } post)
        {
            model.Skip("preview", postSkipped);
            return;
        }
        if (PickTookAFollowedCard(window) is { } picked)
        {
            model.Skip("preview", SkipReason.PickTookCardPreviewKeeps, picked);
            return;
        }
        // The preview is the play's whole turn: what the play itself took from you (Thorns as you hit, a card's HP cost) is in it, and gone already
        // from the board it left, so it's added back from the history.
        var tookInPlay = TakenInPlay(window, entries);
        if (post.TakenMin + tookInPlay < preview.TakenMin || post.TakenMax + tookInPlay > preview.TakenMax)
            issues.Add($"Play Preview: HP lost by the end of the turn showed {Range(preview.TakenMin, preview.TakenMax)}, the play took {tookInPlay} and the board it left gives {Range(post.TakenMin, post.TakenMax)}");
        foreach (var (creature, id) in sim.Ids)
        {
            if (!preview.IntentsAfterPlay.TryGetValue(id, out var intent) || intent.DeadInSome) continue;
            if (!window.AfterIds.TryGetValue(creature, out var afterId) || window.After.Enemy(afterId) is not { Alive: true, Intent.Count: > 0 } enemy) continue;
            var now = SimEngine.IntentDamage(window.After, enemy, hit: 0, Who.You);
            if (now < intent.Least || now > intent.Most)
                issues.Add($"Play Preview: {enemy.Name}'s intent showed {Range(intent.Least, intent.Most)} a hit, the board the play left gives {now}");
        }
    }

    /// <summary>
    /// Play Preview of a play that won the fight (decision #298): there's no end of turn after it, so you take nothing, which the preview's range
    /// must hold (some outcome of the play ends the fight); and an enemy dead as the fight ends died in this play, which its intent must have
    /// allowed (dead in some outcome). One the fight ended with you, or whose dead weren't read, isn't checked (counted).
    /// </summary>
    private static void FightEndPreviewIssues(Window window, List<CombatHistoryEntry> entries, Combat.SimInputs sim, SimOutcome preview, List<string> issues, ModelLines model)
    {
        if (window.DeadAtFightEnd == null || Sts2State.Me?.Creature is not { IsAlive: true })
        {
            model.Skip("preview", window.DeadAtFightEnd == null ? SkipReason.FightEndedKillsUnread : SkipReason.FightEndedWithYou);
            return;
        }
        if (preview.TakenMin > TakenInPlay(window, entries))
            issues.Add($"Play Preview: the play won the fight, but the preview showed {Range(preview.TakenMin, preview.TakenMax)} HP lost in every outcome, more than the {TakenInPlay(window, entries)} the play took");
        foreach (var (creature, id) in sim.Ids)
            if (window.DeadAtFightEnd.Contains(creature) && sim.Start.Enemy(id) is { Hp: > 0 } start && preview.IntentsAfterPlay.TryGetValue(id, out var intent) && !intent.DeadInSome)
                issues.Add($"Play Preview: {start.Name} died in the play that won the fight, but its intent showed it alive in every outcome");
    }

    /// <summary>
    /// A card the simulator follows in your hand (one that acts there as the turn ends, an Ethereal one, one that acts when exhausted, one that plays
    /// from your exhaust pile once exhausted) that your pick
    /// inside the play took (CardSelectCmd.FromHand: Begone's transform, an exhaust you choose), by name; null when there's none. The play's
    /// simulation takes a card that changes nothing it follows (SimEngine.RunLeaveHand, decision #167), so the board your pick left isn't the
    /// preview's to match: BEGONE! on an Infection left its 3 out of the turn the preview showed.
    /// </summary>
    private static string? PickTookAFollowedCard(Window window)
    {
        if (window.FullBefore == null || window.FullAfter == null || !CodeIndex.Does(window.Card.GetType(), PicksFromHand, Array.Empty<string>())) return null;
        foreach (var (card, before) in window.FullBefore.Cards)
        {
            if (before.Pile != MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand || ReferenceEquals(card, window.Card)) continue;
            if (window.FullAfter.Cards.TryGetValue(card, out var after) && after.Pile == MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand) continue;
            // Or one that, exhausted, plays itself from your exhaust pile as the turn ends (Howl from Beyond: True Grit+ choosing it).
            var exhaustPlays = SimAdapter.PlaysItself(card) && window.FullAfter.Cards.TryGetValue(card, out var moved) && moved.Pile == MegaCrit.Sts2.Core.Entities.Cards.PileType.Exhaust;
            var followed = SimEngine.ActsInHandAtTurnEnd(card.GetType().Name) || CardEnergy.WhenExhausted(card) > 0 || exhaustPlays
                           || card.Keywords.Contains(MegaCrit.Sts2.Core.Entities.Cards.CardKeyword.Ethereal);
            if (followed) return SafeTitle(card);
        }
        return null;
    }

    private static readonly string[] PicksFromHand = { "CardSelectCmd.FromHand*" };

    /// <summary>
    /// The HP the play took from you (each damage to your creature in its history: an enemy's Thorns as you hit, a card's HP cost), which the
    /// preview's turn counts (SimOutcome.TakenMin: every HP you lose from the play on) and the board the play left doesn't.
    /// </summary>
    private static int TakenInPlay(Window window, List<CombatHistoryEntry> entries)
    {
        var you = window.Card.Owner.Creature;
        var taken = 0;
        foreach (var entry in entries)
            if (entry is DamageReceivedEntry hit && ReferenceEquals(hit.Receiver, you)) taken += hit.Result.UnblockedDamage;
        return taken;
    }

    /// <summary>
    /// The end of turn from the board the play left, searched once for the lethal and preview checks on a worker (decision #881: CheckSearches); null,
    /// with why (<paramref name="skipped"/>), when that search stopped at a cap or met something not modelled, or was stopped before it was over.
    /// </summary>
    private static SimOutcome? PostPlay(Window window, out SkipReason skipped)
    {
        var searched = CheckSearches.OutcomeOf(window.PostPlayRun);
        skipped = searched == null ? SkipReason.SimulationPending : SkipReason.BoardAfterCapOrUnmodelled;
        return searched is { Truncated: false, AnyUnmodelled: false, Branches.Count: > 0 } post ? post : null;
    }

    /// <summary>
    /// The board the play left as shown (teammates' hands left out when the setting is off: decisions #25, #94), the end of turn from it what PostPlay reads.
    /// </summary>
    private static SimState PostPlayStart(Window window, Combat.SimInputs sim) => sim.FullStart != null ? window.After!.WithoutTeammateHands() : window.After!;

    /// <summary>
    /// The lethal or the preview check may read the end of turn from the board the play left (PostPlay): a simulation, the board read, the fight going on,
    /// and no auto-play the check can't hold the play to, the tests both make before it (their other tests, a cheap read of the prediction, after it).
    /// </summary>
    private static bool NeedsPostPlay(Window window, List<CombatHistoryEntry> entries) =>
        window.Prediction?.Sim != null && !window.FightEnded && window.After != null && window.AfterIds != null && !AutoPlayedUnheld(window, entries);
}
