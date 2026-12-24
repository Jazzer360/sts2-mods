using MegaCrit.Sts2.Core.Entities.Creatures;
using SpireQoL.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Models.Cards;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: The state the play left, and its lethal tab, against the simulator's prediction of the play.</summary>
public sealed partial class ProcAudit
{
    // ------------------------------------------------------------------ state after the play

    /// <summary>
    /// The lethal tab's inputs (decision #95): each enemy's chance of dying before it acts, over every outcome of the play, against
    /// the end of turn simulated from the board the play left (the game's, read back). An enemy dead in every outcome must be
    /// certain to die then; one that lives in every outcome must not die then. A chance in between can't be judged on one play:
    /// the end-of-turn check totals the chances it shows (ForecastAudit), and the forecast from this board is itself checked
    /// against the enemy turn, so every link is paired.
    /// </summary>
    private static void LethalIssues(Window window, List<CombatHistoryEntry> entries, List<string> issues, ModelLines model)
    {
        var sim = window.Prediction?.Sim;
        var deaths = window.Prediction?.DeathByAim;
        if (sim == null || deaths == null)
        {
            model.Skip("lethal", sim == null ? SkipReason.NoSimulation : SkipReason.NoDeathChances);
            return;
        }
        if (AutoPlayedUnheld(window, entries))
        {
            model.Skip("lethal", AutoPlayReason(window, entries, SkipReason.AutoPlayedCards));
            return;
        }
        if (sim.AimFor(window.Target) is not { } lethalAim || !deaths.TryGetValue(lethalAim, out var card))
        {
            model.Skip("lethal", SkipReason.NoDeathChancesForTarget);
            return;
        }
        if (window.FightEnded)
        {
            FightEndLethalIssues(window, sim, card, issues, model);
            return;
        }
        if (window.After == null || window.AfterIds == null)
        {
            model.Skip("lethal", window.AfterSkipped ?? SkipReason.BoardAfterNotCaptured);
            return;
        }
        // What's shown leaves teammates' hands out when the setting is off (decisions #25, #94): the same here (PostPlay).
        if (PostPlay(window, out var postSkipped) is not { } post)
        {
            model.Skip("lethal", postSkipped);
            return;
        }
        // Your pick inside the play took a card the simulation follows (decision #167: the pick is yours): the board it left isn't the play's to
        // hold the chances to (True Grit+ exhausting Howl from Beyond, which kills as your turn ends).
        if (PickTookAFollowedCard(window) is { } picked)
        {
            model.Skip("lethal", SkipReason.PickTookFollowedCard, picked);
            return;
        }
        foreach (var (creature, id) in sim.Ids)
        {
            if (!card.TryGetValue(id, out var chance) || sim.Start.Enemy(id) is not { Hp: > 0 } start) continue;
            // A Waterfall Giant already about to blow before the play explodes on its turn whatever the play does: not the play's
            // to kill or spare (its 999999999 HP lives through any play). Not checked when the play's start wasn't seen.
            if (window.BlowingBefore == null ? IsBlowing(creature) : window.BlowingBefore.Contains(creature))
            {
                model.Skip("lethal", SkipReason.AboutToBlow, start.Name);
                continue;
            }
            // Gone from the board after the play: dead. A Waterfall Giant the play brought to 0 is on the board, brought back at 999999999 HP about
            // to blow (WaterfallGiant.TriggerAboutToBlowState): the lethal tag's "dead when it would act" (DeadChanceRange, decisions #295, #336)
            // counts it alive, and so does its board after the play.
            var simChance = window.AfterIds.TryGetValue(creature, out var aid) && post.Branches[0].Enemy(aid) != null ? post.DeadChanceRange(aid) : new SimChance(Low: 1, High: 1, Seen: true);
            if (chance.Certain && !simChance.Certain)
                issues.Add($"lethal: {start.Name} predicted to die before acting in every outcome of this play, but after it: {simChance.Text()}");
            else if (!chance.Possible && simChance.Low > 0)
                issues.Add($"lethal: {start.Name} predicted to live in every outcome of this play, but after it dies before acting ({simChance.Text()})");
        }
    }

