using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;

namespace SpireQoL.Catalog.Tests;

/// <summary>What of a turn was held to the game's.</summary>
internal enum TurnPart
{
    /// <summary>The end of your turn and the enemies' turn: the board it leaves, the HP it cost you (what Incoming Damage shows).</summary>
    EnemiesTurn,
    /// <summary>Each enemy's next move against the Intent Forecast's: one it has, and its hits as its intent reads once your next turn is on.</summary>
    NextMoves,
}

/// <summary>One part of one turn, held to the game's.</summary>
internal sealed record TurnCheck(int Turn, TurnPart Part, PlayCheck Check);

/// <summary>
/// The end of your turn and the enemies' turn, twice: worked out by the mod's simulator from the board as the adapter reads it, and run by the game's own turn
/// loop (HeadlessFight.EndYourTurn, StartTurn). The board the enemies' turn leaves, read back by the adapter, is held to the simulator's outcomes: one of them
/// has to be it, whole. Then your next turn starts, and the move each enemy rolled is held to the Intent Forecast's projection from the same start.
/// </summary>
internal static class TurnsAgainstTheGame
{
    /// <summary>What the play check's comparison reads that isn't the enemy turn's result: the next intents (rolled as your turn starts) and your hand, held here as the simulator follows it.</summary>
    private static readonly string[] NotTheTurns = { "enemy intent", "enemy stunned", "cards in hand", "hand:" };

    private const string After = "after the enemies' turn";

