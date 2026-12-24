using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Cards;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Models.Powers;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: A play's tabs against what the game did: procs, block, damage, draws and the rest of what the card itself does.</summary>
public sealed partial class ProcAudit
{
    /// <summary>The simulated play of the card at the target it was played at (SimInputs.AimFor); null without one.</summary>
    private static SimPlay? SimulatedPlay(Window window) =>
        window.Prediction?.Sim is { } sim && sim.AimFor(window.Target) is { } aim && sim.PlayByTarget.TryGetValue(aim, out var play) ? play : null;

    /// <summary>
    /// The classes of the cards the sources' models make (decision #602: ReadModel.CardsMadeIntoDraw, SimModel.CardsMadeIntoHand), so a made card's
    /// class says it's theirs; null when a source's model names none.
    /// </summary>
    internal static IReadOnlySet<string>? MadeClasses(IEnumerable<string> sources)
    {
        var classes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            if (SimModels.Get(source) is not { } model) return null;
            var makes = model is ReadModel read ? read.CardsMadeIntoDraw.Concat(model.CardsMadeIntoHand).ToList() : model.CardsMadeIntoHand.ToList();
            if (makes.Count == 0) return null;
            classes.UnionWith(makes);
        }
        return classes;
    }

    /// <summary>
    /// The cards of these classes (any, with none) made for you outside any other card's play in the window (decision #602): a card made between another card's
    /// CardPlayStartedEntry and its CardPlayFinishedEntry (an auto-play inside the play: Lost Lute's top card, Imitation Learning's clone) is
    /// that play's, which no tab of the played card counts.
    /// </summary>
    private static int MadeOutsideOtherPlays(IEnumerable<CombatHistoryEntry> entries, CardModel played, Player me, IReadOnlySet<string>? classes)
    {
        var count = 0;
        var otherPlays = new List<CardModel>();
        foreach (var entry in entries)
        {
            if (entry is CardPlayStartedEntry started && !ReferenceEquals(started.CardPlay.Card, played)) otherPlays.Add(started.CardPlay.Card);
            else if (entry is CardPlayFinishedEntry finished) otherPlays.Remove(finished.CardPlay.Card);
            else if (otherPlays.Count == 0 && entry is CardGeneratedEntry made && (made.Creator == me || made.Card.Owner == me)
                     && classes?.Contains(made.Card.GetType().Name) != false) count++;
        }
        return count;
    }

    /// <summary>The summons in a simulated play's actions, those under a condition too (the most it can make).</summary>
    private static int SummonsIn(IEnumerable<SimAction> actions) => SummonActions(actions).Count();

    /// <summary>
    /// The most summons a simulated play's actions make for any one player (Legion of Bone summons each living player once: the audit counts the
    /// game's summons the same way, per player; a dev review, "expected 2 summons, saw 1" in a two-player fight).
    /// </summary>
    private static int SummonsEachIn(IEnumerable<SimAction> actions) =>
        SummonActions(actions).GroupBy(summon => summon.Player).Select(byPlayer => byPlayer.Count()).DefaultIfEmpty(0).Max();

    private static IEnumerable<SummonAction> SummonActions(IEnumerable<SimAction> actions) => actions.SelectMany(action => action switch
    {
        SummonAction summon => new[] { summon },
        WhenAction conditioned => SummonActions(conditioned.Then),
        _ => Enumerable.Empty<SummonAction>(),
    });

    /// <summary>
    /// Whether a source's tab says it happens at the target the play was played at (issue #547: Celestial Might aimed at The Obscura won the fight and
    /// kept its Vigor; its tab was for the Parafright). A tab every aim gives, or none: the tab itself. An aimed one: how many times the play's
    /// simulation at that target set the source off (<paramref name="atTarget"/>, the least and the most over its outcomes); null where there's no
    /// complete simulation there, or only some of its outcomes set it off (a roll decided it).
    /// </summary>
    internal static bool? TabbedAt(TabSpec? tab, (int Least, int Most)? atTarget) => (tab, atTarget) switch
    {
        (null, _) => false,
        ({ Aimed: false }, _) => true,
        (_, { Least: > 0 }) => true,
        (_, { Most: 0 }) => false,
        _ => null,
    };

    private static List<string> Compare(Window window, Player me, List<CombatHistoryEntry> entries, List<AbstractModel> flashed, out ModelLines model)
    {
        var issues = new List<string>();
        var modelLines = new ModelLines();
        model = modelLines;
        // Random outcomes (several enemies): only effects the history shows a random hit caused are
        // excused. Random hits = damage to enemies with no card source (procs, orbs) or from this card
        // when it targets a random enemy.
        var random = window.Prediction?.RandomOutcome == true;
        var randomHits = !random
            ? new List<DamageReceivedEntry>()
            : entries.OfType<DamageReceivedEntry>()
                .Where(damage => damage.Result.Receiver.IsEnemy
                            && (damage.CardSource == null || (window.Card.TargetType == TargetType.RandomEnemy && ReferenceEquals(damage.CardSource, window.Card))))
                .ToList();
        var randomKill = randomHits.Any(damage => damage.Result.WasTargetKilled);
        bool RandomlyHit(Creature creature) => randomHits.Any(damage => damage.Result.Receiver == creature);
        var sourceOf = new Dictionary<string, TabSpec>();
        foreach (var tab in window.Predicted)
        {
            // A source's tab by its class, a crossed tab's own key too (Red Skull's crossed tab, "proc:RedSkull:crossed": decision #432).
            if (tab.Key.IndexOf(':') > 0) sourceOf[CardTabs.SourceClassOf(tab.Key)] = tab;
        }

        // ---- sources that fired with no tab (missing rules)
        foreach (var otherModel in flashed.Distinct())
        {
            if (sourceOf.ContainsKey(otherModel.GetType().Name) || Modifier(otherModel.GetType()) || TeammateOnly.Contains(otherModel.GetType().Name)) continue;
            // Its code flashes on a condition the reader doesn't read (an unknown flash the play reached): whether it should have can't be told.
            if (window.Prediction?.FlashUnknown.Contains(otherModel.GetType().Name) == true)
            {
                modelLines.Skip("no tab", SkipReason.FlashConditionUnread, otherModel.GetType().Name);
                continue;
            }
            // A power or relic that only changes numbers (Fasten's block on Defends): the play's block, damage and HP checks cover it.
            // One with its own tab (The Boot raising a small hit) is still checked for it.
            if (CodeIndex.OnlyModifies(otherModel.GetType()) && SimModels.Get(otherModel.GetType().Name)?.Tab == null) continue;
            if (LaterPlayOnly.Contains(otherModel.GetType().Name))
            {
                modelLines.Add($"{otherModel.GetType().Name} fired (it changes a card for a later play: no tab by design)");
                continue;
            }
            // A double-play source (Throwing Axe flashes in AfterModifyingCardPlayCount) when the card did play more
            // than once: its tag is Keyword Tags' (the game's own play-count query), not a proc rule.
            if (CodeIndex.Does(otherModel.GetType(), Array.Empty<string>(), new[] { "ModifyCardPlayCount" })
                && entries.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.Card == window.Card && cardPlayStartedEntry.CardPlay.PlayCount > 1)) continue;
            // A random-target hit or kill (several enemies) can set off enemy powers and kill relics
            // we can't predict: noted, not reported.
            var causedByRandom = otherModel switch
            {
                PowerModel { Owner.IsEnemy: true } power => RandomlyHit(power.Owner) || randomKill,
                // HP lost to an enemy's Thorns that a random hit set off.
                _ => HpLossReactive(otherModel.GetType()) && entries.OfType<DamageReceivedEntry>()
                        .Any(damage => damage.Result.Receiver == me.Creature && damage.Dealer is { IsEnemy: true } dealer && RandomlyHit(dealer))
                    || KillReactive(otherModel.GetType()) && randomKill,
            };
            if (causedByRandom)
            {
                // Random targets are branches (decision #95): excused when some outcome of the simulation set it off; reported when none did.
                var had = SimHadIt(window, otherModel);
                if (had == true)
                {
                    modelLines.Add($"{otherModel.GetType().Name} fired after a random hit or kill (some outcomes set it off: a roll decided it)");
                    continue;
                }
                if (had == null)
                {
                    modelLines.Skip("no tab", SkipReason.FiredAfterRandomHit, otherModel.GetType().Name);
                    continue;
                }
                issues.Add($"no tab: {otherModel.GetType().Name} fired (after a random hit or kill, but no outcome of the simulation set it off)");
                continue;
            }
            // A simulator tab shows only when the play changes the outcome; what your end of turn sets off anyway
            // (a Lightning orb's hit stunning a Shriek enemy) gets no tab, though this play set it off first.
            var baseline = otherModel is PowerModel { Owner.IsEnemy: true } otherPower ? BaselineHasIt(window, otherPower.GetType().Name, otherPower.Owner) : false;
            if (baseline == null)
            {
                modelLines.Skip("no tab", SkipReason.SimulationPending, otherModel.GetType().Name);
                continue;
            }
            if (baseline == true)
            {
                modelLines.Add($"{otherModel.GetType().Name} fired on this play, but your end of turn sets it off anyway (no tab by design)");
                continue;
            }
            // A source that flashes as it stops a draw (No Draw's ShouldDraw: its tab since decision #710) has its tab where every outcome of some aim
            // stops one; fired with none, the play stopped one only in some outcomes at the target played at (SimEngine.DrawPrevented logs it there):
            // a roll decided it (decision #95). Every outcome there stopping one with no tab is reported. Each flash is held to the outcome of the part of
            // the play it came in (decision #721): a hand choice's pick to its own simulation, the card's play before it to the card's.
            if (SimModels.Get(otherModel.GetType().Name) is { Tab: not null } drawStopper && drawStopper.Overrides(nameof(SimModel.ShouldDraw))
                && window.Prediction is { } stopPrediction
                && StoppedADrawByARoll(
                    window.Flashes.Where(flash => flash.Model.GetType() == otherModel.GetType()).Select(flash => flash.At).ToList(),
                    stopPrediction.Before != null ? window.ChosenFrom : null,
                    stopPrediction.OwnLogged(otherModel.GetType().Name, window.Target),
                    stopPrediction.Before?.Logged(otherModel.GetType().Name, target: null)))
            {
                modelLines.Add($"{otherModel.GetType().Name} stopped a draw in some outcomes of the play (a roll decided it: its tab needs every outcome)");
                continue;
            }
            // Cards the play auto-plays at random (The Fool: random cards from your hand) set off what their own
            // plays would: which cards is a roll.
            if (UnpredictedAutoPlay(window, entries, me))
            {
                modelLines.Skip("no tab", AutoPlayReason(window, entries, SkipReason.FiredDuringRandomAutoPlays), otherModel.GetType().Name);
                continue;
            }
            // Its prediction held to the cards the game auto-played (decision #738): which cards is no longer a roll, but a roll inside their plays (a random
            // target, a draw) can still set it off in only some of the outcomes left. Excused where some did; reported where none did.
            if (window.AutoPlaysHeld)
            {
                switch (FiredWithAutoPlaysHeld(SimHadIt(window, otherModel)))
                {
                    case HeldFiring.Reported:
                        issues.Add($"no tab: {otherModel.GetType().Name} fired (during the cards the play auto-played, but no outcome of the simulation held to them set it off)");
                        break;
                    case HeldFiring.RollDecided:
                        modelLines.Add($"{otherModel.GetType().Name} fired during the cards the play auto-played (some outcomes held to them set it off: a roll inside their plays decided it)");
                        break;
                    default:
                        modelLines.Skip("no tab", SkipReason.FiredDuringRandomAutoPlays, otherModel.GetType().Name);
                        break;
                }
                continue;
            }
            if (DrawReactive(otherModel.GetType()) && entries.OfType<CardDrawnEntry>().Any(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me))
            {
                // Draws are branches (decisions #90, #95): excused when some outcome of the simulation set it off; reported when none did.
                var had = SimHadIt(window, otherModel);
                if (had == false)
                {
                    issues.Add($"no tab: {otherModel.GetType().Name} fired (on a drawn card, but no outcome of the simulation set it off)");
                    continue;
                }
                if (had == true) modelLines.Add($"{otherModel.GetType().Name} fired on a drawn card (some outcomes set it off: the draw decided it)");
                else modelLines.Skip("no tab", SkipReason.FiredOnDrawnCard, otherModel.GetType().Name);
                sourceOf[otherModel.GetType().Name] = new TabSpec("proc:" + otherModel.GetType().Name, Icon: null);
                continue;
            }
            // The play ended the fight: a proc with a rule fires with nothing left to hit (Violent Chord after the
            // killing blow), so its rule rightly showed no tab.
            if (window.FightEnded && SpireQoL.Menu.SettingsCatalog.Sources.Any(sourceEntry => sourceEntry.Type == otherModel.GetType().Name && sourceEntry.Tag != null))
            {
                modelLines.Add($"{otherModel.GetType().Name} fired as the play ended the fight (nothing left for it to act on)");
                continue;
            }
            // A draw source that fired with nothing to draw (both piles empty, or a full hand: Vicious flashes before its draw finds
            // nothing): nothing happened, so its tab rightly showed nothing (a tab says something happens when you play the card).
            if (SimModels.Get(otherModel.GetType().Name)?.Tab == TabKind.Draw
                && !entries.OfType<CardDrawnEntry>().Any(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me))
            {
                modelLines.Add($"{otherModel.GetType().Name} fired with nothing to draw (empty piles or a full hand): nothing happened");
                continue;
            }
            // A damage source that fired with no enemy to hit (the last one dead and kept in the fight, waiting to come back: Letter Opener and Lost Wisp
            // with the Test Subject dead), where its simulation flashed it too: nothing happened, so its tab rightly showed nothing (decision #640).
            if (FiredWithNothingToHit(SimModels.Get(otherModel.GetType().Name)?.Tab,
                    damageLanded: entries.OfType<DamageReceivedEntry>().Any(damage => damage.CardSource == null && damage.Result.Receiver.IsEnemy),
                    simulationFlashed: SimHadIt(window, otherModel)))
            {
                modelLines.Add($"{otherModel.GetType().Name} fired with no enemy to hit, as its simulation did: nothing happened");
                continue;
            }
            // A relic reviewed as having no tab (RelicTracking: "none: ...", written from its code: Biiig Hug's Soot on each shuffle): its firing is
            // no missing tab; what it does is held by the play's other checks (the state after it, cards made).
            if (otherModel is RelicModel && RelicTracking.Reasons.TryGetValue(otherModel.GetType().Name, out var reviewed) && reviewed.StartsWith("none:", StringComparison.Ordinal))
            {
                modelLines.Add($"{otherModel.GetType().Name} fired (no tab by review: {reviewed})");
                continue;
            }
            issues.Add($"no tab: {otherModel.GetType().Name} fired");
        }

        // ---- relic tabs whose relic didn't fire (crossed ones mean "this breaks it": no flash)
        foreach (var (name, otherTab) in sourceOf)
        {
            if (!otherTab.Key.StartsWith("proc:", StringComparison.Ordinal)) continue;
            // A payout decided where it's paid (decision #239: Parrying Shield, Orichalcum, Cloak Clasp...): its tab is about how your turn ends, after
            // the play, which the play can't show; the forecast check holds what it pays as the turn ends. Counted, not passed.
            if (SimModels.Get(name) is ReadModel { PaysWhereItsDecided: true })
            {
                // A play that ended the fight: no turn's end came, and its tab is only where some outcome of the play didn't win (decision #487: a roll's).
                modelLines.Skip(otherTab.Crossed ? "given up" : "didn't fire", window.FightEnded
                    ? SkipReason.FightEndedPayout
                    : SkipReason.PayoutAtTurnEnd, name);
                continue;
            }
            if (otherTab.Crossed) continue;
            // A play that ended the fight is held to it too (decisions #301, #469): the simulator follows the fight's end as the game does, so a
            // relic that would act after the killing hit (Bone Flute after Osty's attack) has no tab there.
            // An aimed tab (The Boot: only at a target whose block leaves a small hit) is held to the target played at: a flash where
            // every outcome there sets it off, none where no outcome does.
            if (otherTab.Aimed)
            {
                if (CheckedAim(window) is not { } aim || window.Prediction?.FiresEveryByAim?.TryGetValue(aim, out var everyHere) != true
                    || window.Prediction.FiresAnyByAim?.TryGetValue(aim, out var anyHere) != true)
                {
                    modelLines.Skip("didn't fire", SkipReason.AimedTabIncomplete, name);
                    continue;
                }
                var flashedHere = flashed.Any(otherModel => otherModel.GetType().Name == name);
                if (everyHere!.Any(type => type.Name == name))
                {
                    if (!flashedHere) issues.Add($"didn't fire: {name} (at the target played at)");
                }
                else if (!anyHere!.Any(type => type.Name == name) && flashedHere)
                    issues.Add($"no tab: {name} fired (its tab aims at other targets)");
                continue;
            }
            // A model whose code upgrades the played card (Razor Tooth: RazorTooth.AfterCardPlayed, no Flash call) is checked by its
            // effect instead (CardCmd.Upgrade does nothing once the fight is ending), read from its code (SimModel.UpgradesCardInPlay).
            if (SimModels.Get(name) is { UpgradesCardInPlay: true })
            {
                if (window.UpgradeBefore < 0 || window.FightEnded) continue;
                if (window.Card.CurrentUpgradeLevel <= window.UpgradeBefore) issues.Add($"didn't fire: {name} (the card wasn't upgraded)");
                continue;
            }
            var players = me.Creature.CombatState?.Players ?? (IReadOnlyList<Player>)new[] { me };
            var relic = players.SelectMany(player => player.Relics).FirstOrDefault(relicModel => relicModel.GetType().Name == name);
            // A relic whose code never flashes (Mummified Hand, Self-Forming Clay: no Flash call) can't be held to a flash; what it
            // does is checked by what the game shows instead (the card cost, the powers, the block, the cards).
            if (relic != null && !CodeIndex.FlashesOutsideAmountHooks(relic.GetType()))
            {
                modelLines.Add($"{name} never flashes (its code has no Flash call): checked by what it does, not by a flash");
                continue;
            }
            if (relic != null && !flashed.Any(otherModel => otherModel.GetType().Name == name))
                issues.Add($"didn't fire: {name}");
        }

        // ---- Tabbed sources every outcome of the play sets off (decision #95): powers included, crossed or not, when their code
        // flashes. Relics are checked above (their plain tabs); a source that changes nothing visible doesn't flash.
        if (CheckedAim(window) is { } everyAim && window.Prediction?.FiresEveryByAim?.TryGetValue(everyAim, out var every) == true)
        {
            foreach (var type in every!)
            {
                // Powers, and relics whose crossed tab (on you: a relic is yours) a model fires when it acts and flashes; plain relic tabs are
                // checked above, and a bonus given up is judged on the turn's outcome, after the play (decisions #483, #512).
                // A bonus relic's crossed tab its code flashes for as it gives the bonus up (Red Skull taking its Strength back: decision #432) too.
                var flashingRelic = typeof(RelicModel).IsAssignableFrom(type) && SimModels.Get(type.Name) is { } relicModel
                                    && (relicModel.HarmfulFor(Who.You) || sourceOf.TryGetValue(type.Name, out var crossedTab) && crossedTab.Crossed);
                if (!(typeof(PowerModel).IsAssignableFrom(type) || flashingRelic) || LaterPlayOnly.Contains(type.Name)) continue;
                if (!CodeIndex.FlashesOutsideAmountHooks(type)) continue;
                if (flashed.Any(otherModel => otherModel.GetType() == type)) continue;
                issues.Add($"didn't fire: {type.Name} (every outcome of this play sets it off)");
            }
        }
        // ---- Tabbed sources every outcome sets off, but in some only after the play (decision #570: Shriek's stun at the enemy's own poison tick,
        // its turn's start): what comes after the play isn't in its window. The forecast check holds the enemy turn the stun changes.
        if (CheckedAim(window) is { } afterAim && window.Prediction?.AfterThePlayByAim?.TryGetValue(afterAim, out var afterThePlay) == true)
            foreach (var type in afterThePlay!)
                if (!flashed.Any(otherModel => otherModel.GetType() == type))
                    modelLines.Skip("didn't fire", SkipReason.SetOffAfterThePlay, type.Name);

        // ---- Powers a play spends without flashing, so their tabs are checked against the amount: Stretch (block cards,
        // StretchPower.AfterCardPlayed), Vigor and Gigantification (attacks, AfterAttack). Cards the play auto-played (Lost
        // Lute) can spend them too; a card that gives you the same power itself can leave it where it was.
        if (window.PowersBefore != null && window.PowersAfter != null
            && !entries.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay))
        {
            var ownTypes = OwnPowerTypes(window.Card).Select(type => type.Name).ToHashSet();
            foreach (var spent in new[] { nameof(StretchPower), nameof(VigorPower), nameof(GigantificationPower) })
            {
                if (!window.PowersBefore.TryGetValue((me.Creature, spent), out var before) || before <= 0) continue;
                if (spent != nameof(StretchPower) && ownTypes.Contains(spent)) continue;
                var after = window.PowersAfter.TryGetValue((me.Creature, spent), out var spentAfter) ? spentAfter : 0;
                // Its tab at the target played at: an aimed one (a play that wins the fight at one enemy spends no Vigor) says nothing of the others.
                var atTarget = CheckedAim(window) != null ? window.Prediction?.Logged(spent, window.Target) : null;
                var tabbed = TabbedAt(sourceOf.GetValueOrDefault(spent), atTarget);
                if (tabbed == null)
                {
                    if (atTarget == null) modelLines.Skip("didn't fire", SkipReason.AimedTabIncomplete, spent);
                    continue;
                }
                // Spent: the history shows it going down, even when the card gives it back (Cho Ki re-applies the
                // Stretch it had, so the amount ends where it started).
                var wasSpent = after < before || entries.OfType<PowerReceivedEntry>()
                    .Any(powerReceivedEntry => powerReceivedEntry.Actor == me.Creature && powerReceivedEntry.Power.GetType().Name == spent && powerReceivedEntry.Amount < 0);
                if (tabbed == true && !wasSpent) issues.Add($"didn't fire: {spent} (still {after})");
                if (tabbed == false && wasSpent) issues.Add($"no tab: {spent} spent ({before}→{after})");
            }
            // Free card powers: a "free:" tab (plain or crossed) exactly when the play takes a charge.
            foreach (var spent in SpireQoL.Procs.FreeCards.Powers)
            {
                if (!window.PowersBefore.TryGetValue((me.Creature, spent), out var before) || before <= 0) continue;
                var after = window.PowersAfter.TryGetValue((me.Creature, spent), out var spentAfter) ? spentAfter : 0;
                var tabbed = window.Predicted.Any(tab => tab.Key == SpireQoL.Procs.FreeCards.Prefix + spent);
                // Spent: the history shows a charge going, even when the card gives one back (Unrelenting spends Free Attack and
                // applies it again, so the amount ends where it started).
                var wasSpent = after < before || entries.OfType<PowerReceivedEntry>()
                    .Any(powerReceivedEntry => powerReceivedEntry.Actor == me.Creature && powerReceivedEntry.Power.GetType().Name == spent && powerReceivedEntry.Amount < 0);
                if (tabbed && !wasSpent) issues.Add($"didn't fire: {spent} (still {after})");
                if (!tabbed && wasSpent && !ownTypes.Contains(spent)) issues.Add($"no tab: {spent} spent ({before}→{after})");
            }
        }

        // ---- block from procs (exact)
        var procBlock = entries.OfType<BlockGainedEntry>()
            .Where(blockGainedEntry => blockGainedEntry.Actor == me.Creature && blockGainedEntry.CardPlay == null)
            .Sum(blockGainedEntry => blockGainedEntry.Amount);
        // Frost evokes: the simulator's block for the target played at (every orb the play evokes, the ones it channels too: its log). A card
        // whose code channels or evokes orbs with no finished simulation there can't be held to it: not checked, counted.
        var frostBlock = 0;
        var frostSpread = 0; // more Frost block some outcomes give (a random evoke deciding which orb goes)
        var evokes = Procs.Programs.CardEffects.TouchesOrbs(window.Card.GetType());
        var orbsUnread = evokes && window.Prediction?.OutcomeAt(window.Target) == null;
        if (window.Prediction?.LoggedAmount(SimKeys.OrbEvokeBlock, window.Target) is { } frost)
        {
            frostBlock = frost.Least;
            frostSpread = frost.Most - frost.Least;
        }
        var predictedBlock = window.Predicted.Where(tab => tab.Kind == TabAmount.Block).Sum(tab => tab.Amount) + frostBlock;
        // The play ended the fight: the history stops at the killing hit, so less than predicted is expected.
        void Shortfall(string what, string predicted, int actual) =>
            modelLines.Skip(what, SkipReason.FightEndedKillingHitUnlogged, $"predicted {predicted}, actual {actual}");
        if (orbsUnread && procBlock != predictedBlock) modelLines.Skip("block", SkipReason.OrbsNoOutcome, $"predicted {predictedBlock}, actual {procBlock}");
        else if (procBlock < predictedBlock && window.FightEnded) Shortfall("block", predictedBlock.ToString(), procBlock);
        else if (frostSpread > 0 && procBlock >= predictedBlock && procBlock <= predictedBlock + frostSpread)
            modelLines.Add($"block {procBlock}: Frost evokes give {frostBlock} to {frostBlock + frostSpread} by outcome");
        // Cards auto-played at random (Lost Lute, The Fool) set off block procs of their own (Song Path on a Cho it played).
        else if (procBlock > predictedBlock && UnpredictedAutoPlay(window, entries, me)) modelLines.Skip("block", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays), $"predicted {predictedBlock}, actual {procBlock}");
        else if (procBlock != predictedBlock) issues.Add($"block: predicted {predictedBlock}, actual {procBlock}");

        // ---- damage from procs (no card source), against each tab's range
        var procDamage = entries.OfType<DamageReceivedEntry>().Where(damage => damage.CardSource == null).ToList();
        // A card that sets off poison (Outbreak: PoisonPower.Trigger) deals it with no card and no dealer: the card's own effect,
        // checked by the enemies' HP after the play (the simulator), not a proc.
        if (Procs.Programs.CardEffects.TriggersPoison(window.Card.GetType()))
            procDamage = procDamage.Where(damage => !(damage.Dealer == null && damage.Result.Receiver.IsEnemy)).ToList();
        int Dealt(DamageReceivedEntry damage) => damage.Result.TotalDamage + damage.Result.OverkillDamage;
        // A winning play's hits the game didn't log, from the killing hit on (decision #742): read as each was told to Hook.AfterDamageGiven, the same way.
        var unloggedProcs = window.Unlogged.Where(hit => hit.CardSource == null
            && !(Procs.Programs.CardEffects.TriggersPoison(window.Card.GetType()) && hit.Dealer == null && hit.Receiver.IsEnemy)).ToList();
        var toEnemies = procDamage.Where(damage => damage.Result.Receiver.IsEnemy).Sum(Dealt) + unloggedProcs.Where(hit => hit.Receiver.IsEnemy).Sum(hit => hit.Dealt);
        var toMe = procDamage.Where(damage => damage.Result.Receiver == me.Creature).Sum(Dealt) + unloggedProcs.Where(hit => hit.Receiver == me.Creature).Sum(hit => hit.Dealt);
        // With them read, a winning play's damage is whole: a shortfall is held to the prediction like any play's.
        var damageUnlogged = window.FightEnded && !_unloggedHitsRead;
        var enemyTabs = window.Predicted.Where(tab => tab.Kind == TabAmount.Damage && !tab.Crossed).ToList();
        var meTabs = window.Predicted.Where(tab => tab.Kind == TabAmount.Damage && tab.Crossed).ToList();
        var (eMin, eMax) = (enemyTabs.Sum(tab => tab.AuditMin), enemyTabs.Sum(tab => tab.AuditMax));
        // Orbs the play evokes (Dualcast, channelling into full slots) deal unsourced damage too: what its simulation's evokes dealt (its log).
        if (window.Prediction?.LoggedAmount(SimKeys.OrbEvokeDamage, window.Target) is { } evoked)
        {
            eMin += evoked.Least;
            eMax += evoked.Most;
        }
        var (mMin, mMax) = (meTabs.Sum(tab => tab.AuditMin), meTabs.Sum(tab => tab.AuditMax));
        // A damage cap outside the game's damage math stopped some of it, seen by its flash: Hardened Shell (HardenedShellPower caps HP
        // lost per turn in ModifyHpLostBeforeOstyLate, which the damage hooks don't reach), Slippery (SlipperyPower.ModifyHpLostAfterOsty: at
        // most 1 HP a hit; Vantom).
        static bool Caps(AbstractModel otherModel) => otherModel is PowerModel { Owner.IsEnemy: true } && CodeIndex.Does(otherModel.GetType(), Array.Empty<string>(), CapHooks);
        var capped = flashed.Any(Caps);
        if (orbsUnread && (toEnemies < eMin || toEnemies > eMax)) modelLines.Skip("damage to enemies", SkipReason.OrbsNoOutcome, $"predicted {Range(eMin, eMax)}, actual {toEnemies}");
        else if (toEnemies < eMin && capped) modelLines.Add($"damage to enemies: predicted {Range(eMin, eMax)}, actual {toEnemies}, capped by {string.Join(", ", flashed.Where(Caps).Select(otherModel => otherModel.GetType().Name).Distinct())}");
        else if (toEnemies < eMin && damageUnlogged) Shortfall("damage to enemies", Range(eMin, eMax), toEnemies);
        else if (toEnemies > eMax && UnpredictedAutoPlay(window, entries, me)) modelLines.Skip("damage to enemies", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays), $"predicted {Range(eMin, eMax)}, actual {toEnemies}");
        else if (toEnemies < eMin || toEnemies > eMax) issues.Add($"damage to enemies: predicted {Range(eMin, eMax)}, actual {toEnemies}");
        if (toMe < mMin && damageUnlogged) Shortfall("damage to you", Range(mMin, mMax), toMe);
        else if (toMe < mMin || toMe > mMax) issues.Add($"damage to you: predicted {Range(mMin, mMax)}, actual {toMe}");

        // ---- budget: everything else the play caused
        var autoPlayed = UnpredictedAutoPlay(window, entries, me);
        if (autoPlayed) modelLines.Skip("budget", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays));
        var prediction = autoPlayed ? null : window.Prediction;
        bool Explained(Effect effect) => sourceOf.Keys.Any(key => EffectsOf(key).Contains(effect));
        // A branch not modelled stops where it met what it doesn't model (decision #406: how many cards Purity exhausts is your choice): what would follow
        // (Unceasing Top's draw once your hand is empty) is in none of its counts, so more than they say can't be held to the play: not checked, counted.
        var unmodelled = prediction?.UnmodelledAt(window.Target);
        // A random hit that killed an enemy is a branch of the simulation (decision #95), and the counts are the most of every branch, the ones where
        // it died among them (SimOutcome.PlayFiredAny, PlayPowersChanged): more than every branch made is no roll's, so it's held, not excused (decision #602).
        void Budget(Effect effect, string what, int actual, int own)
        {
            if (actual > own && !Explained(effect) && unmodelled != null) modelLines.Skip($"unexplained {what}", Unmodelled(unmodelled), $"{actual - own} more than the card's own {own}");
            else if (actual > own && !Explained(effect)) issues.Add($"unexplained: {actual - own} more {what} than the card's own {own}");
            // Fewer than the card's own: "up to" counts you choose (exhausts, discards, created cards), or a pile ran out. Draws and
            // channels, which aren't a choice, are reported above.
            else if (actual < own) modelLines.Add($"expected {own} {what}, saw {actual}");
        }
        var draws = entries.OfType<CardDrawnEntry>().Count(cardDrawnEntry => !cardDrawnEntry.FromHandDraw && cardDrawnEntry.Card.Owner == me);

        var exhausts = entries.OfType<CardExhaustedEntry>().Count(cardExhaustedEntry => cardExhaustedEntry.Card.Owner == me);
        var discards = entries.OfType<CardDiscardedEntry>().Count(cardDiscardedEntry => cardDiscardedEntry.Card.Owner == me);
        var generated = entries.OfType<CardGeneratedEntry>().Count(cardGeneratedEntry => cardGeneratedEntry.Creator == me || cardGeneratedEntry.Card.Owner == me);
        var orbs = entries.OfType<OrbChanneledEntry>().Count();
        // A card that summons every player (Legion of Bone) summons each up to its own count; any other card's summons all count as its own.
        var summoned = entries.OfType<SummonedEntry>().ToList();
        var eachPlayer = Procs.Programs.CardEffects.SummonsEachPlayer(window.Card.GetType());
        var summons = eachPlayer
            ? summoned.GroupBy(summonedEntry => summonedEntry.Actor).Select(byActor => byActor.Count()).DefaultIfEmpty(0).Max()
            : summoned.Count;
        // Tabs that count the cards they make (Personal Hive's Dazed, decision #161): the cards created beyond the card's own are
        // theirs, between the least and the most their branches made. When another source that creates cards fired too (an auto-play's:
        // Lost Lute's, Imitation Learning's clone), each made card's own source is read from the history (decision #602): the tabs are held
        // to the cards of the classes their models make, made outside another card's play.
        void MadeByTabs(int own)
        {
            var made = sourceOf.Where(entry => entry.Value.Kind == TabAmount.CardsMade).ToList();
            if (made.Count == 0) return;
            var otherMakers = sourceOf.Where(entry => entry.Value.Kind != TabAmount.CardsMade)
                .Where(entry => EffectsOf(entry.Key).Contains(Effect.Generate)).Select(entry => entry.Key).ToList();
            var created = generated;
            var whose = "";
            if (otherMakers.Count > 0)
            {
                // A tab counting made cards is read from a make into a pile, which names the card (MakeIntoDrawStep: HookReader's TabKind.CardsMade),
                // so its classes are known (ProcAuditRuleTests); without them, every card made outside another card's play.
                var classes = MadeClasses(made.Select(entry => entry.Key));
                created = MadeOutsideOtherPlays(entries, window.Card, me, classes);
                var ofClasses = classes == null ? "cards" : string.Join("/", classes.Order(StringComparer.Ordinal));
                whose = $" ({ofClasses} outside {string.Join(", ", otherMakers)}'s plays)";
            }
            var (least, most) = (made.Sum(entry => entry.Value.AuditMin), made.Sum(entry => entry.Value.AuditMax));
            var what = $"cards made: tabs {least}-{most} beyond the card's own {own}, created {created}{whose}";
            if (created > own + most || created < least)
            {
                // The play ended the fight: the game logs nothing from the killing hit on (Personal Hive's Dazed on the hit that kills it).
                if (created < least && window.FightEnded) Shortfall("cards made by tabs", $"{least}-{most}", created);
                else issues.Add(what);
            }
        }
        // What the card does is its simulation's (decision #194): every play of it, each on the board the one before it left (decision #189), and
        // what it sets off, at the target it was played at: its log's fewest and most over its outcomes (SimKeys.PlayEvent, PlayOrbChanneled).
        // With no finished outcome there, none of these can be held to it: not checked, counted.
        if (prediction != null)
        {
            if (prediction.Logged(SimKeys.PlayEvent(CardEvent.Drawn), window.Target) is { } predictedDraws
                && prediction.Logged(SimKeys.PlayEvent(CardEvent.Exhausted), window.Target) is { } predictedExhausts
                && prediction.Logged(SimKeys.PlayEvent(CardEvent.Discarded), window.Target) is { } predictedDiscards
                && prediction.Logged(SimKeys.PlayOrbChanneled, window.Target) is { } predictedOrbs)
            {
                int Most(CardEvent cardEvent) => prediction.Logged(SimKeys.PlayEvent(cardEvent), window.Target)?.Most ?? 0;
                // Draws and channels aren't a choice: fewer than predicted is a model gap (FTL's play limit), unless the fight ended (nothing
                // more runs), fewer cards were exhausted than the most it could (Dark Embrace and Joss Paper draw per exhaust), or you have no
                // orb slots left (the channel fails).
                if (draws < predictedDraws.Least && !window.FightEnded && exhausts >= predictedExhausts.Most) issues.Add($"draws: predicted {predictedDraws.Least}, actual {draws}");
                Budget(Effect.Draw, "draws", draws, predictedDraws.Most);
                if (orbs < predictedOrbs.Least && !window.FightEnded && window.After?.You.OrbCapacity != 0) issues.Add($"orbs channeled: predicted {predictedOrbs.Least}, actual {orbs}");
                Budget(Effect.Exhaust, "exhausts", exhausts, predictedExhausts.Most);
                Budget(Effect.Discard, "discards", discards, predictedDiscards.Most);
                // Transformed cards are logged as created too (CardCmd.Transform); the ones you choose how many of aren't simulated (Guards).
                var made = Most(CardEvent.Generated) + prediction.ChosenTransformsAtMost;
                // A tab that counts the cards it makes (Personal Hive's Dazed) is held to them by MadeByTabs, which gives the card's own its
                // range beyond: the budget would call them unexplained (a source read as a model explains only powers and summons: EffectsOf).
                // A play that won the fight: CardPileCmd.AddGeneratedCardsToCombat logs the card made (History.CardGenerated) before its add, which
                // returns without adding it once the fight is ending (CardPileCmd.Add: IsEnding), so the log has cards no pile got (Collision Course's
                // Debris after its killing hit). The simulation logs them so too (decision #473), but for a make under a condition of the card's code or
                // on its first play only, which it doesn't run once the fight is ending (TRACKER): not checked where the play has one.
                if (window.FightEnded && generated > made && (SimulatedPlay(window) is not { } simulatedPlay || SimEngine.MakesUnloggedAsTheFightEnds(simulatedPlay)))
                    modelLines.Skip("unexplained created cards", SkipReason.FightEndedMadeBeforeAddFails, $"{generated - made} more than the card's own {made}");
                else if (!sourceOf.Values.Any(tab => tab.Kind == TabAmount.CardsMade)) Budget(Effect.Generate, "created cards", generated, made);
                MadeByTabs(made);
                Budget(Effect.Orb, "orbs channeled", orbs, predictedOrbs.Most);
            }
            else modelLines.Skip("budget", SkipReason.CountsNoOutcome);
            // The summons its simulated play makes, each of its plays (its SummonActions, those under a condition too: Dirge summons once for each
            // energy it spends); one a play for a card with a Summon value when its play isn't at hand.
            var ownSummons = prediction.Sim?.AimFor(window.Target) is { } aim && prediction.Sim.PlayByTarget.TryGetValue(aim, out var summonPlay)
                ? (eachPlayer ? SummonsEachIn(summonPlay.Body) : SummonsIn(summonPlay.Body)) * prediction.Plays
                : window.Card.DynamicVars.ContainsKey(ValueKeys.Summon) ? prediction.Plays : 0;
            Budget(Effect.Summon, "summons", summons, ownSummons);
        }
        // Powers applied: types the card doesn't carry itself (its PowerVar<T> values), with no tab
        // whose source applies powers. Strength/Dexterity changes from Vigor-style consumption and
        // temporary powers expiring are excluded.
        // And the powers its simulation changed (decision #479: a shot's Impaled).
        var own = OwnPowerTypes(window.Card);
        var simulated = SimulatedPowerChanges(prediction, window.Target);
        var foreign = entries.OfType<PowerReceivedEntry>()
            .Where(powerReceivedEntry => powerReceivedEntry.Amount > 0 && !own.Contains(powerReceivedEntry.Power.GetType()) && powerReceivedEntry.Power is not ITemporaryPower)
            .Where(powerReceivedEntry => simulated?.Contains(powerReceivedEntry.Power.GetType().Name) != true)
            .Where(powerReceivedEntry => !(powerReceivedEntry.Actor.IsEnemy && powerReceivedEntry.Applier is { IsEnemy: true })) // enemies acting on each other (Heist)
            // An enemy that comes in as another dies, set up with its powers by no one (StockPower.AfterDeath spawns the
            // next Axebot and gives it Stock).
            .Where(powerReceivedEntry => !(powerReceivedEntry.Actor.IsEnemy && powerReceivedEntry.Applier == null && DiedInPlay(window, entries)))
            // A death in the play giving back what a power on the dead creature took, applied by no one
            // (PossessStrengthPower.AfterDeath: the stolen Strength back to each player).
            .Where(powerReceivedEntry => !(powerReceivedEntry.Applier == null && DeathGivesPowers(window, entries)))
            // A summon that makes a new Osty gives it Die For You (OstyCmd.Summon), applied by no one.
            .Where(powerReceivedEntry => !(powerReceivedEntry.Power is DieForYouPower && powerReceivedEntry.Applier == null && entries.OfType<SummonedEntry>().Any()))
            .Select(powerReceivedEntry => powerReceivedEntry.Power.GetType().Name)
            .Distinct()
            .ToList();
        if (foreign.Count > 0 && !Explained(Effect.Power))
        {
            if (autoPlayed) modelLines.Skip("unexplained powers", AutoPlayReason(window, entries, SkipReason.RandomAutoPlays), string.Join(", ", foreign));
            else if (window.Chosen != null) modelLines.Skip("unexplained powers", SkipReason.PickApart, string.Join(", ", foreign));
            else if (simulated == null) modelLines.Skip("unexplained powers", SkipReason.PowersNoOutcome, string.Join(", ", foreign));
            else issues.Add($"unexplained: powers applied ({string.Join(", ", foreign)})");
        }

        return issues;
    }
}