    /// <summary>
    /// The lethal tab of a play that ended the fight: there's no board after it to simulate on, but who it killed is known (an enemy
    /// dead as the fight ends died in this play, so before it acted). Checked one way: an enemy predicted to live in every outcome
    /// that died. An enemy alive at the end may have fled, or the fight ended with you, so one predicted to die isn't checked
    /// (counted).
    /// </summary>
    private static void FightEndLethalIssues(Window window, SimInputs sim, IReadOnlyDictionary<int, SimChance> card, List<string> issues, ModelLines model)
    {
        if (window.DeadAtFightEnd == null)
        {
            model.Skip("lethal", SkipReason.FightEndedKillsUnread);
            return;
        }
        foreach (var (creature, id) in sim.Ids)
        {
            if (!card.TryGetValue(id, out var chance) || sim.Start.Enemy(id) is not { Hp: > 0 } start) continue;
            if (window.BlowingBefore?.Contains(creature) == true)
            {
                model.Skip("lethal", SkipReason.AboutToBlow, start.Name);
                continue;
            }
            if (window.DeadAtFightEnd.Contains(creature))
            {
                if (!chance.Possible) issues.Add($"lethal: {start.Name} predicted to live in every outcome of this play, but the play killed it (it ended the fight)");
            }
            else if (chance.Possible)
                model.Skip("lethal", SkipReason.FightEndedAlive, start.Name);
        }
    }

    /// <summary>
    /// The searches the play check's snapshot checks read (decision #881), each on a worker (SimJob), never on the game's thread: the play alone as it went
    /// (<see cref="AfterPlay"/>: AfterPlayIssues), the end of the turn from the board it left (<see cref="PostPlay"/>: the lethal and preview checks) and the end
    /// of the turn without the play (<see cref="Baseline"/>: BaselineHasIt, decision #901).
    /// Null where its check stops before it (AfterPlayStart, NeedsPostPlay, NeedsBaseline). The play waits among the plays waiting for their searches until
    /// <see cref="Batch"/> is over (ReadyToCheck), as for its prediction's (decisions #298, #880); still running at the last ask, it's stopped, and each
    /// check whose search wasn't over is counted as pending.
    /// </summary>
    private sealed record CheckSearches(SimJob? AfterPlay, SimJob? PostPlay, SimJob? Baseline)
    {
        public SimBatch Batch { get; } = new(new[] { AfterPlay, PostPlay, Baseline }.OfType<SimJob>().ToArray());

        /// <summary>
        /// A search's outcome once it's over (null where it wasn't started, or was stopped before it was over); a search that threw throws its failure
        /// here, inside the check, which reports it as the inline search's did.
        /// </summary>
        public static SimOutcome? OutcomeOf(SimJob? job)
        {
            if (job?.Ready.Exception?.GetBaseException() is { } failure) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            return job?.Latest;
        }
    }

    /// <summary>
    /// Starts the searches <paramref name="window"/>'s snapshot checks will read (CheckSearches), from what the window holds: the same inputs the checks
    /// would have searched inline, labelled as a card's play (a cap's report groups with its prediction's).
    /// </summary>
    private static CheckSearches StartSearches(Window window, List<CombatHistoryEntry> entries)
    {
        var name = window.Card.GetType().Name;
        var aim = window.Prediction?.Sim?.AimFor(window.Target);
        var afterPlay = AfterPlayStart(window, entries, out _) is { } run
            ? SimJob.Start(SimSearch.PlayOnly(run.Start, run.Play), $"{name} (target {aim}, the state after the play)")
            : null;
        var postPlay = NeedsPostPlay(window, entries)
            ? SimJob.Start(SimSearch.Of(PostPlayStart(window, window.Prediction!.Sim!)), $"{name} (target {aim}, the turn from the board it left)")
            : null;
        var baseline = NeedsBaseline(window) ? SimJob.Start(SimSearch.Of(window.Prediction!.Sim!.Start), $"{name} (the turn without the play)") : null;
        return new CheckSearches(afterPlay, postPlay, baseline);
    }