    /// <summary>The turn on, ended and compared, then the next one started, <paramref name="turns"/> times or until the fight is over.</summary>
    /// <param name="onceRead">Run between the simulator's reading of the first turn's board and the game's turn (a test of the check itself).</param>
    public static IEnumerable<TurnCheck> Check(HeadlessFight fight, int turns, Action? onceRead = null)
    {
        for (var turn = 1; turn <= turns && HeadlessFight.GoesOn; turn++)
        {
            var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
            var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat, start, ids);
            start.Log = true; // the simulator's own account of your block's gains
            onceRead?.Invoke();
            onceRead = null;
            var logged = HeadlessFight.History.Entries.Count();
            PlayCheck held;
            var failed = false;
            try { held = EnemiesTurn(fight, start, ids); }
            catch (Exception failure) { (held, failed) = (GameFailed(failure), true); }
            yield return new TurnCheck(turn, TurnPart.EnemiesTurn, held);
            if (failed || !HeadlessFight.GoesOn) yield break;
            var enemiesActed = fight.Combat.RoundNumber > start.RoundNumber;
            try { HeadlessFight.StartTurn(); held = enemiesActed ? NextMoves(fight, input, ids, Died()) : new PlayCheck(PlayResult.NotPlayable, new[] { "an extra turn: no move rolled" }); }
            catch (Exception failure) { (held, failed) = (GameFailed(failure), true); }
            yield return new TurnCheck(turn, TurnPart.NextMoves, held);
            if (failed) yield break;

            // As the forecast audit has them: one killed that its death's code brought straight back died too, as your next turn starts as well.
            HashSet<Creature> Died() =>
                HeadlessFight.History.Entries.Skip(logged).OfType<DamageReceivedEntry>().Where(hit => hit.Result.WasTargetKilled).Select(hit => hit.Receiver).ToHashSet();
        }
    }

    private static PlayCheck GameFailed(Exception failure) => new(PlayResult.GameFailed, new[] { $"{failure.GetType().Name}: {failure.Message.Split('\n')[0]} {PlayAgainstTheGame.Where(failure)}" });

    private static PlayCheck EnemiesTurn(HeadlessFight fight, SimState start, IReadOnlyDictionary<Creature, int> ids)
    {
        HeadlessGame.Picks.Clear();
        HeadlessGame.TurnsTaken.Clear();
        HeadlessGame.Errors.Clear();
        var osty = fight.Me.Osty;
        var logged = HeadlessFight.History.Entries.Count();
        var held = fight.Me.PlayerCombatState!.Hand.Cards.Select(card => card.GetType()).ToHashSet();
        // Every HP you lose, a kill's too (CreatureCmd.Kill logs no damage: The Gambit's, that Lizard Tail brings you back from).
        var lost = 0;
        void Falls(int before, int now) => lost += Math.Max(0, before - now);
        fight.Me.Creature.CurrentHpChanged += Falls;
        fight.EndYourTurn();
        var atTurnEnd = ids.Keys.ToDictionary(creature => creature, creature => (Hp: creature.IsAlive ? creature.CurrentHp : 0, creature.Block));
        var enemiesActed = HeadlessFight.GoesOn && fight.Side == CombatSide.Enemy;
        if (enemiesActed) HeadlessFight.StartTurn();
        fight.Me.Creature.CurrentHpChanged -= Falls;
        if (HeadlessGame.Errors.Count > 0) return new PlayCheck(PlayResult.GameFailed, new[] { HeadlessGame.Errors[0].Split('\n')[0] });
        var entries = HeadlessFight.History.Entries.Skip(logged).ToList();
        var won = !HeadlessFight.GoesOn && fight.Me.Creature.IsAlive;
        var died = !fight.Me.Creature.IsAlive;
        var taken = lost + entries.OfType<DamageReceivedEntry>().Where(hit => hit.Receiver == fight.Me.Creature).Sum(hit => hit.Result.OverkillDamage);
        var ostyTaken = osty == null ? 0 : entries.OfType<DamageReceivedEntry>().Where(hit => hit.Receiver == osty).Sum(hit => hit.Result.UnblockedDamage);
        var turns = HeadlessGame.TurnsTaken.ToList();
        var leftOut = LeftOut.Of(turns.Where(turn => turn.Alive).Select(turn => (turn.Creature.Monster!.GetType(), turn.Move)), held);

        var outcome = SimEngine.Run(start, play: null, work: null, theirBlockAsItEnds: true);
        if (outcome.Truncated) return new PlayCheck(PlayResult.Capped, Array.Empty<string>());
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null) is { } unknown) return new PlayCheck(PlayResult.Unmodelled, new[] { unknown.Unmodelled! }, outcome.Branches.Count);

        var after = SimAdapter.Build(fight.Me, fight.Combat, out var afterIds);
        var endUnknown = outcome.Branches.FirstOrDefault(branch => branch.UnmodelledAtTheirTurnEnd != null)?.UnmodelledAtTheirTurnEnd;
        var best = outcome.Branches.Select(branch => Differences(branch)).OrderBy(differences => differences.Count).First();
        if (best.Count > 0)
        {
            var plays = entries.OfType<CardPlayStartedEntry>().Select(entry => entry.CardPlay.Card.GetType().Name).ToList();
            if (plays.Count > 0) best.Add($"(the game played {string.Join(", ", plays)})");
        }
        if (best.Count == 0 && endUnknown != null) return new PlayCheck(PlayResult.Unmodelled, new[] { "its end: " + endUnknown }, outcome.Branches.Count);
        return new PlayCheck(best.Count > 0 ? PlayResult.Differs : leftOut.Any ? PlayResult.AgreesInPart : PlayResult.Agrees, best, outcome.Branches.Count);

        List<string> Differences(SimState predicted)
        {
            var differences = new List<string>();
            // An extra turn starts here in the game; the simulator's outcome is the enemies' turn after it (SimPlayer.ExtraTurnFrom), a death there too.
            var extraTurn = predicted.You.ExtraTurnFrom != null;
            if (!extraTurn) Hold("you die", predicted.You.Died && predicted.You.Hp <= 0, died);
            if (died || !extraTurn && predicted.You.Hp <= 0) return differences;
            if (won)
            {
                if (!SimEngine.FightOver(predicted)) differences.Add($"the fight won: predicted {string.Join(", ", predicted.Enemies.Where(enemy => enemy.Alive).Select(enemy => $"{enemy.Name} alive"))}");
                Hold("your HP", predicted.You.Hp, after.You.Hp);
                return differences;
            }
            Hold("an extra turn", extraTurn, !enemiesActed);
            foreach (var (creature, (hp, block)) in atTurnEnd)
                if (predicted.Enemy(ids[creature]) is { } enemy)
                {
                    Hold($"{enemy.Name}'s HP as your turn ends", Math.Max(0, enemy.HpAtTurnEnd), hp);
                    if (enemiesActed && !extraTurn && enemy.HpAtTurnEnd > 0 && enemy.TurnEndBlock >= 0) Hold($"{enemy.Name}'s block as your turn ends", enemy.TurnEndBlock, block);
                }
            if (!enemiesActed || extraTurn) return differences;
            Hold("the HP it costs you (Incoming Damage)", predicted.You.Taken, taken);
            Hold("the HP it costs Osty", predicted.You.OstyTaken, ostyTaken);
            foreach (var (creature, id) in ids)
                if (start.Enemy(id) is { Hp: > 0 } && predicted.Enemy(id) is { } enemy && (turns.Any(turn => turn.Creature == creature) || creature.IsDead))
                    Hold($"{enemy.Name} dead before it acts", enemy.DiedBeforeActing, !turns.Any(turn => turn.Creature == creature && turn.Alive));
            if (predicted.UnmodelledAtTheirTurnEnd != null) return differences;
            differences.AddRange(ProcAudit.StateDifferences(predicted, after, ids, afterIds, start.You, drawn: null, After)
                .Where(difference => !NotTheTurns.Any(part => difference.StartsWith($"{After} {part}", StringComparison.Ordinal)) && !RolledHp(difference)));
            differences.AddRange(ProcAudit.PowerRangeDifferences(new[] { predicted }, start, after, ids, afterIds, After).Where(difference => !leftOut.Powers.Any(power => difference.Contains($"power: {power} on", StringComparison.Ordinal))
                && !(leftOut.Pick && difference.Contains(" on you ", StringComparison.Ordinal))));
            if (!leftOut.Cards) Hold("cards in your exhaust pile", predicted.You.ExhaustPile, after.You.ExhaustPile);
            if (!leftOut.Cards && after.You.HandCount > predicted.You.HandCount || after.You.HandCount < predicted.You.HandCount - predicted.You.MaybeFlushed)
                differences.Add($"cards in hand: predicted {predicted.You.HandCount - predicted.You.MaybeFlushed} to {predicted.You.HandCount}, actual {after.You.HandCount}");
            return differences;

            // An HP a roll set (Tough Egg's hatch) stands for none in the simulator (SimEnemy.HpRolled).
            bool RolledHp(string difference) => predicted.Enemies.Any(enemy => enemy.HpRolled && difference.StartsWith($"{After} enemy HP: {enemy.Name} ", StringComparison.Ordinal));

            void Hold<T>(string what, T expected, T actual)
            {
                if (!EqualityComparer<T>.Default.Equals(expected, actual)) differences.Add($"{what}: predicted {expected}, actual {actual}");
            }
        }
    }

    /// <summary>
    /// The move each enemy rolled for its next turn against the forecast's (as ForecastAudit.CheckProjection holds it in a player's game): one of its moves, and
    /// its hits as its intent reads once your turn's start is over. What the forecast says it can't tell is unknown, never a pass.
    /// </summary>
    private static PlayCheck NextMoves(HeadlessFight fight, SimAdapter.ProjectionInput? input, IReadOnlyDictionary<Creature, int> ids, IReadOnlySet<Creature> killed)
    {
        if (!HeadlessFight.GoesOn) return new PlayCheck(PlayResult.NotPlayable, new[] { "the fight ended as your turn started" });
        if (input == null) return new PlayCheck(PlayResult.Unmodelled, new[] { "no projection" });
        var projection = SimEngine.Project(input.State, input.Turns, input.Rules, input.Joining);
        if (projection.CapHit != null) return new PlayCheck(PlayResult.Capped, new[] { projection.CapHit });
        var died = ids.Where(entry => !entry.Key.IsAlive || killed.Contains(entry.Key)).Select(entry => entry.Value).ToHashSet();
        switch (ProjectedIntentCheck.Deaths(projection.Deaths, died))
        {
            case ProjectedIntentCheck.DeathHold.OneLived: return new PlayCheck(PlayResult.Differs, new[] { "an enemy projected to die lived" });
            case ProjectedIntentCheck.DeathHold.AnotherDied: return new PlayCheck(PlayResult.Unmodelled, new[] { "a death the forecast doesn't work out (owner's call)" });
        }
        var differences = new List<string>();
        var unknown = new List<string>();
        var held = 0;
        foreach (var (creature, id) in ids)
        {
            if (!creature.IsAlive || creature.Monster?.NextMove is not { } move || projection.Turns.Count == 0 || !projection.Turns[0].ContainsKey(id)) continue;
            if (move.Intents.Any(intent => intent is HiddenIntent or UnknownIntent)) continue;
            var name = creature.Monster.GetType().Name;
            var moveId = creature.IsStunned ? SimAdapter.StunnedAs(creature.Monster, move) : move.Id;
            if (moveId == null) { unknown.Add($"{name}'s stun is none of its moves"); continue; }
            if (projection.FirstRollUnknown(id)) { unknown.Add($"{name}'s roll"); continue; }
            if (projection.ForecastOf(id) is { Count: > 0 } rolled && rolled[0].Moves.All(option => option.Move != moveId))
            {
                differences.Add($"{name}'s next move: predicted {string.Join(" or ", rolled[0].Moves.Select(option => option.Move))}, the game rolled {moveId}");
                continue;
            }
            if (projection.Of(turn: 0, id, moveId) is not { AtYourTurnStart: { } predicted } hits) { unknown.Add($"{name}'s {moveId}: {projection.Of(turn: 0, id, moveId)?.Unknown ?? "not projected"}"); continue; }
            var shown = ForecastAudit.IntentReading(creature, move, fight.Combat.PlayerCreatures.ToList());
            held++;
            if (shown.SequenceEqual(predicted)) continue;
            if (hits.Uncertain is { } roll) unknown.Add($"{name}'s {moveId} after a roll: {roll}");
            else differences.Add($"{name}'s {moveId}: predicted [{string.Join(", ", predicted)}], the game's intent [{string.Join(", ", shown)}]");
        }
        if (differences.Count > 0) return new PlayCheck(PlayResult.Differs, differences);
        if (unknown.Count > 0) return new PlayCheck(PlayResult.Unmodelled, unknown);
        return new PlayCheck(held > 0 ? PlayResult.Agrees : PlayResult.NotPlayable, Array.Empty<string>());
    }
}

