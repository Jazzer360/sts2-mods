using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Models.Powers;
using SkipReason = SpireQoL.Telemetry.SkipReason;
using SkipGroup = SpireQoL.Telemetry.SkipGroup;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: Every power that changed during the play, and every bonus a play gave up, against the tabs and the card's own code.</summary>
public sealed partial class ProcAudit
{
    // ------------------------------------------------------------------ every power

    /// <summary>Powers the simulator tracks itself: the after-play check compares them.</summary>
    private static readonly HashSet<string> SimComparedPowers = new()
    {
        nameof(PoisonPower), nameof(PlatingPower), nameof(JuggernautPower), nameof(ThornsPower), nameof(FlameBarrierPower), nameof(FeelNoPainPower),
        nameof(FlutterPower),
    };

    /// <summary>
    /// Every power on every creature, before the play against after it: a power that went down or
    /// away with nothing in the play to explain it. Explained: powers the card applies, powers that
    /// flashed (they acted: Slippery, Curl Up...), sources with a tab, Artifact when the card
    /// applies debuffs, temporary powers, the simulator's own powers (compared already), and anything on
    /// a creature that died. Increases are the budget check's ("unexplained: powers applied").
    /// </summary>
    private static void PowerChangeIssues(Window window, Player me, List<CombatHistoryEntry> entries, List<AbstractModel> flashed, List<string> issues, ModelLines model)
    {
        if (window.PowersBefore == null || window.PowersAfter == null)
        {
            model.Skip("unexplained powers", window.AfterSkipped ?? SkipReason.PowersNotCaptured);
            return;
        }
        // The card's own powers, and those of cards it auto-played.
        var own = OwnPowerTypes(window.Card).Select(type => type.Name).ToHashSet();
        foreach (var cardPlayStartedEntry in entries.OfType<CardPlayStartedEntry>().Where(entry => entry.CardPlay.IsAutoPlay))
            own.UnionWith(OwnPowerTypes(cardPlayStartedEntry.CardPlay.Card).Select(type => type.Name));
        // The powers its simulation changed (decision #479: a shot's Impaled and Aim, an attack's count on Impaled, a block card's Stretch); with no
        // finished outcome, a change nothing else explains isn't checked.
        var simulated = SimulatedPowerChanges(window.Prediction, window.Target);
        if (simulated != null) own.UnionWith(simulated);
        var acted = flashed.Select(otherModel => otherModel.GetType().Name).ToHashSet();
        var tabbed = window.Predicted.Select(tab => tab.Key.Contains(':') ? CardTabs.SourceClassOf(tab.Key) : tab.Key).ToHashSet();
        // Artifact blocks any debuff, temporary ones included (Dark Shackles).
        var debuffs = own.Any(typeName => PowerTypeNamed(typeName) is { } type && SimReaders.IsDebuffType(type));
        var died = DiedInPlay(window, entries);
        var attacked = AnAttackPlayed(window.Card, entries.OfType<CardPlayStartedEntry>().Where(entry => entry.CardPlay.IsAutoPlay).Select(entry => entry.CardPlay.Card));
        foreach (var ((creature, type), before) in window.PowersBefore)
        {
            var after = window.PowersAfter.TryGetValue((creature, type), out var amountAfter) ? amountAfter : 0;
            if (after >= before) continue;
            if (!creature.IsAlive) continue;
            // Killed in the play but kept in the fight (the Waterfall Giant erupts): its powers come off at death
            // (ShouldPowerBeRemovedAfterOwnerDeath), all but the one keeping it there.
            if (entries.OfType<DamageReceivedEntry>().Any(damage => damage.Result.WasTargetKilled && damage.Result.Receiver == creature)) continue;
            if (own.Contains(type) || acted.Contains(type) || tabbed.Contains(type) || SimComparedPowers.Contains(type)) continue;
            if (creature == me.Creature && SpentByAnyPlay.Contains(type)) continue;
            if (creature == me.Creature && SpentByAttack(type) && attacked) continue;
            // A double-play source this play used (Burst, Duplication: ModifyCardPlayCount, then a stack goes) when the card
            // played more than once: its tag is Keyword Tags' (the game's own play-count query), not a proc rule.
            if (creature == me.Creature && PowerTypeNamed(type) is { } countSource
                && CodeIndex.Does(countSource, Array.Empty<string>(), new[] { "ModifyCardPlayCount" })
                && entries.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.Card == window.Card && cardPlayStartedEntry.CardPlay.PlayCount > 1)) continue;
            if (creature == me.Creature && Stats.Contains(type)
                && acted.Concat(tabbed).Any(source => EffectsOf(source).Contains(Effect.Power))) continue;
            // A tabbed or flashed power on that creature removes it (Plow takes the Ceremonial Beast's Strength
            // as it stuns her: PowerCmd.Remove; the index has no type arguments).
            // (Read from the powers before the play: Plow removes itself too.)
            if (window.PowersBefore.Keys.Any(key => key.Item1 == creature && (acted.Contains(key.Item2) || tabbed.Contains(key.Item2))
                                             && PowerTypeNamed(key.Item2) is { } src
                                             && CodeIndex.Does(src, new[] { "PowerCmd.Remove" }, Array.Empty<string>()))) continue;
            var baseline = creature.IsEnemy ? BaselineHasIt(window, type, creature) : false;
            if (baseline == true) continue;
            // A power that counts down on each hit through its owner's block (Slumber, Flutter: AfterDamageReceived →
            // PowerCmd.Decrement), and this play got damage through to it.
            if (entries.OfType<DamageReceivedEntry>().Any(damage => damage.Result.Receiver == creature && damage.Result.UnblockedDamage > 0)
                && PowerTypeNamed(type) is { } counted
                && CodeIndex.Does(counted, new[] { "PowerCmd.Decrement" }, Array.Empty<string>())
                && CodeIndex.Does(counted, Array.Empty<string>(), new[] { "AfterDamageReceived" })) continue;
            if (type == nameof(ArtifactPower) && debuffs) continue;
            if (after == 0 && RemovesItselfUnmodelled(type)) continue;
            if (creature.Powers.FirstOrDefault(power => power.GetType().Name == type) is ITemporaryPower) continue;
            // A death in the play: powers that react to it (Dampen comes off you when its caster dies).
            if (died && PowerTypeNamed(type) is { } otherType && CodeIndex.Does(otherType, Array.Empty<string>(), DeathHooks)) continue;
            var who = creature == me.Creature ? "you" : creature.Monster?.GetType().Name ?? "creature";
            if (baseline == null) model.Skip("unexplained powers", SkipReason.SimulationPending, $"{type} on {who} {before}→{after}");
            else if (simulated == null) model.Skip("unexplained powers", SkipReason.PowersNoOutcome, $"{type} on {who} {before}→{after}");
            else issues.Add($"power went down: {type} on {who} {before}→{after}, with nothing in the play to explain it");
        }
    }

    /// <summary>
    /// The end-of-turn forecast without this play already has this simulator-tab power on <paramref name="enemy"/> going off, so its tab rule
    /// rightly showed nothing: its own outcome rule, given the turn ended now, has none for it here (SimModel.OutcomeTab: it happens anyway;
    /// stunned for Shriek, Plow, Burrowed, Flutter, woken for Asleep, Slumber's last stack). Null where the turn without the play was still being searched
    /// at the check's last ask (decision #901: CheckSearches.Baseline).
    /// </summary>
    private static bool? BaselineHasIt(Window window, string power, Creature enemy)
    {
        if (JudgedOnTheTurn(window, power, enemy) is not { } judged) return false;
        return CheckSearches.OutcomeOf(window.BaselineRun) is { } endingNow ? CardTabs.AlreadySetOff(judged.Model, window.Prediction!.Sim!.Start, endingNow, judged.EnemyId) : null;
    }

    /// <summary>The model and the simulation's id of a simulator-tab power on <paramref name="enemy"/> judged on how the turn ends (what BaselineHasIt asks about); null for any other.</summary>
    private static (SimModel Model, int EnemyId)? JudgedOnTheTurn(Window window, string power, Creature enemy) =>
        SimTabSources.Value.Contains(power) && SimModels.Get(power) is { JudgedOnOutcome: true } model && window.Prediction?.Sim is { } sim
        && sim.Ids.TryGetValue(enemy, out var id) ? (model, id) : null;

    /// <summary>The play set off, or took down, an enemy's power BaselineHasIt is asked about: few plays do, so few search the turn without them.</summary>
    private static bool NeedsBaseline(Window window)
    {
        if (window.Flashes.Any(flash => flash.Model is PowerModel { Owner: { IsEnemy: true } owner } power && JudgedOnTheTurn(window, power.GetType().Name, owner) != null)) return true;
        if (window.PowersBefore == null || window.PowersAfter == null) return false;
        return window.PowersBefore.Any(entry => entry.Key.Item1.IsEnemy && window.PowersAfter.GetValueOrDefault(entry.Key) < entry.Value
            && JudgedOnTheTurn(window, entry.Key.Item2, entry.Key.Item1) != null);
    }

    /// <summary>The drawn-card chances shown and what happened, over the session (decision #119): a report once if they drift apart.</summary>
    private static readonly OddsTally DrawnOdds = new();
    private static bool _drawnDriftReported;

    /// <summary>
    /// A card that acts on what it draws (decision #119): what its draw gave (Escape Plan: a Skill or not; Pillage: the Attacks it
    /// drew; Scrape: the cards it drew that cost 0), read from the play's draws, must be an outcome its simulation had; the chance its
    /// tab showed is logged with what happened ([audit] [odds]) and added up over the session, as the death chances are.
    /// </summary>
    private static void DrawnIssues(Window window, Player me, List<CombatHistoryEntry> entries, List<string> issues, ModelLines model)
    {
        var name = window.Card.GetType().Name;
        if (SimAdapter.DrawnCardReaderOf(window.Card.GetType()) is not { } reader) return; // a card that doesn't act on what it draws
        if (window.Prediction?.Drawn is not { } distribution)
        {
            model.Skip("drawn", SkipReason.NoDrawnChances, name);
            return;
        }
        if (window.FightEnded) { model.Skip("drawn", SkipReason.FightEnded, name); return; }
        if (UnpredictedAutoPlay(window, entries, me)) { model.Skip("drawn", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays), name); return; }
        if (window.Prediction.SimIncomplete || window.Prediction.Unmodelled.Count > 0) { model.Skip("drawn", window.Prediction.SimIncomplete ? SkipReason.SimulationCapOrUnmodelled : UnmodelledOr(window.Prediction.Unmodelled, SkipReason.SimulationCapOrUnmodelled), name); return; }
        var drawn = entries.OfType<CardDrawnEntry>().Where(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me).Select(cardDrawnEntry => cardDrawnEntry.Card).ToList();
        static bool Free(CardModel card)
        {
            try { return !card.EnergyCost.CostsX && card.EnergyCost.GetWithModifiers(CostModifiers.All) == 0; } catch { return false; }
        }
        var actual = reader.What == SimAdapter.DrawnCardReader.Reads.Cost ? drawn.Count(Free)
            : reader.Counts ? drawn.Count(card => SimReaders.TypeOf(card) == reader.Type)
            : drawn.Count > 0 && SimReaders.TypeOf(drawn[0]) == reader.Type ? 1 : 0;
        if (!distribution.TryGetValue(actual, out var share) || share <= 0)
        {
            issues.Add($"drawn: {name} gave {actual}, which its simulation had no chance of ({string.Join(", ", distribution.Select(entry => $"{entry.Key}: {entry.Value:0.###}"))})");
            return;
        }
        // The chance shown, and whether it happened.
        double likelihood;
        bool happened;
        if (reader.Counts)
        {
            var (tally, chance) = DrawnChance.MostLikely(distribution);
            (likelihood, happened) = (chance, actual == tally);
        }
        else (likelihood, happened) = (DrawnChance.ChanceOfAny(distribution), actual > 0);
        if (likelihood <= 0 || likelihood >= 1) return; // certain either way: the check above holds it
        ModEntry.Log.Detail($"[audit] [odds] {name}: predicted {new SimChance(likelihood, likelihood, Seen: true).Text()}, {(happened ? "happened" : "didn't")} (gave {actual})");
        DrawnOdds.Add(new SimChance(likelihood, likelihood, Seen: true), happened);
        if (!DrawnOdds.Drifted || _drawnDriftReported) return;
        _drawnDriftReported = true;
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("odds", $"Drawn-card odds: what happened is far from the chances shown ({DrawnOdds.Text()})",
            new[] { "drawn-odds" }, $"Over this session, the chances on Escape Plan, Pillage and Scrape tabs don't match what their draws gave: {DrawnOdds.Text()}. " +
            "Each is logged as [audit] [odds] in the game log.", new Dictionary<string, string>(), new Dictionary<string, string> { ["check"] = "odds" });
    }

    /// <summary>
    /// The play auto-played a card of yours the simulation doesn't follow: any but the one you chose and the ones it follows (FollowedAutoPlay), where its
    /// prediction wasn't made again held to the cards the game auto-played (decision #738: Window.AutoPlaysHeld).
    /// </summary>
    private static bool UnpredictedAutoPlay(Window window, List<CombatHistoryEntry> entries, Player me)
        => !window.AutoPlaysHeld && UnfollowedAutoPlay(window.Prediction, window.Card, window.Chosen, entries, me);

    /// <summary>
    /// The play auto-played a card the simulation doesn't follow (any owner's: a teammate's too), but for yours where its prediction was held to them
    /// (decision #738): what the lethal, preview and after-play checks can't hold the play to.
    /// </summary>
    private static bool AutoPlayedUnheld(Window window, List<CombatHistoryEntry> entries) =>
        entries.OfType<CardPlayStartedEntry>().Any(started => started.CardPlay.IsAutoPlay && !ReferenceEquals(started.CardPlay.Card, window.Chosen)
            && !(window.AutoPlaysHeld && started.CardPlay.Card.Owner == window.Card.Owner)
            && !FollowedAutoPlay(window.Prediction, window.Card, entries, window.Card.Owner, started.CardPlay.Card));

    /// <summary>
    /// A card of yours the play auto-played that its prediction (made before it) doesn't follow: any but <paramref name="chosen"/> (a hand choice's pick) and
    /// the ones it follows (FollowedAutoPlay).
    /// </summary>
    private static bool UnfollowedAutoPlay(Combat.CardPrediction? prediction, CardModel played, CardModel? chosen, List<CombatHistoryEntry> entries, Player me)
        => entries.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && cardPlayStartedEntry.CardPlay.Card.Owner == me && !ReferenceEquals(cardPlayStartedEntry.CardPlay.Card, chosen)
            && !FollowedAutoPlay(prediction, played, entries, me, cardPlayStartedEntry.CardPlay.Card));

    /// <summary>
    /// An auto-play the simulator plays too, when nothing in the play's simulation went unmodelled: a Strike Hellraiser played as the play drew it
    /// (decision #121), and a Sly card a discard of your whole hand took (decision #579: Calculated Gamble, Storm of Steel).
    /// </summary>
    private static bool FollowedAutoPlay(Combat.CardPrediction? prediction, CardModel played, List<CombatHistoryEntry> entries, Player me, CardModel card)
        => HellraiserDrew(prediction, entries, me, card) || SlyDiscardedWithoutPick(prediction, played, entries, card);

    /// <summary>A card the play's discard of your whole hand took that played itself (Sly), with a simulation that modelled everything (decision #579).</summary>
    private static bool SlyDiscardedWithoutPick(Combat.CardPrediction? prediction, CardModel played, List<CombatHistoryEntry> entries, CardModel card)
        => prediction is { Unmodelled.Count: 0 } && Procs.Programs.CardEffects.Discards(played.GetType()).Any(discard => discard.Way == Procs.Programs.CardEffects.TakeWay.Each)
           && entries.OfType<CardDiscardedEntry>().Any(cardDiscardedEntry => ReferenceEquals(cardDiscardedEntry.Card, card));

    /// <summary>
    /// Why an auto-play's effects aren't checked: when every card auto-played (other than the pick you chose) is one you picked for the
    /// play to discard (a Sly card playing itself), it's what your pick caused. A pick is a card, never a particular one (decision #92):
    /// what only that card does isn't predicted, so it's excused like a roll and counted under its own reason. Otherwise why the play couldn't be held to
    /// the cards it auto-played (Window.AutoPlaysUnread, decision #738), else <paramref name="otherwise"/>.
    /// </summary>
    private static SkipReason AutoPlayReason(Window window, List<CombatHistoryEntry> entries, SkipReason otherwise)
    {
        otherwise = window.AutoPlaysUnread ?? otherwise;
        if (!Procs.Programs.CardEffects.DiscardsOnlyPicks(window.Card.GetType())) return otherwise;
        var discarded = entries.OfType<CardDiscardedEntry>().Select(cardDiscardedEntry => cardDiscardedEntry.Card).ToHashSet(ReferenceEqualityComparer.Instance);
        var autoPlayed = entries.OfType<CardPlayStartedEntry>()
            .Where(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && !ReferenceEquals(cardPlayStartedEntry.CardPlay.Card, window.Chosen)).ToList();
        return autoPlayed.Count > 0 && autoPlayed.All(cardPlayStartedEntry => discarded.Contains(cardPlayStartedEntry.CardPlay.Card)) ? SkipReason.PickPlayedItself : otherwise;
    }

    /// <summary>
    /// Why a check stops where a branch wasn't followed (decision #92): a count you choose inside the play (SimEngine.ChosenCountFromHand: Purity's
    /// exhausts) is your pick, with nothing past it to check (decision #578, the owner's call), and so is whether you take the one card a pick
    /// offers you may skip (SimEngine.SkippedPickUnknown, SkippedPickActedOn: Discovery, Colorless Potion; decision #581, the owner's call);
    /// anything else isn't modelled, its reason after it.
    /// </summary>
    internal static SkipReason Unmodelled(string reason) => reason switch
    {
        SimEngine.ChosenCountFromHand => SkipReason.PickHowManyFromHand,
        SimEngine.ChosenCountIntoHand => SkipReason.PickHowManyIntoHand,
        SimEngine.SkippedPickUnknown => SkipReason.PickWhetherToTakeHandSize,
        SimEngine.SkippedPickActedOn => SkipReason.PickWhetherToTakeActedOn,
        // A play held to its auto-plays (decision #738) whose card the game played none of its branches plays.
        SimEngine.AutoPlayNotFollowed => SkipReason.AutoPlayNotFollowed,
        _ => SkipReason.NotModelled.With(reason),
    };

    /// <summary>
    /// Why a check over a play's outcomes stops where some branch wasn't followed: your pick when every reason is a count you choose
    /// (<see cref="Unmodelled"/>), else <paramref name="otherwise"/>.
    /// </summary>
    internal static SkipReason UnmodelledOr(IReadOnlyList<string> reasons, SkipReason otherwise)
        => reasons.Count > 0 && reasons.All(reason => Unmodelled(reason).Group == SkipGroup.Expected) ? Unmodelled(reasons[0]) : otherwise;

    /// <summary>
    /// An attack was played in the play: the card, or a card it auto-played (Hidden Daggers discarding a Sly Ricochet you picked, which plays
    /// itself and spends your Vigor), so a power an attack spends (SpentByAttack) may go.
    /// </summary>
    internal static bool AnAttackPlayed(CardModel card, IEnumerable<CardModel> autoPlayed)
        => card.Type == CardType.Attack || autoPlayed.Any(played => played.Type == CardType.Attack);

    /// <summary>A Strike drawn in the play while you have Hellraiser, with a simulation that modelled everything (decision #121).</summary>
    private static bool HellraiserDrew(Combat.CardPrediction? prediction, List<CombatHistoryEntry> entries, Player me, CardModel card)
        => prediction is { Unmodelled.Count: 0 } && me.Creature.HasPower<HellraiserPower>() && card.Tags.Contains(CardTag.Strike)
           && entries.OfType<CardDrawnEntry>().Any(cardDrawnEntry => ReferenceEquals(cardDrawnEntry.Card, card));

    private static readonly string[] DeathHooks = { "AfterDeath", "BeforeDeath" };

    /// <summary>The hooks a card's play runs that a power can take itself off in (its attack, the card played, a death in it).</summary>
    private static readonly string[] PlayHooks = { "AfterAttack", "AfterCardPlayed", "AfterDeath" };

    /// <summary>
    /// A power the simulator leaves out by review (its ledger entry is an `ignore:`: decision #815) whose own code takes it off (PowerCmd.Remove) in a hook a play
    /// runs: Show Off comes off you as the attack of the card that shot its arrow ends without a kill. Its going in a play is its own rule, not unexplained.
    /// </summary>
    internal static bool RemovesItselfUnmodelled(string type) =>
        CoverageLedger.ReviewedEntries.TryGetValue(type, out var verdict) && verdict.StartsWith("ignore:", StringComparison.Ordinal)
        && PowerTypeNamed(type) is { } powerType
        && CodeIndex.Does(powerType, new[] { "PowerCmd.Remove" }, Array.Empty<string>()) && CodeIndex.Does(powerType, Array.Empty<string>(), PlayHooks);

    private static bool DiedInPlay(List<CombatHistoryEntry> entries) => entries.OfType<DamageReceivedEntry>().Any(damage => damage.Result.WasTargetKilled);

    /// <summary>
    /// A death in the play: one the history shows, or the play won the fight, which takes a death the history can't show (the game logs nothing from
    /// the killing hit on: CreatureCmd.Damage's entry in the fight's log is the one part it guards, decision #469). High Five on the last enemy, which had cast Hex: Hex and its afflictions came off with nothing logged.
    /// </summary>
    private static bool DiedInPlay(Window window, List<CombatHistoryEntry> entries) => window.FightEnded || DiedInPlay(entries);

    /// <summary>A creature killed in the play had a power (before it) whose death hook applies powers (Possess Strength).</summary>
    private static bool DeathGivesPowers(Window window, List<CombatHistoryEntry> entries)
    {
        if (window.PowersBefore == null) return false;
        var killed = entries.OfType<DamageReceivedEntry>().Where(damage => damage.Result.WasTargetKilled).Select(damage => damage.Result.Receiver).ToHashSet();
        return killed.Count > 0 && window.PowersBefore.Keys.Any(key => killed.Contains(key.Item1) && PowerTypeNamed(key.Item2) is { } type
            && CodeIndex.Does(type, Array.Empty<string>(), DeathHooks) && CodeIndex.Does(type, new[] { "PowerCmd.Apply*" }, Array.Empty<string>()));
    }

    /// <summary>The game's power class with this name (powers are recorded by name before the play).</summary>
    private static Type? PowerTypeNamed(string name) => typeof(ArtifactPower).Assembly.GetType(typeof(ArtifactPower).Namespace + "." + name);
}