    /// <summary>
    /// What AfterPlayIssues holds the board after the play to: the play at the aim it was played at, from its start state with teammates' hands (decision
    /// #25: the check uses everything that isn't a roll), as you picked inside it (decision #438) and as the cards it auto-played went (decision #738).
    /// Null, with why it isn't checked (<paramref name="skipped"/>), where the check stops before that search.
    /// </summary>
    private static (SimState Start, SimPlay Play)? AfterPlayStart(Window window, List<CombatHistoryEntry> entries, out SkipReason? skipped)
    {
        var sim = window.Prediction?.Sim;
        skipped = sim == null ? SkipReason.NoSimulation
            : window.After == null || window.AfterIds == null ? window.AfterSkipped ?? SkipReason.NotCaptured
            : AutoPlayedUnheld(window, entries) ? AutoPlayReason(window, entries, SkipReason.AutoPlayedCards)
            : window.Chosen != null && window.Chosen.TargetType == TargetType.AnyEnemy && window.Target == null ? SkipReason.PickAutoPlaysHitOtherEnemies
            : window.Chosen != null ? SkipReason.PickApart
            : null;
        if (skipped != null) return null;
        var aim = sim!.AimFor(window.Target);
        if (aim == null || !sim.PlayByTarget.TryGetValue(aim.Value, out var play))
        {
            skipped = SkipReason.NoSimulatedPlayForTarget;
            return null;
        }
        return ((sim.FullStart ?? sim.Start).WithMadePicks(window.MadePicks).WithMadeAutoPlays(window.MadeAutoPlays), play);
    }

    /// <summary>
    /// The state the play left against the simulator's prediction of it (see the class summary).
    /// Each difference from the closest branch is one issue.
    /// </summary>
    private static void AfterPlayIssues(Window window, List<CombatHistoryEntry> entries, List<string> issues, ModelLines model)
    {
        if (AfterPlayStart(window, entries, out var skipped) is not { Play: var play })
        {
            model.Skip("state after the play", skipped!);
            return;
        }
        var sim = window.Prediction!.Sim!;
        // Searched on a worker as the play was first checked (decision #881: CheckSearches); stopped before it was over, it's pending.
        if (CheckSearches.OutcomeOf(window.AfterPlayRun) is not { } searched)
        {
            model.Skip("state after the play", SkipReason.SimulationPending);
            return;
        }
        var branches = searched.Branches;
        if (searched.Truncated || branches.Count == 0)
        {
            model.Skip("state after the play", SkipReason.SearchStoppedAtCap);
            return;
        }
        // A branch it didn't follow (decision #92) is unknown both ways: what happened may be that branch, as the play showed `?`.
        if (branches.FirstOrDefault(branch => branch.Unmodelled != null) is { } unknown)
        {
            model.Skip("state after the play", Unmodelled(unknown.Unmodelled!));
            return;
        }
        // A choice inside the play is yours (decision #167): where the prediction didn't follow each way of picking (decision #441: your hand's cards not
        // read), it took a card that doesn't act when exhausted, and your pick exhausting one that does (Drum of Battle's energy) made a state the
        // prediction left to your choice: not checked. One that plays from the exhaust pile isn't followed as a way of picking either.
        var waysFollowed = SimEngine.FollowsPickedCards(play.Body);
        if (SimAdapter.ExhaustPickOf(window.Card) is { Pick: ExhaustPick.Chosen }
            && entries.OfType<CardExhaustedEntry>().Any(exhausted => !ReferenceEquals(exhausted.Card, window.Card)
                && (CardEnergy.WhenExhausted(exhausted.Card) > 0 && !waysFollowed || SimAdapter.PlaysItself(exhausted.Card))))
        {
            model.Skip("state after the play", SkipReason.PickExhaustedActingCard);
            return;
        }
        var after = window.After!;
        var afterIds = window.AfterIds!;
        // Cards drawn during the play (decision #132: the draw tabs' numbers are part of it, with the card's own draws), when the
        // simulator drew from your pile: the history's draws of yours, not your turn's hand draw.
        var startP = (sim.FullStart ?? sim.Start).You;
        var me = window.Card.Owner;
        int? drawn = startP.Draw == null ? null : entries.OfType<CardDrawnEntry>().Count(cardDrawnEntry => cardDrawnEntry.Actor == me.Creature && !cardDrawnEntry.FromHandDraw);

        // The play won the fight: Osty's HP is held to the simulation as for any play, as the simulator follows the commands with no guard of their own
        // there (decision #469: CreatureCmd.Kill, Bone Shards' Osty dying after its winning hit; OstyCmd.Summon, his max HP with no heal). Your orbs'
        // values aren't: Focus reaches them through ModifyOrbValue, a combat hook that reaches no one once the fight is ending, so the game's orbs read at
        // their base then (Dualcast's second evoke on the last Nibbit: Lightning 3/8 with Focus 1). Which orbs you have still counts.
        const string Orbs = "after play orbs";
        static bool SameKinds(SimState pred, SimState game) => pred.You.Orbs.Select(orb => orb.Kind).SequenceEqual(game.You.Orbs.Select(orb => orb.Kind));
        List<string> Diff(SimState pred) => StateDifferences(pred, after, sim.Ids, afterIds, startP, drawn, "after play")
            .Where(difference => !(window.FightEnded && difference.StartsWith(Orbs, StringComparison.Ordinal) && SameKinds(pred, after))).ToList();

        var best = branches.Select(Diff).OrderBy(differences => differences.Count).First();
        var note = branches.Count > 1 ? $" (closest of {branches.Count} branches)" : "";
        foreach (var difference in best) issues.Add(difference + note);
        // Each creature's powers against the simulation's range over its outcomes (decision #482): by how much, beside which ones changed.
        issues.AddRange(PowerRangeDifferences(branches, sim.FullStart ?? sim.Start, after, sim.Ids, afterIds, "after play"));
    }