/// <summary>
/// What the enemies' moves, and the cards acting in your hand as your turn ended, did that the simulator is reviewed as leaving out, read from their code: never
/// compared, and said so.
/// </summary>
/// <param name="Cards">Cards put into your piles or taken from them.</param>
/// <param name="Pick">A card you're made to choose, and what it does as you do.</param>
/// <param name="Powers">Powers a step gives or takes that's left out (SimAdapter.LeftOutNotFollowed), or a card in hand reviewed as not followed (CardCoverage.ActsInHandReviewed: Doubt's Weak).</param>
internal sealed record LeftOut(bool Cards, bool Pick, IReadOnlySet<string> Powers)
{
    public bool Any => Cards || Pick || Powers.Count > 0;

    public static LeftOut Of(IEnumerable<(Type Monster, MoveState? Move)> moves, IEnumerable<Type> held)
    {
        bool cards = false, pick = false;
        var powers = held.Where(card => CardCoverage.ActsInHandReviewed.ContainsKey(card.Name)).SelectMany(PowerReach.AppliedBy).Select(power => power.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (monster, move) in moves)
        {
            if (move == null || SimAdapter.Performer(move)?.Method is not { DeclaringType: { } owner } perform) continue;
            var program = ModelPrograms.Of(owner, perform.Name);
            foreach (var command in program.All().OfType<CommandStep>().Select(step => step.Command.FullName).Where(SimAdapter.MoveCommandsNotTranslated.ContainsKey))
            {
                cards |= command.StartsWith("CardPileCmd.", StringComparison.Ordinal);
                pick |= command.StartsWith("IChoosable.", StringComparison.Ordinal);
            }
            foreach (var (step, _) in SimAdapter.MoveGaps(program, monster))
                if (SimAdapter.StepPower(step) is { } power && SimAdapter.LeftOutNotFollowed.ContainsKey(power)) powers.Add(power);
        }
        return new LeftOut(cards, pick, powers);
    }
}