    /// <summary>The powers StateDifferences holds to the closest outcome on you: Plating, Juggernaut, Thorns, Flame Barrier, Feel No Pain.</summary>
    private static readonly IReadOnlySet<string> ComparedOnYou = new HashSet<string>
    {
        PowerId.Plating.Name, PowerId.Juggernaut.Name, PowerId.Thorns.Name, PowerId.FlameBarrier.Name, PowerId.FeelNoPain.Name,
    };

    /// <summary>
    /// The powers StateDifferences holds to the closest outcome on an enemy: Flutter. Not Poison: StateDifferences holds the game's preview of its next
    /// tick (CalculateTotalDamageNextTurn), which says nothing of a wrong amount where a cap holds each tick (Intangible: #578), so its amount is held here.
    /// </summary>
    private static readonly IReadOnlySet<string> ComparedOnEnemies = new HashSet<string> { PowerId.Flutter.Name };

    /// <summary>
    /// Each creature's powers after the play (or the potion) against its simulation's range over the outcomes right after it (decision #482): the least and
    /// the most of each power's amount over the branches where the creature lives, a line for each amount the game left outside it ('<paramref name="what"/>
    /// power: Name on who predicted least to most, actual n'). Both sides are read alike (SimReaders.Powers: the game's amounts, an instanced power's copies
    /// summed), so a wrong simulated amount shows (Aim a shot spends, Stretch, any read model's). Held to it: a power the simulation runs a model for, and one
    /// its outcomes changed from <paramref name="start"/>; a change to a power with no model the simulation didn't touch is the explanation check's
    /// (PowerChangeIssues), which knows the play's code. Not compared: a creature dead after the play or in every outcome (its powers come off as it dies),
    /// and Data (the models' own notes). What a roll decides is a branch, so it's inside the range; what the simulation doesn't follow (an auto-play, a pick
    /// of yours, a cap, a branch not modelled) is skipped by the caller before this. The powers StateDifferences holds to the closest outcome already
    /// (ComparedOnYou, ComparedOnEnemies) are left to it.
    /// </summary>
    internal static List<string> PowerRangeDifferences(IReadOnlyList<SimState> branches, SimState start, SimState after, IReadOnlyDictionary<Creature, int> ids,
        IReadOnlyDictionary<Creature, int> afterIds, string what)
    {
        var differences = new List<string>();
        void Compare(string who, PowerSet startPowers, IReadOnlyList<PowerSet> predicted, PowerSet actual, IReadOnlySet<string>? comparedAlready = null)
        {
            if (predicted.Count == 0) return;
            var names = new List<PowerId>();
            void Collect(PowerSet set)
            {
                foreach (var entry in set.Items) if (!names.Contains(entry.Name)) names.Add(entry.Name);
            }
            Collect(startPowers);
            Collect(actual);
            foreach (var set in predicted) Collect(set);
            foreach (var name in names)
            {
                if (comparedAlready?.Contains(name.Name) == true) continue;
                int least = int.MaxValue, most = int.MinValue;
                foreach (var set in predicted) { least = Math.Min(least, set[name]); most = Math.Max(most, set[name]); }
                var changed = least != startPowers[name] || most != startPowers[name];
                if (SimModels.Get(name.Name) == null && !changed) continue;
                var amount = actual[name];
                if (amount >= least && amount <= most) continue;
                differences.Add($"{what} power: {name.Name} on {who} predicted {(least == most ? $"{least}" : $"{least} to {most}")}, actual {amount}");
            }
        }
        // You (alive after the play), and your Osty while he lives in every outcome and after.
        if (after.You.Hp > 0)
        {
            var living = branches.Where(branch => branch.You.Hp > 0).ToList();
            Compare("you", start.You.Powers, living.Select(branch => branch.You.Powers).ToList(), after.You.Powers, ComparedOnYou);
            if (after.You.OstyHp > 0 && living.Count > 0 && living.All(branch => branch.You.OstyHp > 0))
                Compare("Osty", start.You.OstyPowers, living.Select(branch => branch.You.OstyPowers).ToList(), after.You.OstyPowers);
        }
        // Each enemy, by its id before the play and after it.
        foreach (var (creature, id) in ids)
        {
            if (!afterIds.TryGetValue(creature, out var afterId) || after.Enemy(afterId) is not { Hp: > 0 } actual || start.Enemy(id) is not { } before) continue;
            var living = branches.Select(branch => branch.Enemy(id)).Where(enemy => enemy is { Hp: > 0 }).Select(enemy => enemy!.Powers).ToList();
            Compare(before.Name, before.Powers, living, actual.Powers, ComparedOnEnemies);
        }
        // The living teammates, in player order (the state after the play reads the living ones only: SimAdapter.IsTeammate).
        var teammates = start.Teammates.Select((teammate, index) => (Teammate: teammate, Index: index)).Where(entry => entry.Teammate.Hp > 0).ToList();
        if (teammates.Count == after.Teammates.Count)
            for (var i = 0; i < teammates.Count; i++)
            {
                var index = teammates[i].Index;
                var living = branches.Where(branch => index < branch.Teammates.Count && branch.Teammates[index].Hp > 0).Select(branch => branch.Teammates[index].Powers).ToList();
                if (after.Teammates[i].Hp > 0) Compare($"teammate {i + 1}", teammates[i].Teammate.Powers, living, after.Teammates[i].Powers);
            }
        return differences;
    }

    /// <summary>
    /// What differs between a predicted state and the one the game left ('<paramref name="what"/>': "after play", "after potion"), each a line: the enemies' HP,
    /// block, poison, Flutter, stun and intent, the creatures it brought in (decision #904), your block, HP and max HP, hand (its size, and the cards its end-of-turn picks are among: HandCheck), draws, energy, the powers the simulator keeps as numbers, Osty, your orbs, and each
    /// living teammate's block, HP, energy and orbs.
    /// </summary>
    internal static List<string> StateDifferences(SimState pred, SimState after, IReadOnlyDictionary<Creature, int> ids, IReadOnlyDictionary<Creature, int> afterIds,
        SimPlayer startP, int? drawn, string what)
    {
        var differences = new List<string>();
        foreach (var (creature, id) in ids)
        {
            var enemy = pred.Enemy(id);
            if (enemy == null || !afterIds.TryGetValue(creature, out var aid) || after.Enemy(aid) is not { } simEnemy) continue;
            var name = enemy.Name;
            static int Hp(SimEnemy nextEnemy) => Math.Max(0, nextEnemy.Hp);
            // The Waterfall Giant doesn't leave at 0 HP: Steam Eruption puts it about to blow at 999999999 HP (WaterfallGiant.
            // TriggerAboutToBlowState), stunned this turn, as good as dead until it explodes.
            var aboutToBlow = enemy.Hp <= 0 && IsBlowing(creature);
            if (Hp(enemy) != Hp(simEnemy) && !aboutToBlow) differences.Add($"{what} enemy HP: {name} predicted {Hp(enemy)}, actual {Hp(simEnemy)}");
            if (simEnemy.Hp <= 0 || enemy.Hp <= 0) continue;
            if (enemy.Block != simEnemy.Block) differences.Add($"{what} enemy block: {name} predicted {enemy.Block}, actual {simEnemy.Block}");
            // The game's preview of its next poison tick (PoisonPower.CalculateTotalDamageNextTurn, read from the game's board) against the simulator's,
            // worked out from the predicted state by Poison's read model, read from its code (decisions #558, #562). None where its code wasn't read: a game
            // update that leaves Poison unread makes every simulation it's in unknown (ModelSpec.Unread), reported there. The power's amount is held apart
            // (PowerRangeDifferences): the preview is the damage the next tick deals, a cap's 1 under Intangible whatever the stacks (#578).
            var poison = SimEngine.PoisonPreview(pred, id);
            if (poison is { } preview && preview != simEnemy.Poison) differences.Add($"{what} enemy poison: {name} predicted {poison}, actual {simEnemy.Poison}");
            // FlutterPower.AfterDamageReceived: one stack per powered hit that gets through (no flash until it stuns).
            if (enemy.Flutter != simEnemy.Flutter) differences.Add($"{what} enemy Flutter: {name} predicted {enemy.Flutter}, actual {simEnemy.Flutter}");
            if (enemy.Stunned != simEnemy.Stunned) differences.Add($"{what} enemy stunned: {name} predicted {(enemy.Stunned ? "stunned" : "not stunned")}, actual {(simEnemy.Stunned ? "stunned" : "not stunned")}");
            // A stunned enemy's intent becomes the stun move; the simulator keeps its hits and skips them. The predicted intent is
            // its hits as they'd land on you in the predicted state (what the play gave or took: Weak, Tainted, Conductor's
            // Baton...); Hits is only the intent as it was read before the play.
            var predHits = enemy.Intent is { Count: > 0 } intent
                ? Enumerable.Range(0, intent.Count).Select(hitIndex => SimEngine.IntentDamage(pred, enemy, hitIndex, Who.You)).ToList()
                : enemy.Hits;
            if (!enemy.Stunned && !simEnemy.Stunned && !predHits.SequenceEqual(simEnemy.Hits)) differences.Add($"{what} enemy intent: {name} predicted [{string.Join(", ", predHits)}], actual [{string.Join(", ", simEnemy.Hits)}]");
        }
        // The creatures it brought in (decision #904: a death's, as Infested's Wrigglers): as many, each in its slot with its HP, block and powers.
        if (JoinedCheck.AfterAPlay(pred, ids.Values.ToHashSet(), after, ids.Keys.Where(afterIds.ContainsKey).Select(creature => afterIds[creature]).ToHashSet()) is { } joined)
            differences.Add($"{what} joined creature: {joined}");
        var player = pred.You;
        var simPlayer = after.You;
        // "after play cards in hand": its own name after the check's (a parameter named what, as it once was, hid the check's).
        void Cmp(string name, int predicted, int actual)
        {
            if (predicted != actual) differences.Add($"{what} {name}: predicted {predicted}, actual {actual}");
        }
        Cmp("your block", player.Block, simPlayer.Block);
        // Your HP (the contract, decision #471): what the play costs you (an HP cost, Thorns hitting back, the last enemy's Explosive as the play wins
        // the fight, decision #469) and gives you back. The game's HP stops at 0; the simulation counts on through what you had once every player
        // is dead (decision #456), so a death is held to 0.
        Cmp("your HP", Math.Max(0, player.Hp), Math.Max(0, simPlayer.Hp));
        // Max HP a play or a potion raises (CreatureCmd.GainMaxHp: Feed, Fruit Juice, decision #335).
        Cmp("your max HP", player.MaxHp, simPlayer.MaxHp);
        // What it took from your hand and gave it (the room later draws have; Cloak Clasp, Regret at the end of the turn).
        // A card you may have skipped taking (decision #408: Colorless Potion's pick) is counted in: the hand holds up to that many fewer.
        if (simPlayer.HandCount < player.HandCount && simPlayer.HandCount >= player.HandCount - player.MaybeSkipped) { }
        else Cmp("cards in hand", player.HandCount, simPlayer.HandCount);
        // The cards the simulation holds for your hand's end-of-turn picks against the game's hand (decision #615: HandCheck).
        differences.AddRange(HandCheck.Differences(pred, after, what));
        if (drawn is { } drawnCount) Cmp("cards drawn", player.Drawn - startP.Drawn, drawnCount);
        // Energy (decision #117): what the play spends and gives back, the card's own included (Pael's Tears reads it).
        Cmp("your energy", player.Energy, simPlayer.Energy);
        Cmp("Plating", player.Plating, simPlayer.Plating);
        Cmp(nameof(Juggernaut), player.Juggernaut, simPlayer.Juggernaut);
        Cmp("Thorns", player.Thorns, simPlayer.Thorns);
        Cmp("Flame Barrier", player.FlameBarrier, simPlayer.FlameBarrier);
        Cmp("Feel No Pain", player.FeelNoPain, simPlayer.FeelNoPain);
        // A summon is simulated as OstyCmd.Summon runs (SimEngine.Summon): Osty is held to it like any other number.
        Cmp("Osty HP", player.OstyHp, simPlayer.OstyHp);
        // An orb the simulator doesn't know (another mod's) is Unknown: any orb matches it. A random one (Chaos) is a branch per orb.
        static string Orb(SimOrb orb) => $"{orb.Kind} {orb.Passive}/{orb.Evoke}";
        var orbsMatch = player.Orbs.Count == simPlayer.Orbs.Count
                        && player.Orbs.Zip(simPlayer.Orbs).All(orbs => orbs.First.Kind == OrbKind.Unknown || Orb(orbs.First) == Orb(orbs.Second));
        if (!orbsMatch) differences.Add($"{what} orbs: predicted [{string.Join(", ", player.Orbs.Select(Orb))}], actual [{string.Join(", ", simPlayer.Orbs.Select(Orb))}]");
        // Teammates (multiplayer): the block and HP your play leaves them (Beacon of Hope's share, hits).
        // The state after is read from the living ones only (SimAdapter.IsTeammate), in player order.
        var living = pred.Teammates.Where(teammate => teammate.Hp > 0).ToList();
        if (living.Count == after.Teammates.Count)
        {
            for (var enemyIndex = 0; enemyIndex < living.Count; enemyIndex++)
            {
                var (nextPlayer, at) = (living[enemyIndex], after.Teammates[enemyIndex]);
                Cmp($"teammate {enemyIndex + 1} block", nextPlayer.Block, at.Block);
                Cmp($"teammate {enemyIndex + 1} HP", nextPlayer.Hp, at.Hp);
                Cmp($"teammate {enemyIndex + 1} energy", nextPlayer.Energy, at.Energy);
                // Their orbs (Ignition channels into them; full slots evoke their front orb): kinds, front first.
                if (!nextPlayer.Orbs.Select(orb => orb.Kind).SequenceEqual(at.Orbs.Select(orb => orb.Kind))
                    && !nextPlayer.Orbs.Any(orb => orb.Kind == OrbKind.Unknown))
                    differences.Add($"{what} teammate {enemyIndex + 1} orbs: predicted [{string.Join(", ", nextPlayer.Orbs.Select(orb => orb.Kind))}], actual [{string.Join(", ", at.Orbs.Select(orb => orb.Kind))}]");
            }
        }
        else differences.Add($"{what} teammates alive: predicted {living.Count}, actual {after.Teammates.Count}");
        return differences;
    }
}
