using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Procs.Programs;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// A monster's code as the simulator's (decision #195): each command a monster's move or hook calls, read into its program
/// (ModelPrograms, MonsterCode), is translated into the enemy turn's action for it or is a named gap with why. The scan holds every
/// command of every monster's moves and hooks on both branches to one or the other (MonsterProgramTests).
/// </summary>
public static partial class SimAdapter
{
    /// <summary>The commands a monster's move is translated from, each to the enemy turn's action standing for it.</summary>
    internal static readonly IReadOnlyDictionary<string, string> MoveCommandsTranslated = new Dictionary<string, string>
    {
        ["DamageCmd.Attack"] = "MoveAttackAction: the intent's hits of the attack at its place in the move (the game's numbers, through the damage pipeline as each lands)",
        ["PowerCmd.Apply"] = "MovePowerAction: the power (its type argument) on each creature its target argument names, its amount its third argument, read on the monster",
        ["CreatureCmd.GainBlock"] = "MoveBlockAction: block on each creature its first argument names, its amount through the game's block math",
        ["CreatureCmd.Stun"] = "MoveStunAction: the monster stunning itself (Bowlbug Rock's Headbutt when off balance), on its condition asked of its own state: its next turn's move",
        ["CreatureCmd.Add"] = "MoveSpawnAction: the monster its type argument names joins (its HP and its AfterAddedToRoom's powers read as a death's spawn is); one the move picks or makes first, adds in a loop, on a test a play can change, or gives a power once it's joined isn't followed (a reviewed gap: MoveGaps)",
        ["CreatureCmd.Heal"] = "MoveHealAction: each creature its first argument names heals its second, up to its max HP (SimEngine.Heal, then AfterCurrentHpChanged; decision #417)",
        ["CreatureCmd.SetMaxHp"] = "MoveSetHpAction: each creature its first argument names gets its second as its max HP, its HP no more than that (killed at 0; decision #417)",
        ["CreatureCmd.SetMaxAndCurrentHp"] = "MoveSetHpAction: max HP and HP both set to its second argument (SetMaxHp, then SetCurrentHp; decision #417)",
        ["CreatureCmd.Kill"] = "MoveKillAction: each creature its first argument names dies, its death's hooks as it dies (SimEngine.KillEach; Gas Bomb's test that it isn't dead yet is the kill's own; decision #417)",
        ["CreatureCmd.Escape"] = "MoveEscapeAction: the creature leaves the fight with its powers, no death (decision #417)",
        ["MonsterModel.SetMoveImmediate"] = "SetMoveStep: a monster's own hook switching its next move to one a property of its own holds (Queen's Enrage as her Amalgam dies, while her next move is Burn Bright for Me: decision #427), read by the hook reader and run as a listener after its creature's powers; unforced, only when its next move can transition away (MoveState.CanTransitionAway); the enemy turn then runs the move set",
        ["PowerCmd.Remove"] = "MoveRemovePowerAction: the power (its type argument, or the GetPower<T> it's given) off each creature it names (SimEngine.RemovePower, its AfterRemoved; decision #417); in a loop over a creature's powers a filter of their classes lets through, MoveRemovePowersAction: every power but the classes it keeps (decision #423)",
    };

    /// <summary>The commands a monster's moves and hooks call that the enemy turn doesn't follow, and why.</summary>
    internal static readonly IReadOnlyDictionary<string, string> MoveCommandsNotTranslated = new Dictionary<string, string>
    {
        // Each needs a capability the enemy turn doesn't have yet (decision #417): the cards an enemy's move puts into or takes from your piles (the profiles
        // of the cards it makes, its pick of the card it steals). A power's own method is read as the move's steps (decision #420), a move a monster's hook switches
        // as a listener's step (decision #427).
        ["CardPileCmd.AddToCombatAndPreview"] = "status cards put into your piles (Dazed, Slimed, Burn...): your next turn's, not this enemy turn's; needs the enemy turn's cards for your piles (the made card's profile)",
        ["CardPileCmd.AddGeneratedCardToCombat"] = "cards put into your piles (Dazed, Beckon, Frantic Escape): your next turn's, not this enemy turn's; needs the enemy turn's cards for your piles (the made card's profile)",
        ["CardPileCmd.RemoveFromCombat"] = "cards a move steals from your piles (Thieving Hopper): your next turn's, not this enemy turn's; needs the enemy turn's cards for your piles (which card it picks)",
        // A power's own method a move calls is read as the move's steps (decision #420); these are what those methods do outside the fight's numbers.
        ["CardPileCmd.RemoveFromDeck"] = "the card Swipe steals taken out of your deck (SwipePower.Steal, read as Thieving Hopper's move's steps): the run's deck, not the fight's piles (its card leaves those through RemoveFromCombat)",
        ["PlayerCmd.LoseGold"] = "gold Thievery steals (ThieveryPower.Steal, read as Gremlin Merc's moves' steps): nothing in the enemy turn reads your gold, and your next turn's cards that do (My Shinies' hits) read it on the board then",
        // A change a monster's code makes to one of the game's objects that no other reading names (ProgramReader.IsGameChange), each a step now, never dropped.
        ["MonsterMoveStateMachine.ForceCurrentState"] = "a Tough Egg added already hatched (a fight loaded from a save) setting its move to its Nibble as it joins: the board read after it shows that move",
        ["Creature.SetCurrentHpInternal"] = "a Punch Construct's HP lowered by its StartingHpReduction as it's added at the fight's start (the Punch Off event): the board shows it; no move adds one",
        ["Wither.FakeUpgrade"] = "Aeonglass upgrading the Withers in your piles (Increasing Intensity, and each Wither made after it): cards for your next turn, not this enemy turn's",
        ["IChoosable.OnChosen"] = "the curse you pick from Knowledge Demon's Curse of Knowledge (CardSelectCmd.FromChooseACardScreen) acting as it's chosen: a pick of yours in the enemy turn, what it does then isn't read",
        ["PlayerMapPointHistoryEntry.MarkLootStolen"] = "the run's map history noting the card Swipe steals (SwipePower.Steal, read as Thieving Hopper's move's steps): outside the fight",
    };

    /// <summary>
    /// What a translated move step can't be built from, besides its command (a reviewed kind of gap, MonsterProgramTests): the step keeps the
    /// enemy turn as it was (no action), never a guess.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> MoveStepGaps = new Dictionary<string, string>
    {
        ["on a condition"] = "a step the move runs only on a condition the simulator doesn't ask of it yet (Pheromone Spit's by its Personal Hive, Dampen on a target without it; a stun of itself on its own state is asked: decision #271, and any translated step on a test of its own powers, Plow's Strength while it has Plow); none of them comes before a later hit this turn",
        ["a power made first"] = "PowerCmd.Apply of a power the move makes and sets up first (Swipe, Thievery): its own amounts and targets aren't read; one whose only set-up is its aim at a player is built (decision #603: Sandpit)",
        ["a power not named"] = "PowerCmd.Remove of a power it isn't told the class of (a loop over a creature's powers whose filter tests more than their classes): which one leaves isn't read",
        ["another creature stunned"] = "CreatureCmd.Stun of a creature other than its own, or in a loop: only a monster stunning itself is followed (MoveStunAction)",
        ["unread value"] = "a target or an amount the evaluator can't work out on the board",
        ["a monster picked"] = "CreatureCmd.Add of a monster the move picks or makes first (Fabricator's random bot: a model given, not a type argument): which one isn't read",
        ["in a loop"] = "CreatureCmd.Add in a loop whose rounds aren't read as the move is (a foreach, a bound that isn't a constant or a number of its own: a counter loop's are, decision #592): how many join isn't read",
        ["a test a play can change"] = "CreatureCmd.Add on a test a play can change before the move (a free slot: a kill frees one): it isn't decided on the board",
        ["used once joined"] = "CreatureCmd.Add whose creature the move goes on to use (a power applied to it: Fabricator's and Ovicopter's Minion): what it does to it isn't read",
        ["a power's state"] = "a store to one of its powers' state a read model keeps (a power's method the move calls) that isn't on its own creature's power, isn't a number the code holds, or is on a condition the simulator can't ask (decision #607: Adaptable's DoRevive is built; decision #749: Reattach's DoReattach, on its other segments living and the live fight, too)",
    };

    /// <summary>
    /// The move an enemy is about to make (its NextMove), as the enemy turn's actions in its code's order (decision #195): its attacks as its
    /// intent's hits (one attack step for each attack intent, in order), the powers it applies and the block it gives. Null when it isn't read
    /// whole (a hidden intent: decision #72 keeps it hidden; an attack the intent doesn't show at that place; code the reader couldn't
    /// follow): the enemy is its intent's hits alone, as before. A step that can't be built (a gap: MoveStepGaps) is left out.
    /// </summary>
    /// <param name="hitsPerAttack">The hits of each of its intent's attacks, in order (AttackIntent.Repeats).</param>
    /// <param name="idOf">A creature's simulator id (an enemy's, Who.You, Who.Teammate(k)), or null for one the state doesn't hold.</param>
    /// <param name="given">The move to read in place of its NextMove (one its powers' code sets it to: SetMovesOf).</param>
    internal static IReadOnlyList<SimAction>? MoveOf(MonsterModel monster, IReadOnlyList<int> hitsPerAttack, Func<Creature, int?> idOf, ICombatState combat, List<string>? gaps = null,
        MoveState? given = null)
    {
        try
        {
            var move = given ?? monster.NextMove;
            if (move == null || move.Intents.Any(intent => intent is HiddenIntent or UnknownIntent)) return null;
            if (Performer(move)?.Method is not { DeclaringType: { } owner } perform) return null;
            var program = ModelPrograms.Of(owner, perform.Name);
            if (program.Unknowns.Any() || AttackPlacementGap(program, hitsPerAttack.Count) != null) return null;
            var players = combat.Players.Select(player => player.Creature).Where(creature => creature.IsAlive).ToList();
            // Its code's "this": the monster, or the power whose own method the move runs (Illusion's ReviveMove: its base.Owner the creature).
            var self = Performer(move)?.Target is PowerModel performingPower ? (object)performingPower : monster;
            var context = new MoveContext(program, ProgramBoard.Of(self), idOf, combat, players, gaps ?? new List<string>(), move);
            var actions = new List<SimAction>();
            var attacks = 0;
            var firstHit = 0;
            foreach (var step in program.Steps)
            {
                if (step is CommandStep { Command.FullName: "DamageCmd.Attack" })
                {
                    actions.Add(new MoveAttackAction(firstHit, hitsPerAttack[attacks]));
                    firstHit += hitsPerAttack[attacks++];
                }
                else actions.AddRange(MoveStep(step, context, each: null));
            }
            // A number its move rules ask that the move's code sets in a way the reader doesn't keep (decision #411: Call for Backup's count, set on
            // every rat in a lambda): forgotten as it runs, so what asks it is unknown from there.
            // A store on its own condition (decision #750: Knowledge Demon's count, while below its sets') is kept under its WhenAction.
            static bool Keeps(SimAction action, string written) => action is MoveStoreAction { Counter: true } store && store.Field == written
                || action is MoveCounterOfEachAction counterOfEach && counterOfEach.Field == written || action is WhenAction when && when.Then.Any(inner => Keeps(inner, written));
            foreach (var written in CountersWritten(monster.GetType(), perform))
                if (!actions.Any(action => Keeps(action, written)))
                    actions.Add(new MoveStoreAction(written, Amount: 0, Unknown: "set where the reader doesn't follow it", Counter: true));
            // A step left out whose power the projection follows (decision #603: Test Subject's Nemesis on its second respawn): past the enemies' turn's
            // end the projection doesn't know what it did.
            if (LeftOutFollowed(owner, perform.Name, monster.GetType()) is { } leftOut) actions.Add(new MoveLeftOutAction(leftOut));
            return actions;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The numbers of its own its move rules ask (MoveConditions.CounterKeys) whose setter a move's code calls anywhere: its method, its async state
    /// machine and the lambdas made inside it (decision #411: Call for Backup's ForEach setting every rat's CallForBackupCount). Read once per move.
    /// </summary>
    private static IReadOnlyList<string> CountersWritten(Type monster, System.Reflection.MethodInfo perform) => WrittenByMove.GetOrAdd((monster, perform.Name), key =>
    {
        var counters = MoveConditions.CounterKeys(key.Monster);
        if (counters.Count == 0) return Array.Empty<string>();
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        var marker = "<" + key.Move + ">";
        var methods = new List<System.Reflection.MethodBase> { perform };
        foreach (var nested in key.Monster.GetNestedTypes(System.Reflection.BindingFlags.NonPublic))
            foreach (var method in nested.GetMethods(all))
                if (nested.Name.Contains(marker, StringComparison.Ordinal) || method.Name.Contains(marker, StringComparison.Ordinal)) methods.Add(method);
        foreach (var method in key.Monster.GetMethods(all))
            if (method.Name.Contains(marker, StringComparison.Ordinal)) methods.Add(method);
        var setters = counters.ToDictionary(counter => "set_" + counter[(counter.LastIndexOf('.') + 1)..], counter => counter, StringComparer.Ordinal);
        var written = new List<string>();
        foreach (var method in methods)
        {
            try
            {
                foreach (var instruction in RuntimeCode.Read(method))
                    if (instruction.IsCall && instruction.Member is { } member && setters.TryGetValue(member.Name, out var counter) && !written.Contains(counter)) written.Add(counter);
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException)
            {
                // code that can't be read sets nothing the reader follows
            }
        }
        return written;
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Monster, string Move), IReadOnlyList<string>> WrittenByMove = new();

    /// <summary>
    /// The moves a power's code can set <paramref name="creature"/>'s monster to (its read program's SetMoveSteps: Steam Eruption's AboutToBlowState),
    /// each read from the monster's own property holding that MoveState as its NextMove would be (SimEnemy.SetMoves): its intent's hits on you and its
    /// steps (MoveOf). A move behind a hidden intent, or a property that holds none, isn't read (a SetMoveStep finding none is unknown). Null: none.
    /// </summary>
    internal static Dictionary<string, SimMove?>? SetMovesOf(Creature creature, Func<Creature, int?> idOf, ICombatState combat, IReadOnlyList<Creature> targets)
    {
        if (creature.Monster is not { } monster) return null;
        Dictionary<string, SimMove?>? moves = null;
        // Its powers' code, and its monster's own hooks' (decision #427: Queen's Enrage, and the move her AfterDeath compares her next move with).
        var models = creature.Powers.Select(power => SimModels.Get(power.GetType().Name) as ReadModel).Append(SimModels.Monster(monster.GetType().Name)).OfType<ReadModel>();
        foreach (var read in models)
        {
            var named = read.Spec.Steps().OfType<SetMoveStep>()
                .Concat(read.Spec.Values().OfType<HookFactValue>().Where(fact => fact.Fact == HookFact.NextMoveIs && fact.Of != null).Select(fact => new SetMoveStep(fact.Of!)));
            foreach (var setMove in named)
            {
                moves ??= new Dictionary<string, SimMove?>(StringComparer.Ordinal);
                if (moves.ContainsKey(setMove.Move)) continue;
                moves[setMove.Move] = null; // not read unless read below: setting it is unknown
                try
                {
                    // One the power's code makes itself (Illusion's revive move): made here as its code makes it, on the power the creature holds.
                    var move = setMove.Made is { } made ? MadeMove(creature, read.Name, setMove.Move, made)
                        : monster.GetType().GetProperty(setMove.Move, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(monster) as MoveState;
                    if (move == null) continue;
                    // Its id and whether it can transition away, for what compares a next move with it or sets it unforced (decision #427); a move that
                    // can't be read whole is only that (setting it is unknown).
                    moves[setMove.Move] = new SimMove(Array.Empty<int>(), Actions: null) { Id = move.Id, CanTransitionAway = CanTransitionAway(move), IdOnly = true };
                    if (move.Intents.Any(intent => intent is HiddenIntent or UnknownIntent)) continue;
                    var hits = new List<int>();
                    var hitsPerAttack = new List<int>();
                    foreach (var attack in move.Intents.OfType<AttackIntent>())
                    {
                        var perHit = attack.GetSingleDamage(targets, creature);
                        hitsPerAttack.Add(Math.Max(1, attack.Repeats));
                        for (var i = 0; i < Math.Max(1, attack.Repeats); i++) hits.Add(perHit);
                    }
                    // A move with an attack must place its attacks against its intent (MoveOf): read whole, or not read at all.
                    var actions = MoveOf(monster, hitsPerAttack, idOf, combat, given: move);
                    if (actions != null || hits.Count == 0) moves[setMove.Move] = new SimMove(hits, actions) { Id = move.Id, CanTransitionAway = CanTransitionAway(move) };
                }
                catch
                {
                    // not read: setting it is unknown
                }
            }
        }
        return moves;
    }

    /// <summary>
    /// A move a power's code makes itself (SetMoveStep.Made: Illusion's AfterDeath, new MoveState("REVIVE_MOVE", ReviveMove, new HealIntent())), made the
    /// way its code makes it: its code the power's own method on the power <paramref name="creature"/> holds (a delegate made, never run), its intents
    /// each made with nothing given. Null where the creature holds no such power or a piece isn't found (setting it is unknown).
    /// </summary>
    private static MoveState? MadeMove(Creature creature, string powerClass, string id, MadeMove made)
    {
        if (creature.Powers.FirstOrDefault(power => power.GetType().Name == powerClass) is not { } power) return null;
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.DeclaredOnly;
        if (power.GetType().GetMethod(made.Performer, own) is not { } performer) return null;
        var perform = (Func<IReadOnlyList<Creature>, Task>)Delegate.CreateDelegate(typeof(Func<IReadOnlyList<Creature>, Task>), power, performer);
        var intents = new List<AbstractIntent>();
        foreach (var intentClass in made.Intents)
        {
            if (typeof(AbstractIntent).Assembly.GetType("MegaCrit.Sts2.Core.MonsterMoves.Intents." + intentClass) is not { } intentType
                || intentType.GetConstructor(Type.EmptyTypes) == null || Activator.CreateInstance(intentType) is not AbstractIntent intent) return null;
            intents.Add(intent);
        }
        return new MoveState(id, perform, intents.ToArray()) { MustPerformOnceBeforeTransitioning = made.MustPerformOnce };
    }

    /// <summary>MoveState.CanTransitionAway as the game has it (decision #427), or null where it can't be read.</summary>
    internal static bool? CanTransitionAway(MoveState? move)
    {
        try { return move?.CanTransitionAway; }
        catch { return null; }
    }

    /// <summary>
    /// The steps of a move that change the fight's creatures (every translated command: StepCommands, and the add) but can't be built whatever the board
    /// (MoveStepGaps: on a condition, a power made first, another creature stunned...), each with its gap: what the scan holds to a reviewed list
    /// (EnemyMoveTests), so no translated step is skipped silently. With the <paramref name="monster"/> class, a step on a condition of its own state the
    /// simulator asks (MoveConditions.OfStep: Plow's Strength while it has Plow) is built.
    /// </summary>
    internal static IEnumerable<(CommandStep Step, string Gap)> MoveGaps(ModelProgram program, Type? monster = null)
    {
        var self = monster == null ? null : SafeCanonical(monster);
        bool Asked(CommandStep command) => self != null && command.Condition is { } read && CountersAsRead(read, program, self.GetType()) is var condition
            && OnItsState(condition, self.GetType()) && MoveConditions.OfStep(self, condition) != null;
        IEnumerable<(CommandStep, string)> Of(IEnumerable<ProgramStep> steps, bool conditional, bool inLoop)
        {
            foreach (var step in steps)
            {
                if (step is LoopStep loop)
                {
                    // Every power of a creature its filter of their classes lets through, taken off (decision #423: Tough Egg's hatch): built.
                    if (!conditional && loop.Condition == null && PowersRemovedEach(loop) is { Kept: not null }) continue;
                    // A counter loop whose rounds are read as the move is (decision #592: Living Fog's BloatAmount, Ovicopter's 3): its body is each round's.
                    var counted = loop.Condition == null && CountedBound(loop) != null;
                    foreach (var found in Of(loop.Body, conditional || loop.Condition != null, inLoop: inLoop || !counted)) yield return found;
                    continue;
                }
                if (step is CommandStep { Command.FullName: "CreatureCmd.Add" } spawn)
                {
                    // A random pick (decision #379: a branch per pick) and an HP among several (decision #416: Two-Tailed Rat's rat) are followed after a play
                    // too, the creature joining with its HP a roll (decision #593).
                    var gap = inLoop ? "in a loop" : conditional ? "a test a play can change" : MoveSpawnGap(spawn, program);
                    if (gap != null) yield return (spawn, gap);
                    continue;
                }
                if (step is not CommandStep command || !StepCommands.Contains(command.Command.FullName)) continue;
                // A power on the creature an add just made, with that add followed (decision #379: Fabricator's Minion on its bot): it lands as it joins.
                if (!inLoop && AddedBy(command, program) is { } made && MoveSpawnGap(made, program) == null && AfterJoinGap(command, made) == null) continue;
                // A stun of its own creature, outside a loop, on a condition of its own state the simulator asks (decision #271); a stun of anything else is a gap.
                if (command.Command.FullName == "CreatureCmd.Stun")
                {
                    if (inLoop || !StunsItself(command)) yield return (command, "another creature stunned");
                    else if (conditional || command.Condition != null && (self == null || MoveConditions.OfStep(self, command.Condition) == null)) yield return (command, "on a condition");
                    continue;
                }
                // A kill on its creature not being dead yet (Gas Bomb's): the test is the kill's own (decision #417).
                if (!conditional && IsGuardedKill(command)) continue;
                if (!conditional && Asked(command)) continue;
                if (conditional || command.Condition != null) yield return (command, "on a condition");
                else if (command.Command.FullName == "PowerCmd.Apply" && command.Command.GenericArguments.Count == 0 && AimedMadePower(command, program) == null) yield return (command, "a power made first");
                else if (command.Command.FullName == "PowerCmd.Remove" && RemovedPower(command) == null) yield return (command, "a power not named");
            }
        }
        return Of(program.Steps, conditional: false, inLoop: false);
    }

    /// <summary>
    /// The powers a left-out move step gives or takes (MoveGaps) that the simulator holds (a model, or a check of them by other code) but whose effect
    /// is outside what the projection follows, each reviewed with why (decision #603). EnemyMoveTests holds the list to the game's moves.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> LeftOutNotFollowed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PowerId.Dampen.Name] = "Magi Knight's Dampen on a player without it: its model gives cards back their upgrades as its caster dies or it goes, and the projection follows no cards",
        [PowerId.Swipe.Name] = "Thieving Hopper's Swipe for each card it stole: its one hook, BeforeDeath, gives the card back (a card, which the projection doesn't follow); the code that checks for it is the move's own cast as it makes it",
    };

    /// <summary>
    /// The power a move's step gives or takes: Apply&lt;T&gt;'s and Remove&lt;T&gt;'s class, the GetPower&lt;T&gt;() a Remove is given, or the ModelDb.Power&lt;T&gt;() a
    /// non-generic Apply is given (a power made first). Null for any other step.
    /// </summary>
    internal static string? StepPower(CommandStep step) => step.Command.FullName switch
    {
        "PowerCmd.Apply" when step.Command.GenericArguments is [var applied] => PowerType(applied)?.Name,
        "PowerCmd.Apply" when step.Values.Count > 1 => step.Values[1].Parts().OfType<QueryValue>().FirstOrDefault(query => query is { Name: nameof(ModelDb.Power), GenericArguments.Count: 1 })
            ?.GenericArguments[0] is { } made ? PowerType(made)?.Name : null,
        "PowerCmd.Remove" => RemovedPower(step) is var (removed, _) ? PowerType(removed)?.Name : null,
        _ => null,
    };

    /// <summary>
    /// The projection follows what this power does (decision #603): the simulator holds it (a model on its hooks, or other code that checks for it), and
    /// it isn't one reviewed as acting outside what the projection follows (LeftOutNotFollowed).
    /// </summary>
    internal static bool ProjectionFollows(string power) =>
        !LeftOutNotFollowed.ContainsKey(power) && (SimModels.Has(power) || ReadModels.CheckedByOtherCode.Contains(power));

    /// <summary>
    /// Why the projection can't follow a move past its enemies' turn's end (decision #603): one of its steps that can't be built (MoveGaps) gives or
    /// takes a power the projection follows (ProjectionFollows), adds a creature, or stuns another; null when none does. Read once per move.
    /// </summary>
    internal static string? LeftOutFollowed(Type owner, string move, Type monster) => LeftOutByMove.GetOrAdd((owner, move, monster), key =>
    {
        try
        {
            foreach (var (step, gap) in MoveGaps(ModelPrograms.Of(key.Owner, key.Move), key.Monster))
            {
                var power = StepPower(step);
                if (power != null && ProjectionFollows(power) || step.Command.FullName is "CreatureCmd.Add" or "CreatureCmd.Stun")
                    return $"{key.Monster.Name}'s {key.Move} leaves out {(power != null ? $"its {power}" : step.Command.FullName)} ({gap}), which the projection would follow";
            }
            return null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException or NullReferenceException)
        {
            return $"{key.Monster.Name}'s {key.Move}'s steps couldn't be read";
        }
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Owner, string Move, Type Monster), string?> LeftOutByMove = new();

    /// <summary>
    /// The translated commands a move's step is built from on its own (MoveStep): every one but the attack (placed against its intent: AttackPlacementGap)
    /// and the add (its own gaps: MoveSpawnGap), and a move a hook sets (SetMoveImmediate: a hook's step, decision #427). Each one that can't be built is a
    /// named gap of MoveGaps, never a silent skip.
    /// </summary>
    internal static readonly IReadOnlySet<string> StepCommands = MoveCommandsTranslated.Keys.Where(command => command is not ("DamageCmd.Attack" or "CreatureCmd.Add" or "MonsterModel.SetMoveImmediate")).ToHashSet(StringComparer.Ordinal);

    /// <summary>A stun given its own creature (base.Creature): the only stun the enemy turn builds (MoveStunAction).</summary>
    private static bool StunsItself(CommandStep stun) =>
        stun.Values.Count > 0 && StepValues.Unstored(stun.Values[0]) is QueryValue { Name: nameof(MonsterModel.Creature), Of: NamedValue { Name: "this" } };

    /// <summary>CreatureCmd.Kill on its creature not being dead yet (Gas Bomb's !base.Creature.IsDead): the kill is of a living creature only, so the test is its own.</summary>
    private static bool IsGuardedKill(CommandStep kill) =>
        kill.Command.FullName == "CreatureCmd.Kill" && kill.Values.Count > 0 && kill.Condition is { Terms: [[{ Test: QueryValue { Name: "IsDead", Of: { } dying }, Holds: false }]] }
        && dying.ToString() == kill.Values[0].ToString();

    /// <summary>
    /// The power PowerCmd.Remove takes off and the value naming whom from: its type argument and its first argument, or the GetPower&lt;T&gt;() it's given and
    /// that call's creature (Slumbering Beetle's Plating). Null for a power it isn't told the class of (one a loop goes over).
    /// </summary>
    private static (string Power, ProgramValue Holder)? RemovedPower(CommandStep remove)
    {
        if (remove.Command.GenericArguments is [var named] && remove.Values.Count > 0) return (named, remove.Values[0]);
        if (remove.Values.Count > 0 && StepValues.Unstored(remove.Values[0]) is QueryValue { Name: "GetPower", GenericArguments: [var fetched], Of: { } receiver }) return (fetched, receiver);
        return null;
    }

    /// <summary>
    /// The powers a condition tests (HasPower, GetPowerAmount): a step of the move that applies one before the test is asked as the move starts. A test of a
    /// number of its own is asked as the step runs (OnItsState: its stores run first, as in the game).
    /// </summary>
    private static HashSet<string> TestedPowers(ProgramCondition condition) => condition.Literals.SelectMany(literal => literal.Test.Parts()).OfType<QueryValue>()
        .Where(part => part.Name is "HasPower" or "GetPowerAmount" or "GetPower" or "OfType").SelectMany(part => part.GenericArguments).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Every test of the condition is fixed for the fight, of its powers, or of a number of its own its rules count (decision #607: MoveConditions.CounterKeys,
    /// Test Subject's Respawns), which the move's own stores keep as it runs (MoveStoreAction, in every run): asked as the step runs, it reads what an earlier
    /// store of the move left, as the game's code does (Respawns++, then its switch on it).
    /// </summary>
    private static bool OnItsState(ProgramCondition condition, Type monster) =>
        condition.Literals.Any(literal => !FixedForTheFight(literal.Test))
        && condition.Literals.All(literal => FixedForTheFight(literal.Test) || OnAPower(literal.Test) || OnItsCounter(literal.Test, monster));

    private static bool OnAPower(ProgramValue test) => test.Parts().Any(part => part is QueryValue { Name: "HasPower" or "GetPowerAmount" or "GetPower" }
        || part is QueryValue { Name: "OfType", Arguments: [QueryValue { Name: "Powers" }] });

    /// <summary>A comparison of a number of its own its rules count (MoveConditions.CounterKeys) with another value: what the move's counter stores keep.</summary>
    private static bool OnItsCounter(ProgramValue test, Type monster) =>
        test is CompareValue compare && (IsCounter(compare.Left, monster) || IsCounter(compare.Right, monster));

    private static bool IsCounter(ProgramValue value, Type monster) =>
        MoveConditions.CounterKey(monster, value) is { } key && MoveConditions.CounterKeys(monster).Contains(key);

    /// <summary>
    /// The condition with each local holding a number of its own its rules count, read after every store the move makes to it (the stores' offsets before the
    /// local's: Test Subject's switch (Respawns) after its Respawns++, decision #607), as that number itself: asked as the step runs, the simulated monster's
    /// field holds what the local read, its stores having run first (MoveStoreAction). Any other local stays as it is.
    /// </summary>
    private static ProgramCondition CountersAsRead(ProgramCondition condition, ModelProgram program, Type monster) =>
        condition.Map(value => value is StoredValue { Value: QueryValue own } local && IsCounter(own, monster)
            && program.All().OfType<StoreStep>().Where(store => store.Field == own.Name).All(store => store.Offset < local.Offset) ? own : null);

    /// <summary>
    /// The class's canonical monster, what a scan asks a move's conditions of; for an abstract class the moves are declared on (DecimillipedeSegment), the
    /// first class built on it, by name (decision #749: the code asked is the abstract class's, the same for each). Null where none can be made.
    /// </summary>
    private static MonsterModel? SafeCanonical(Type monster)
    {
        try
        {
            if (!monster.IsAbstract) return CanonicalMonster(monster);
            var built = monster.Assembly.GetTypes().Where(type => !type.IsAbstract && monster.IsAssignableFrom(type)).OrderBy(type => type.Name, StringComparer.Ordinal).FirstOrDefault();
            return built == null ? null : CanonicalMonster(built);
        }
        catch { return null; }
    }

    /// <summary>
    /// Why a move's CreatureCmd.Add (outside a loop and an if) isn't followed (MoveStepGaps), or null when it is: a monster its type argument names,
    /// on a condition that's fixed for the fight (its every test a call on the live fight whose code there returns a constant: IsLiveCombat), whose
    /// creature nothing later in the move uses.
    /// </summary>
    internal static string? MoveSpawnGap(CommandStep add, ModelProgram program)
    {
        if (add.Command.GenericArguments.Count != 1 && (add.Values.Count == 0 || PickOf(add.Values[0]) == null)) return "a monster picked";
        // A test of the encounter's free slots (decision #416: Call for Backup's room for a rat) is asked of the state as the step runs.
        // So is its own death (decision #760: Fabricator's SpawnBot, after its own attack).
        if (add.Condition != null && add.Condition.Literals.Any(literal => !FixedForTheFight(literal.Test) && !MoveConditions.IsAskedAsTheStepRuns(literal.Test))) return "a test a play can change";
        // Its creature used later in the move: only a power applied to it (decision #379: Fabricator's Minion) is followed, as it joins.
        if (program.All().Any(step => step != add && StepParts(step).Any(part => part is ResultValue { Command: "CreatureCmd.Add" })
            && (step is not CommandStep apply || AddedBy(apply, program) is not { } made || ReferenceEquals(made, add) && AfterJoinGap(apply, add) != null))) return "used once joined";
        return null;
    }

    /// <summary>
    /// The CreatureCmd.Add whose creature a PowerCmd.Apply targets (its second argument an add's result: the last add before it in the program),
    /// or null for an apply on anything else.
    /// </summary>
    private static CommandStep? AddedBy(CommandStep apply, ModelProgram program)
    {
        if (apply.Command.FullName != "PowerCmd.Apply" || apply.Values.Count < 2
            || apply.Values[1].Parts().OfType<ResultValue>().FirstOrDefault(result => result.Command == "CreatureCmd.Add") is not { } result) return null;
        // In the program's order (a method called twice, as Fabricator's SpawnBot, has the same code offsets each time): the last add before it.
        CommandStep? last = null;
        foreach (var step in program.All())
        {
            if (ReferenceEquals(step, apply)) return last;
            if (step is CommandStep { Command.FullName: "CreatureCmd.Add" } add) last = add;
        }
        return null;
    }

    /// <summary>
    /// The power <paramref name="apply"/> lands on the creature its move adds, on the add's own test (decision #846: Ovicopter's Minion on each egg it lays
    /// on a free slot): it's followed as that creature joins (AfterJoinGap), on the same condition, and the add is the move's only one. It lands just where
    /// the move adds a creature, so a projection that follows the move (ProjectedHits.CreaturesAdded) answers it.
    /// </summary>
    internal static bool LandsWithItsCreature(CommandStep apply, ModelProgram program) =>
        AddedBy(apply, program) is { } add && AfterJoinGap(apply, add) == null
        && string.Equals(apply.Condition?.ToString(), add.Condition?.ToString(), StringComparison.Ordinal)
        && program.All().OfType<CommandStep>().Count(step => step.Command.FullName == "CreatureCmd.Add") == 1;

    /// <summary>
    /// Why a power on an added creature (AddedBy) can't be followed as it joins, or null: a power its type argument names, a constant amount, the
    /// summoner applying it, its condition fixed for the fight or the same as its <paramref name="add"/>'s (Ovicopter's Minion on the egg it lays on the
    /// same free-slot test, decision #592: it lands where the egg joined).
    /// </summary>
    private static string? AfterJoinGap(CommandStep apply, CommandStep add)
    {
        if (apply.Command.GenericArguments is not [var power] || PowerType(power) == null) return "a power made first";
        if (apply.Values.Count < 4 || apply.Values[2] is not (ConstantValue or NamedValue { Name: "Decimal.One" or "Decimal.Zero" or "Decimal.MinusOne" })) return "an amount not read";
        if (apply.Values[3] is not QueryValue { Name: nameof(MonsterModel.Creature), Of: NamedValue { Name: "this" } }) return "another applier";
        if (apply.Condition != null && apply.Condition.Literals.Any(literal => !FixedForTheFight(literal.Test))
            && !string.Equals(apply.Condition.ToString(), add.Condition?.ToString(), StringComparison.Ordinal)) return "a test a play can change";
        return null;
    }

    /// <summary>The most rounds a move's counter loop is built for (CountedBound): past it, a gap.</summary>
    private const int MaxCountedRounds = 10;

    /// <summary>
    /// A counter loop's bound (decision #592: for (i = 0; i &lt; n; i++), its counter from 0 by one, n a constant or a number of its own monster's, this.BloatAmount),
    /// compared by &lt; or &lt;=: the rounds are n (or n + 1) as the move is read. Null for any other loop.
    /// </summary>
    internal static CompareValue? CountedBound(LoopStep loop) =>
        loop.Items == null && loop.Counter is { CountsFromZeroByOne: true }
        && loop.While is { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] }
        && bound.Right is ConstantValue or QueryValue { IsProperty: true, Of: NamedValue { Name: "this" }, Arguments.Count: 0 }
            ? bound : null;

    /// <summary>
    /// A creature a move picks at random to add (decision #379), read from CreatureCmd.Add's monster: <c>rng.NextItem(ToList(Where(Set, m =&gt; m !=
    /// this.Field)))</c>.ToMutable() (the Where optional), its set a static field of models on a monster's class: the set's monster classes and the field
    /// it leaves out (null: none). Null for any other monster.
    /// </summary>
    internal static (IReadOnlyList<Type> Options, string? Field)? PickOf(ProgramValue monster)
    {
        // A value stored first (the field's store: _lastSpawned = NextItem(...)) is what was stored.
        static ProgramValue? Stored(ProgramValue? value) => value is StoredValue stored ? Stored(stored.Value) : value;
        if (Stored(monster) is not QueryValue { Name: "ToMutable", Of: var picked } || Stored(picked) is not QueryValue { Name: "NextItem", Arguments: [var nextOf] }) return null;
        var items = Stored(nextOf);
        if (items is QueryValue { Name: "ToList", Arguments: [var listed] }) items = Stored(listed);
        string? field = null;
        if (items is QueryValue { Name: "Where", Arguments: [var whereOf, LambdaValue lambda] })
        {
            var set = Stored(whereOf);
            if (lambda.Body.Terms is not [[{ Test: CompareValue compare } literal]]) return null;
            var excludes = compare.Operator == Comparison.NotEqual ? literal.Holds : compare.Operator == Comparison.Equal && !literal.Holds;
            var (parameter, other) = compare.Left is ParameterValue ? (compare.Left, compare.Right) : (compare.Right, compare.Left);
            if (!excludes || parameter is not ParameterValue || other is not QueryValue { Of: NamedValue { Name: "this" }, Arguments.Count: 0 } read) return null;
            field = read.Name;
            items = set;
        }
        // The set: a static field on a monster's class (Fabricator.aggroSpawns), as the reader names a static field.
        if (items is not NamedValue { Name: var named } || named.LastIndexOf('.') is var dot && dot <= 0 || MonsterType(named[..dot]) is not { } owner) return null;
        const System.Reflection.BindingFlags statics = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var value = owner.GetField(named[(dot + 1)..], statics)?.GetValue(null) ?? owner.GetProperty(named[(dot + 1)..], statics)?.GetValue(null);
        if (value is not IEnumerable<MonsterModel> models) return null;
        var options = models.Select(model => model.GetType()).ToList();
        return options.Count == 0 ? null : (options, field);
    }

    /// <summary>The values a step is given (a command's arguments, a store's value), each with its parts.</summary>
    private static IEnumerable<ProgramValue> StepParts(ProgramStep step) => step switch
    {
        CommandStep command => command.Values.SelectMany(value => value.Parts()),
        StoreStep store => store.Value.Parts(),
        _ => Array.Empty<ProgramValue>(),
    };

    /// <summary>
    /// A test that's the same for the whole fight: a call with no arguments on the fight (this.CombatState.X()) whose code on the live fight's class
    /// returns a constant (CombatState.IsLiveCombat: true; other combat states, a preview's, answer otherwise).
    /// </summary>
    private static bool FixedForTheFight(ProgramValue test) => FixedForTheFightHolds(test) != null;

    /// <summary>
    /// What a test that's the same for the whole fight (FixedForTheFight) answers on the live fight: the constant its code on the live fight's class returns
    /// (CombatState.IsLiveCombat: true). Null for any other test. What a class's model with no fight (the scans' canonical monster) can't work out itself:
    /// decision #749.
    /// </summary>
    internal static bool? FixedForTheFightHolds(ProgramValue test)
    {
        if (test is not QueryValue { IsProperty: false, Arguments.Count: 0, Of: QueryValue { Name: "CombatState", Of: NamedValue { Name: "this" } } } call) return null;
        var method = typeof(CombatState).GetMethod(call.Name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public, Type.EmptyTypes);
        if (method == null) return null;
        try
        {
            return FixedAnswers.GetOrAdd(method, read => StepValues.Unstored(ProgramReader.ReadReturnedValue(typeof(CombatState), read, RuntimeCode.Read)) is ConstantValue { Value: var value } ? value != 0 : null);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Each fixed test's answer on the live fight's class, read once.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.MethodInfo, bool?> FixedAnswers = new();

    /// <summary>
    /// Why a move's attacks can't be placed against its intent (one unconditional attack step for each attack intent, none in a loop), or null
    /// when they can: such a move stays its intent's hits alone.
    /// </summary>
    internal static string? AttackPlacementGap(ModelProgram program, int attackIntents)
    {
        var attacks = program.Steps.OfType<CommandStep>().Where(command => command.Command.FullName == "DamageCmd.Attack").ToList();
        if (program.All().OfType<CommandStep>().Count(command => command.Command.FullName == "DamageCmd.Attack") != attacks.Count) return "an attack in a loop";
        if (attacks.Any(attack => attack.Condition != null)) return "an attack on a condition";
        return attacks.Count != attackIntents ? $"{attacks.Count} attacks, {attackIntents} attack intents" : null;
    }

    /// <summary>What a move's steps are worked out against: the monster (its "this"), its program, and the fight's creatures.</summary>
    private sealed record MoveContext(ModelProgram Program, ProgramBoard Board, Func<Creature, int?> IdOf, ICombatState Combat,
        IReadOnlyList<Creature> Players, List<string> Gaps, MoveState Move);

    /// <summary>One step's actions (a loop's body once for each creature it goes over); a step that can't be built adds its gap and none.</summary>
    private static IEnumerable<SimAction> MoveStep(ProgramStep step, MoveContext context, Creature? each)
    {
        // A store to a property of its own monster that one of its attack intents' damage is (decision #337): kept for the projection's later turns.
        if (step is StoreStep store && context.Board.Self is MonsterModel owner && DamageFieldKey(owner.GetType(), store.Field) is { } key
            && DamageFields(owner).Contains(key))
            return new SimAction[] { MoveStoreOf(store, key, context) };
        // A store to a number of its own its move rules ask (decision #411: Two-Tailed Rat's TurnsUntilSummonable--), kept the same way.
        if (step is StoreStep counted && each == null && context.Board.Self is MonsterModel counting && DamageFieldKey(counting.GetType(), counted.Field) is { } counter
            && MoveConditions.CounterKeys(counting.GetType()).Contains(counter))
            return new SimAction[] { CounterStore(counted, counter, context) };
        // CreatureCmd.Stun of its own creature (Bowlbug Rock's Headbutt when off balance), on its condition as the simulator asks it of the monster's own
        // state (MoveConditions.OfStep: decision #271); a condition it can't ask is a gap.
        if (step is CommandStep { Command.FullName: "CreatureCmd.Stun" } stun && stun.Values.Count > 0 && each == null
            && context.Board.Self is MonsterModel monster && Value(stun.Values[0], context, each) is Creature stunned && ReferenceEquals(stunned, monster.Creature))
        {
            var stunAction = new MoveStunAction(StunnedAs(monster, stun, context.Move));            if (step.Condition == null) return new SimAction[] { stunAction };
            if (MoveConditions.OfStep(monster, step.Condition) is { } when) return new SimAction[] { new WhenAction(when, new SimAction[] { stunAction }) };
            context.Gaps.Add("on a condition");
            return Array.Empty<SimAction>();
        }
        // CreatureCmd.Add<T> outside a loop (decision #376): the monster joins, read as a death's spawn is; one it can't read (MoveSpawnGap) isn't followed.
        if (step is CommandStep { Command.FullName: "CreatureCmd.Add" } add && each == null) return MoveSpawn(add, context);
        // A power on the creature an add just made (decision #379): the add's own action applies it as it joins (MoveSpawnAction.AfterJoin).
        if (step is CommandStep { Command.FullName: "PowerCmd.Apply" } onAdded && each == null && AddedBy(onAdded, context.Program) is { } made
            && MoveSpawnGap(made, context.Program) == null && AfterJoinGap(onAdded, made) == null) return Array.Empty<SimAction>();
        // A ForEach over the side's monsters of a class setting a number of their own on each (decision #416: Call for Backup's every rat's count), on a
        // condition fixed for the fight that holds (IsLiveCombat) or none.
        if (step is LoopStep { Body: [StoreStep { Field: var itemField } itemStore] } eachLoop && each == null && itemField.StartsWith(ProgramReader.ItemPrefix, StringComparison.Ordinal)
            && (eachLoop.Condition == null || eachLoop.Condition.Literals.All(literal => FixedForTheFight(literal.Test)) && ProgramEvaluator.Holds(eachLoop.Condition, context.Board, context.Program) == true)
            && context.Board.Self is MonsterModel setter && CounterOfEach(eachLoop, itemStore, setter.GetType()) is { } counterOfEach)
            return new SimAction[] { counterOfEach };
        // CreatureCmd.Kill on its creature not being dead yet (Gas Bomb's !base.Creature.IsDead): the kill is of a living creature only (KillEach), so the
        // test is the kill's own (decision #417).
        if (step is CommandStep guardedKill && IsGuardedKill(guardedKill))
            return MoveKill(guardedKill with { Condition = null }, context, each);
        // A store to one of its own powers' state a read model keeps (decision #607: Adaptable's DoRevive, isReviving false), through the power's method,
        // on its condition as the step runs; one that can't be built is a gap (PowerStoreGap), never dropped.
        // A store to its own data in the code of a move a power makes (Illusion's ReviveMove: isReviving = false), a field its read model keeps: that
        // power's state on the creature making the move.
        if (step is StoreStep ownStore && each == null && ownStore.Condition == null && context.Board.Self is PowerModel performing
            && ownStore.Field.StartsWith(ProgramReader.OwnDataPrefix, StringComparison.Ordinal) && SimModels.Get(performing.GetType().Name) is ReadModel performer
            && performer.OwnFields.Any(own => own.Field == ownStore.Field) && StepValues.Unstored(ownStore.Value) is ConstantValue { Value: var ownValue })
            return new SimAction[] { new MovePowerFieldAction(PowerId.Of(performing.GetType().Name), performer.FieldKey(ownStore.Field), (int)ownValue) };
        if (step is StoreStep powerStore && PowerStoreTarget(powerStore) != null)
        {
            if (each != null || context.Board.Self is not MonsterModel storer || PowerStore(powerStore, storer) is not { } stored)
                return Gap("a power's state", context);
            return new[] { stored };
        }
        if (step.Condition != null)
        {
            // A step on a condition of the monster's own state (Plow's Strength while it still has Plow: this.Creature.HasPower<PlowPower>()),
            // asked as its stun's is (MoveConditions.OfStep): the projection's later turns carry what it gives (2.0.0's audit: the next Plow hit 2 more).
            if (step is CommandStep { Command.FullName: var conditioned } && StepCommands.Contains(conditioned) && each == null && context.Board.Self is MonsterModel self
                && CountersAsRead(step.Condition, context.Program, self.GetType()) is var condition && OnItsState(condition, self.GetType()) && MoveConditions.OfStep(self, condition) is { } asked)
            {
                var gapsBefore = context.Gaps.Count;
                var then = MoveStep(step with { Condition = null }, context, each).ToList();
                // The code tested it before an earlier step of the move applied a power it tests (Pheromone Spit's hive, then its Strength by the hive it
                // had: decision #400): asked as the move starts.
                var tested = TestedPowers(condition);
                var changedFirst = context.Program.All().OfType<CommandStep>().Any(earlier => earlier.Offset < step.Offset
                    && earlier.Command is { FullName: "PowerCmd.Apply", GenericArguments: [var applied] } && tested.Contains(applied));
                if (context.Gaps.Count == gapsBefore) return then.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new WhenAction(asked, then) { AskedAtMoveStart = changedFirst } };
                return Array.Empty<SimAction>();
            }
            if (step is CommandStep { Command.FullName: var skipped } && StepCommands.Contains(skipped) || step is LoopStep) context.Gaps.Add("on a condition");
            return Array.Empty<SimAction>();
        }
        // A counter loop (for (i = 0; i < n; i++), decision #592: Living Fog's Gas Bombs, Ovicopter's eggs): its body once a round, n read on the board as
        // the move is (a constant, or a number of its own no code of the game writes: EnemyMoveTests), each round's steps on their own tests as they run.
        if (step is LoopStep { Condition: null } countedLoop && CountedBound(countedLoop) is { } bound)
        {
            if (Number(ProgramEvaluator.Value(bound.Right, context.Board, context.Program)) is not { } most) return Gap("unread value", context);
            var rounds = (int)most + (bound.Operator == Comparison.LessOrEqual ? 1 : 0);
            if (rounds > MaxCountedRounds) return Gap("unread value", context);
            var actions = new List<SimAction>();
            for (var round = 0; round < rounds; round++)
                foreach (var inner in countedLoop.Body) actions.AddRange(MoveStep(inner, context, each));
            return actions;
        }
        // A loop taking off a creature every power its filter lets through (decision #423: Tough Egg's hatch): as the step runs, so a power a play put
        // on it goes too; a filter testing more than a power's class is a gap.
        if (step is LoopStep removing && PowersRemovedEach(removing) is var (holder, kept))
        {
            if (kept == null || Creatures(Value(holder, context, each)) is not { } holders) return Gap("unread value", context);
            var ids = holders.Select(context.IdOf).OfType<int>().ToList();
            return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveRemovePowersAction(kept, ids) };
        }
        if (step is LoopStep loop)
        {
            if (loop.Items is not { } items || Value(items, context, each) is not IEnumerable<object?> over)
            {
                if (loop.Body.Any(inner => inner is CommandStep { Command.FullName: var inLoop } && StepCommands.Contains(inLoop))) context.Gaps.Add("unread value");
                return Array.Empty<SimAction>();
            }
            var actions = new List<SimAction>();
            foreach (var item in over.ToList())
                foreach (var inner in loop.Body) actions.AddRange(MoveStep(inner, context, item as Creature));
            return actions;
        }
        if (step is not CommandStep command) return Array.Empty<SimAction>();
        return command.Command.FullName switch
        {
            "PowerCmd.Apply" => MovePower(command, context, each),
            "CreatureCmd.GainBlock" => MoveBlock(command, context, each),
            "CreatureCmd.Heal" => MoveHeal(command, context, each),
            "CreatureCmd.SetMaxHp" or "CreatureCmd.SetMaxAndCurrentHp" => MoveSetHp(command, context, each),
            "CreatureCmd.Kill" => MoveKill(command, context, each),
            "CreatureCmd.Escape" => MoveEscape(command, context, each),
            "PowerCmd.Remove" => MoveRemovePower(command, context, each),
            "CreatureCmd.Stun" => Gap("another creature stunned", context),
            _ => Array.Empty<SimAction>(),
        };
    }

    /// <summary>A step that can't be built: its gap, and no action.</summary>
    private static IEnumerable<SimAction> Gap(string gap, MoveContext context)
    {
        context.Gaps.Add(gap);
        return Array.Empty<SimAction>();
    }

    /// <summary>The simulator ids of the creatures a command's first argument names (a creature, a list of them), or null where it can't be read.</summary>
    private static List<int>? TargetIds(CommandStep command, MoveContext context, Creature? each) =>
        command.Values.Count > 0 && Creatures(Value(command.Values[0], context, each)) is { } creatures ? creatures.Select(context.IdOf).OfType<int>().ToList() : null;

    /// <summary>CreatureCmd.Heal(creature, amount): MoveHealAction, the amount worked out on the board (Knowledge Demon's 30 for each player).</summary>
    private static IEnumerable<SimAction> MoveHeal(CommandStep command, MoveContext context, Creature? each)
    {
        // A heal of what the creature healed lacks of its max HP (Illusion's revive: CreatureCmd.Heal(base.Owner, base.Owner.MaxHp - base.Owner.CurrentHp)): worked
        // out as the step runs, on the HP it has then (MoveHealAction.ToMax), not on the board's.
        if (TargetIds(command, context, each) is { Count: > 0 } healedIds && command.Values.Count >= 2 && HealsToMax(command))
            return new SimAction[] { new MoveHealAction(Amount: 0, healedIds) { ToMax = true } };
        if (TargetIds(command, context, each) is not { } ids || command.Values.Count < 2 || HpNumber(command.Values[1], context, each) is not { } amount)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveHealAction((int)amount, ids) };
    }

    /// <summary>A heal whose amount is its creature's MaxHp less its CurrentHp (the creature the heal names, read the same way both times).</summary>
    private static bool HealsToMax(CommandStep command) =>
        StepValues.Unstored(command.Values[1]) is ArithmeticValue { Operator: "sub", Left: QueryValue { Name: "MaxHp", Of: { } maxOf }, Right: QueryValue { Name: "CurrentHp", Of: { } currentOf } }
        && StepValues.Unstored(command.Values[0]) is { } healed && maxOf.ToString() == healed.ToString() && currentOf.ToString() == healed.ToString();

    /// <summary>CreatureCmd.SetMaxHp(creature, amount) and SetMaxAndCurrentHp: MoveSetHpAction, the amount worked out on the board.</summary>
    private static IEnumerable<SimAction> MoveSetHp(CommandStep command, MoveContext context, Creature? each)
    {
        if (TargetIds(command, context, each) is { } rolledFor && command.Values.Count >= 2 && RolledHp(command.Values[1], context, each) is { } rolled)
            return rolledFor.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveSetHpAction(rolled.Min(), rolledFor, Current: command.Command.Name == "SetMaxAndCurrentHp") { Rolled = rolled } };
        if (TargetIds(command, context, each) is not { } ids || command.Values.Count < 2 || HpNumber(command.Values[1], context, each) is not { } amount)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveSetHpAction((int)Math.Min(amount, 999999999m), ids, Current: command.Command.Name == "SetMaxAndCurrentHp") };
    }

    /// <summary>
    /// An HP a roll gives (decision #592: Tough Egg's hatch, Creature.ScaleHpForMultiplayer(RunRng.Niche.NextInt(HatchlingMinHp, HatchlingMaxHp + 1), encounter,
    /// players, act)): every value between its bounds, read on the board, each scaled for the fight's players as a creature's starting HP is (Spawn); never
    /// the roll. Null for any other value, or bounds it can't read.
    /// </summary>
    private static List<int>? RolledHp(ProgramValue hp, MoveContext context, Creature? each)
    {
        var value = StepValues.Unstored(hp);
        var scaled = false;
        if (value is QueryValue { Name: "ScaleHpForMultiplayer", Arguments: [var unscaled, ..] })
        {
            value = StepValues.Unstored(unscaled);
            scaled = true;
        }
        if (value is not QueryValue { Name: "NextInt", Arguments: [var least, var pastMost], Of: not null }
            || Number(Value(least, context, each)) is not { } low || Number(Value(pastMost, context, each)) is not { } high || high <= low || high - low > 100) return null;
        var players = context.Combat.Players.Count;
        var act = context.Combat.RunState.CurrentActIndex;
        return Enumerable.Range((int)low, (int)(high - low)).Select(roll => !scaled || players == 1 ? roll : (int)Creature.ScaleHpForMultiplayer(roll, context.Combat.Encounter, players, act)).ToList();
    }

    /// <summary>
    /// An HP a move heals or sets, worked out on the board: a number, or one scaled for the fight's players as a creature's starting HP is (decision #607: Test
    /// Subject's Revive, Creature.ScaleHpForMultiplayer(SecondFormHp, encounter, players, act)). Null where it can't be read.
    /// </summary>
    private static decimal? HpNumber(ProgramValue hp, MoveContext context, Creature? each)
    {
        if (StepValues.Unstored(hp) is not QueryValue { Name: "ScaleHpForMultiplayer", Arguments: [var unscaled, ..] }) return Number(Value(hp, context, each));
        if (Number(Value(unscaled, context, each)) is not { } amount) return null;
        var players = context.Combat.Players.Count;
        return players == 1 ? amount : Creature.ScaleHpForMultiplayer(amount, context.Combat.Encounter, players, context.Combat.RunState.CurrentActIndex);
    }

    /// <summary>CreatureCmd.Kill(creature or creatures): MoveKillAction.</summary>
    private static IEnumerable<SimAction> MoveKill(CommandStep command, MoveContext context, Creature? each)
    {
        if (TargetIds(command, context, each) is not { } ids)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveKillAction(ids) };
    }

    /// <summary>CreatureCmd.Escape(creature): MoveEscapeAction.</summary>
    private static IEnumerable<SimAction> MoveEscape(CommandStep command, MoveContext context, Creature? each)
    {
        if (TargetIds(command, context, each) is not { } ids)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveEscapeAction(ids) };
    }

    /// <summary>
    /// PowerCmd.Remove&lt;T&gt;(creature), or PowerCmd.Remove(power) of a creature's GetPower&lt;T&gt;() (Slumbering Beetle's Plating): MoveRemovePowerAction of
    /// T off that creature. A power it isn't told the class of (Tough Egg's loop over its powers) is a gap.
    /// </summary>
    private static IEnumerable<SimAction> MoveRemovePower(CommandStep command, MoveContext context, Creature? each)
    {
        var removed = RemovedPower(command);
        var powerType = removed is { Power: var powerName } ? PowerType(powerName) : null;
        if (powerType == null || removed is not { Holder: var holder } || Creatures(Value(holder, context, each)) is not { } creatures)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        var ids = creatures.Select(context.IdOf).OfType<int>().ToList();
        return ids.Count == 0 ? Array.Empty<SimAction>() : new SimAction[] { new MoveRemovePowerAction(PowerId.Of(powerType.Name), ids) };
    }

    /// <summary>
    /// The power and the key among its holder's fields of a move's store to a power's own state (a power's method the move calls, read as its steps: decision
    /// #420, "Power.AdaptablePower.Data.isReviving"), where a read model keeps that state (its OwnFields: what its hooks read or store); null for any other
    /// store, or one no model reads (nothing the simulator runs would see it).
    /// </summary>
    internal static (PowerId Power, string Key)? PowerStoreTarget(StoreStep store)
    {
        if (!store.Field.StartsWith(ProgramReader.OwnPowerPrefix, StringComparison.Ordinal)) return null;
        var rest = store.Field[ProgramReader.OwnPowerPrefix.Length..];
        var dot = rest.IndexOf('.');
        if (dot <= 0 || SimModels.Get(rest[..dot]) is not ReadModel read) return null;
        var field = rest[(dot + 1)..];
        return read.OwnFields.Any(own => own.Field == field) ? (PowerId.Of(rest[..dot]), read.FieldKey(field)) : null;
    }

    /// <summary>
    /// A move's store to one of its own powers' state a read model keeps (PowerStoreTarget, decision #607): the power's method called on its own creature's
    /// GetPower&lt;T&gt;() (the store's condition names it: Adaptable's ?.DoRevive(), Reattach's AreAllOtherSegmentsDead), a number the code holds, on its condition
    /// asked of its own state as the step runs (MoveConditions.OfStep: its holding the power, its other segments living). Null where it can't be built.
    /// </summary>
    private static SimAction? PowerStore(StoreStep store, MonsterModel monster)
    {
        if (PowerStoreTarget(store) is not var (power, key) || store.Condition is not { } condition) return null;
        // On its own creature's power: the call's receiver, this.Creature.GetPower<T>(), named by its condition (its null test, or a test of what it gives).
        if (!condition.Literals.Any(literal => literal.Test.Parts().Any(part =>
                part is QueryValue { Name: "GetPower", GenericArguments: [var named], Of: QueryValue { Name: nameof(MonsterModel.Creature), Of: NamedValue { Name: "this" } } } && named == power.Name)))
            return null;
        if (StepValues.Unstored(store.Value) is not ConstantValue { Value: var value }) return null;
        if (MoveConditions.OfStep(monster, condition) is not { } asked) return null;
        return new WhenAction(asked, new SimAction[] { new MovePowerFieldAction(power, key, (int)value) });
    }

    /// <summary>
    /// Why a move's store to one of its powers' state a read model keeps can't be built (PowerStore), or null when it is or no model keeps it: the scan holds
    /// each to a reviewed list (LeftOutStepTests), so none is left out silently.
    /// </summary>
    internal static string? PowerStoreGap(StoreStep store, ModelProgram program, Type monster)
    {
        if (PowerStoreTarget(store) == null) return null;
        if (!program.Steps.Contains(store)) return "a power's state, in a loop";
        return SafeCanonical(monster) is { } canonical && PowerStore(store, canonical) != null ? null : "a power's state";
    }

    /// <summary>
    /// A loop taking off a creature each of its powers a filter lets through (decision #423: Tough Egg's hatch, foreach over
    /// ToList(Where(base.Creature.Powers, p =&gt; !(p is MinionPower) &amp;&amp; !(p is ImpaledPower))), its body PowerCmd.Remove(item) alone): whose powers, and the
    /// game's power classes the filter (its lambda read as a test of its item's class: LambdaValue.Applied) lets through none of. Its Kept null where the
    /// filter tests anything but its item's class; null for any other loop.
    /// </summary>
    internal static (ProgramValue Holder, IReadOnlyList<PowerId>? Kept)? PowersRemovedEach(LoopStep loop)
    {
        var items = loop.Items == null ? null : StepValues.Unstored(loop.Items);
        if (items is QueryValue { Name: "ToList", Arguments: [var listed] }) items = StepValues.Unstored(listed);
        if (items is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [QueryValue { Name: "Powers", Of: { } holder }, LambdaValue filter] }) return null;
        if (loop.Body is not [CommandStep { Command.FullName: "PowerCmd.Remove", Command.GenericArguments.Count: 0, Values: [var removed] } remove]
            || remove.Condition != null || !StepValues.IsEach(StepValues.Unstored(removed))) return null;
        return (holder, KeptBy(filter));
    }

    /// <summary>The game's power classes a filter of a power's class lets through none of (KeptBy), by the filter's text.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<PowerId>?> KeptByFilter = new(StringComparer.Ordinal);

    /// <summary>
    /// The game's power classes <paramref name="filter"/> doesn't hold for, each asked as its item's class (p is T, p is T == null, in ands and ors);
    /// null where it tests anything else of its item.
    /// </summary>
    private static IReadOnlyList<PowerId>? KeptBy(LambdaValue filter) => KeptByFilter.GetOrAdd(filter.ToString(), filterText =>
    {
        var test = filter.Applied(LambdaValue.Item);
        // Each test is of the item's class: x is T, or that compared with null.
        static string? ClassTested(ProgramValue value, out bool isIt)
        {
            isIt = true;
            if (value is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Right: NullValue } compare)
            {
                isIt = compare.Operator == Comparison.NotEqual;
                value = compare.Left;
            }
            return value is QueryValue { Name: "is", Type: var tested, Of: NamedValue { Name: LambdaValue.ItemName } } ? tested : null;
        }
        if (test.Literals.Any(literal => ClassTested(literal.Test, out _) == null)) return null;
        var kept = new List<PowerId>();
        foreach (var power in typeof(PowerModel).Assembly.GetTypes().Where(type => !type.IsAbstract && typeof(PowerModel).IsAssignableFrom(type)).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var holds = test.Terms.Any(term => term.All(literal =>
            {
                var tested = ClassTested(literal.Test, out var isIt);
                var isOf = false;
                for (var type = power; type != null && !isOf; type = type.BaseType) isOf = type.Name == tested;
                return isOf == isIt == literal.Holds;
            }));
            if (!holds) kept.Add(PowerId.Of(power.Name));
        }
        return kept;
    });

    /// <summary>
    /// A ForEach over the side's monsters of a class (OfType&lt;T&gt; of the fight's enemies' monsters, as a list) setting a number of their own its rules
    /// ask (MoveConditions.CounterKeys) on each to the most of them of that number plus a constant (Max over the same kind of list, c =&gt; c.N add k): a
    /// MoveCounterOfEachAction (decision #416); null for any other.
    /// </summary>
    private static MoveCounterOfEachAction? CounterOfEach(LoopStep loop, StoreStep store, Type monster)
    {
        var named = store.Field[ProgramReader.ItemPrefix.Length..];
        var counter = ProgramReader.OwnersMonsterPrefix + named;
        var property = named[(named.LastIndexOf('.') + 1)..];
        if (store.Condition != null || loop.Items is not { } items || MonstersOfClass(items) is not { } ofClass || !MoveConditions.CounterKeys(MonsterType(ofClass) ?? monster).Contains(counter)) return null;
        if (StepValues.Unstored(store.Value) is not QueryValue { Name: "Max", Arguments: [var over, LambdaValue lambda] } || MonstersOfClass(over) != ofClass) return null;
        // What the lambda gives for each (decision #423: LambdaValue.Returned): its item's number plus a constant.
        if (lambda.Returned(LambdaValue.Item) is not ArithmeticValue { Operator: "add" or "sub", Left: QueryValue { Name: var read, Of: NamedValue { Name: LambdaValue.ItemName } }, Right: ConstantValue { Value: var amount } } arithmetic
            || read != property) return null;
        var plus = (int)amount;
        return new MoveCounterOfEachAction(ofClass, counter, arithmetic.Operator == "sub" ? -plus : plus);
    }

    /// <summary>The class of monster a list of the fight's enemies' monsters holds (ToList(OfType&lt;T&gt;(Select(CombatState.Enemies, c =&gt; c.Monster)))), or null.</summary>
    private static string? MonstersOfClass(ProgramValue list)
    {
        var value = StepValues.Unstored(list);
        if (value is QueryValue { Name: "ToList", Arguments: [var listed] }) value = StepValues.Unstored(listed);
        return value is QueryValue { Name: "OfType", GenericArguments: [var monsterClass], Arguments: [QueryValue { Name: "Select", Arguments: [QueryValue { Name: "Enemies" }, LambdaValue selector] }] }
            && selector.Parts().Any(part => part is QueryValue { Name: "Monster" }) ? monsterClass : null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlySet<string>> DamageFieldsByMonster = new();

    /// <summary>
    /// The properties of its own that a monster's attack intents read: the damage each is (its DamageCalc returning one: Waterfall Giant's
    /// SteamEruptionDamage and CurrentPressureGunDamage) and the one a hit count adds (HitsField: Test Subject's ExtraMultiClawCount), by their keys in
    /// an enemy's fields; read once per monster class. A move's store to one is kept for the projection's later turns.
    /// </summary>
    private static IReadOnlySet<string> DamageFields(MonsterModel monster) => DamageFieldsByMonster.GetOrAdd(monster.GetType(), _ =>
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var move in monster.MoveStateMachine?.States.Values.OfType<MoveState>() ?? Enumerable.Empty<MoveState>())
            foreach (var attack in move.Intents.OfType<AttackIntent>())
            {
                if (DamageField(monster.GetType(), attack) is { } key) keys.Add(key);
                if (HitsField(monster.GetType(), attack) is { } hits) keys.Add(hits.Key);
            }
        return keys;
    });

    /// <summary>
    /// The monster's own property (with a setter) that a multi-attack intent's hit count adds (decision #418): its count a lambda on the monster
    /// returning a getter of its own that is that property, or a sum with it one term and the others reading no power and no other property with a
    /// setter (Test Subject's MultiClawTotalCount: BaseMultiClawCount + ExtraMultiClawCount). Its key in an enemy's fields and the property; null for
    /// any other count. Read once per monster class and getter.
    /// </summary>
    internal static (string Key, System.Reflection.PropertyInfo Property)? HitsField(Type monster, AttackIntent attack)
    {
        if (attack is not MultiAttackIntent || RepeatCalcField?.GetValue(attack) is not Func<int> { Method: var calc } || calc.IsStatic
            || calc.DeclaringType is not { } declaring || !declaring.IsAssignableFrom(monster)) return null;
        var ops = RuntimeCode.Read(calc).Where(instruction => instruction.OpCode != System.Reflection.Emit.OpCodes.Nop).ToList();
        if (ops.Count != 3 || ops[0].OpCode != System.Reflection.Emit.OpCodes.Ldarg_0 || ops[^1].OpCode != System.Reflection.Emit.OpCodes.Ret) return null;
        if (ops[1] is not { IsCall: true, Member: { Kind: CodeMemberKind.Method, Name: var getter } } || !getter.StartsWith("get_", StringComparison.Ordinal)) return null;
        return HitsFields.GetOrAdd((monster, getter), key =>
        {
            const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            if (key.Monster.GetProperty(key.Getter[4..], Own) is not { GetMethod: { } method, DeclaringType: { } owner } property) return null;
            if (property.CanWrite) return DamageFieldKey(key.Monster, property.Name) is { } itself ? (itself, property) : null;
            try
            {
                if (ProgramReader.ReadReturnedValue(owner, method, RuntimeCode.Read) is not { } returned) return null;
                var terms = new List<ProgramValue>();
                void Terms(ProgramValue value)
                {
                    if (StepValues.Unstored(value) is ArithmeticValue { Operator: "add" } sum) { Terms(sum.Left); Terms(sum.Right); }
                    else terms.Add(StepValues.Unstored(value)!);
                }
                Terms(returned);
                var written = terms.Where(term => term is QueryValue { Of: NamedValue { Name: "this" }, Name: var name } && key.Monster.GetProperty(name, Own) is { CanWrite: true })
                    .Cast<QueryValue>().ToList();
                if (written is not [{ Name: var field }] || terms.Any(ReadsAPower)) return null;
                return DamageFieldKey(key.Monster, field) is { } fieldKey ? (fieldKey, key.Monster.GetProperty(field, Own)!) : null;
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { return null; }
        });
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Monster, string Getter), (string Key, System.Reflection.PropertyInfo Property)?> HitsFields = new();

    /// <summary>MultiAttackIntent's hit count worked out when asked (its _repeatCalc: the game gives it no public reader), on both branches.</summary>
    private static readonly System.Reflection.FieldInfo? RepeatCalcField =
        ReflectedMembers.RepeatCalc.Field();

    /// <summary>
    /// The key in an enemy's fields of the monster's own property an attack intent's damage is (its DamageCalc a lambda on the monster returning
    /// the property, with a setter: its own state, which its moves can set), or null for any other damage (decision #337).
    /// </summary>
    internal static string? DamageField(Type monster, AttackIntent attack) =>
        attack.DamageCalc?.Method is { } calc && OwnLambda(monster, calc) && DamageGetter(RuntimeCode.Read(calc)) is { } getter ? DamageFieldKey(monster, getter[4..]) : null;

    /// <summary>
    /// The power of its own an attack intent's damage adds (decision #344): its DamageCalc a lambda on the monster returning a getter of its own whose
    /// code is a sum with one term its own creature's amount of a power (The Forgotten's DreadDamage: 13 + base.Creature.GetPowerAmount&lt;DexterityPower&gt;()),
    /// the other terms reading no power. The projection works the hit's base out on that power as it stands then (IntentHit.BasePower). Null for any
    /// other damage; read once per monster class and getter.
    /// </summary>
    internal static Type? DamagePower(Type monster, AttackIntent attack)
    {
        if (attack.DamageCalc?.Method is not { } calc || !OwnLambda(monster, calc) || DamageGetter(RuntimeCode.Read(calc)) is not { } getter) return null;
        return DamagePowers.GetOrAdd((monster, getter), key =>
            ReturnedByGetter(key.Monster, key.Getter, RuntimeCode.Read) is { } returned && OwnPowerTerm(returned) is { } powerName ? PowerType(powerName) : null);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Monster, string Getter), Type?> DamagePowers = new();

    /// <summary>A lambda an attack intent's damage is worked out by that runs on the monster itself (an instance method of its class or one it's built on).</summary>
    private static bool OwnLambda(Type monster, System.Reflection.MethodBase calc) =>
        !calc.IsStatic && calc.DeclaringType is { } declaring && declaring.IsAssignableFrom(monster);

    /// <summary>The getter (get_X) a lambda's whole code returns (ldarg.0, call get_X, an implicit conversion maybe, ret), or null for any other code.</summary>
    private static string? DamageGetter(List<CodeOp> code)
    {
        var ops = code.Where(instruction => instruction.OpCode != System.Reflection.Emit.OpCodes.Nop).ToList();
        if (ops.Count is < 3 or > 4 || ops[0].OpCode != System.Reflection.Emit.OpCodes.Ldarg_0 || ops[^1].OpCode != System.Reflection.Emit.OpCodes.Ret) return null;
        if (ops[1] is not { IsCall: true, Member: { Kind: CodeMemberKind.Method, Name: var getter } } || !getter.StartsWith("get_", StringComparison.Ordinal)) return null;
        if (ops.Count == 4 && ops[2].Member?.Name != "op_Implicit") return null;
        return getter;
    }

    /// <summary>What the monster's property behind <paramref name="getter"/> returns, read from its code; null where it has more than one way to return.</summary>
    private static ProgramValue? ReturnedByGetter(Type monster, string getter, Func<System.Reflection.MethodBase, List<CodeOp>> read)
    {
        var property = monster.GetProperty(getter[4..], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (property?.GetMethod is not { } method || property.DeclaringType is not { } owner) return null;
        try { return ProgramReader.ReadReturnedValue(owner, method, read); }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>The power a damage's value adds as its one term of its own creature's power amount (decision #344), the other terms reading none; null otherwise.</summary>
    private static string? OwnPowerTerm(ProgramValue returned)
    {
        var terms = new List<ProgramValue>();
        void Terms(ProgramValue value)
        {
            if (StepValues.Unstored(value) is ArithmeticValue { Operator: "add" } sum) { Terms(sum.Left); Terms(sum.Right); }
            else terms.Add(StepValues.Unstored(value)!);
        }
        Terms(returned);
        var own = terms.Where(term => term is QueryValue { Name: "GetPowerAmount", GenericArguments: [_], Of: QueryValue { Name: "Creature", Of: NamedValue { Name: "this" } } }).ToList();
        return own is [QueryValue { GenericArguments: [var powerName] }] && !terms.Except(own).Any(ReadsAPower) ? powerName : null;
    }

    /// <summary>How the projection follows an attack intent's damage (decision #617, DamageShapeOf).</summary>
    internal enum DamageShapeKind
    {
        /// <summary>It reads nothing a move or a power changes: read as it stands now, as it'll stand then.</summary>
        Fixed,
        /// <summary>A property of the monster's own a move sets (decision #337: DamageField), its getter the field alone.</summary>
        Field,
        /// <summary>A sum with one term its own power's amount (decision #344: DamagePower).</summary>
        OwnPower,
        /// <summary>Anything else: read as it stands now where a later turn's could differ.</summary>
        Unfollowed,
    }

    /// <summary>
    /// How the projection follows the damage <paramref name="calc"/> (an attack intent's DamageCalc) works out on <paramref name="monster"/> (decision #617),
    /// read from code by <paramref name="read"/> (the loaded game's, or a branch's assembly file): the reader's own rules (DamageGetter, DamageFieldKey,
    /// OwnPowerTerm), so the catalog's scan of every attack intent fails a shape they don't follow. What it names: the field's key, the power, or why.
    /// </summary>
    internal static (DamageShapeKind Kind, string What) DamageShapeOf(Type monster, System.Reflection.MethodBase calc, Func<System.Reflection.MethodBase, List<CodeOp>> read)
    {
        if (OwnLambda(monster, calc) && DamageGetter(read(calc)) is { } getter)
        {
            var returned = ReturnedByGetter(monster, getter, read);
            if (DamageFieldKey(monster, getter[4..]) is { } key)
                // The field alone: its getter returns its backing field (anything else there would be read as it stands now).
                return returned is QueryValue { Of: NamedValue { Name: "this" } } field && !ReadsAPower(field)
                    ? (DamageShapeKind.Field, key) : (DamageShapeKind.Unfollowed, $"its property {getter[4..]} has a setter and its getter returns {returned?.ToString() ?? "more than one way"}");
            if (returned == null) return (DamageShapeKind.Unfollowed, $"its getter {getter[4..]} returns more than one way");
            if (OwnPowerTerm(returned) is { } power) return (DamageShapeKind.OwnPower, power);
            return Changing(returned, monster) is { } why ? (DamageShapeKind.Unfollowed, why) : (DamageShapeKind.Fixed, returned.ToString());
        }
        ProgramValue? value;
        try { value = calc.DeclaringType is { } owner ? ProgramReader.ReadReturnedValue(owner, calc, read) : null; }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { value = null; }
        if (value == null) return (DamageShapeKind.Unfollowed, "its lambda returns more than one way");
        return Changing(value, monster) is { } changing ? (DamageShapeKind.Unfollowed, changing) : (DamageShapeKind.Fixed, value.ToString());
    }

    /// <summary>Why a damage's value read now could differ on a later turn (a power read, a property of the monster's own a move can set), or null.</summary>
    private static string? Changing(ProgramValue value, Type monster)
    {
        if (ReadsAPower(value)) return $"it reads a power in a shape the projection doesn't follow: {value}";
        if (value.Parts().Any(part => part is UnknownValue)) return $"its code isn't read whole: {value}";
        foreach (var part in value.Parts())
        {
            if (part is not QueryValue { Of: NamedValue { Name: "this" }, Name: var name }) continue;
            if (DamageFieldKey(monster, name.StartsWith("get_", StringComparison.Ordinal) ? name[4..] : name) != null)
                return $"it reads {name}, a property of its own a move can set, in a shape the projection doesn't follow: {value}";
            // A field of its own a move can set (not one only its constructor does).
            if (monster.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) is { IsInitOnly: false })
                return $"it reads its field {name}, which a move can set, in a shape the projection doesn't follow: {value}";
        }
        return null;
    }

    /// <summary>
    /// A monster's own property with a setter under its key in an enemy's fields ("Monster.WaterfallGiant.SteamEruptionDamage": the class declaring
    /// it, as a power's store to its owner's monster names it), or null for one it doesn't have.
    /// </summary>
    private static string? DamageFieldKey(Type monster, string property)
    {
        var found = monster.GetProperty(property, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        return found is { CanWrite: true, DeclaringType: { } declaring } ? ProgramReader.OwnersMonsterPrefix + declaring.Name + "." + property : null;
    }

    /// <summary>
    /// A move's store to a property of its own its damage reads, as the projection runs it (MoveStoreAction): the amount of its own power
    /// (this.Creature.GetPowerAmount&lt;T&gt;(): About to Blow's), more than it was (this.X add n: Pressure Gun's; sub n: Two-Tailed Rat's countdown), or a number worked out now that
    /// reads no power; anything else, or one on a condition, is unknown.
    /// </summary>
    private static MoveStoreAction MoveStoreOf(StoreStep store, string key, MoveContext context)
    {
        // On the live fight alone (IsLiveCombat), it's made as the fight makes it (decision #750).
        if (store.Condition != null && LessTheLiveFight(store.Condition)?.IsAlways != true) return new MoveStoreAction(key, Amount: 0, Unknown: "on a condition");
        var value = StepValues.Unstored(store.Value)!;
        if (value is QueryValue { Name: "GetPowerAmount", GenericArguments: [var powerName], Of: QueryValue { Name: "Creature", Of: NamedValue { Name: "this" } } }
            && PowerType(powerName) is { } powerType)
            return new MoveStoreAction(key, Amount: 0, OwnPower: PowerId.Of(powerType.Name));
        // Its own value read first, kept in a local for an increment (x = this.T; this.T = x + 1: Multi Claw's ExtraMultiClawCount++), as a counter's.
        if (value is ArithmeticValue { Operator: "add" or "sub" } arithmetic && (arithmetic.Left is StoredValue kept ? kept.Value : arithmetic.Left) is QueryValue { Name: var name, Of: NamedValue { Name: "this" } } itself
            && name == store.Field && !ReadsAPower(arithmetic.Right) && Number(Value(arithmetic.Right, context, each: null)) is { } more && Number(Value(itself, context, each: null)) is { } now)
            return new MoveStoreAction(key, (int)(arithmetic.Operator == "sub" ? -more : more), Adds: true, Now: (int)now);
        if (!ReadsAPower(value) && !value.Parts().Any(part => part is QueryValue { Name: var read, Of: NamedValue { Name: "this" } } && read == store.Field)
            && Number(Value(value, context, each: null)) is { } amount)
            return new MoveStoreAction(key, (int)amount);
        return new MoveStoreAction(key, Amount: 0, Unknown: value.ToString());
    }

    /// <summary>
    /// A move's store to a number of its own its move rules ask, on its condition: a test fixed for the fight holds as the live fight answers it, and what's
    /// left, tests of its own numbers its rules count (Knowledge Demon's CurseOfKnowledgeCounter++ while it's below its sets' count, on the live fight:
    /// decision #750), is asked of it as the step runs (MoveConditions.OfStep); anything else forgets it (CounterStoreOf).
    /// </summary>
    private static SimAction CounterStore(StoreStep store, string key, MoveContext context)
    {
        if (store.Condition == null) return CounterStoreOf(store, key, context);
        var left = LessTheLiveFight(store.Condition);
        if (left is { IsAlways: true }) return CounterStoreOf(store with { Condition = null }, key, context);
        if (left != null && context.Board.Self is MonsterModel monster && left.Literals.All(literal => OnItsCounter(literal.Test, monster.GetType()))
            && MoveConditions.OfStep(monster, left) is { } asked)
            return new WhenAction(asked, new SimAction[] { CounterStoreOf(store with { Condition = null }, key, context) });
        return CounterStoreOf(store, key, context);
    }

    /// <summary>
    /// A condition with its tests fixed for the fight (FixedForTheFight: IsLiveCombat) taken out where each holds on the live fight as the condition needs
    /// (decision #750): what's left to ask, Always for none. Null where it can't be: one with several ways, or a fixed test the live fight fails.
    /// </summary>
    private static ProgramCondition? LessTheLiveFight(ProgramCondition condition)
    {
        if (condition.Terms is not [var only]) return null;
        var left = ProgramCondition.Always;
        foreach (var literal in only)
            switch (FixedForTheFightHolds(literal.Test))
            {
                case null: left = left.And(literal); break;
                case var holds when holds == literal.Holds: break;
                default: return null;
            }
        return left;
    }

    /// <summary>
    /// A move's store to a number of its own its move rules ask (decision #411): more or less than it was (this.TurnsUntilSummonable--: sub 1), or a number
    /// worked out now that reads no power; anything else, or one on a condition, forgets it.
    /// </summary>
    private static MoveStoreAction CounterStoreOf(StoreStep store, string key, MoveContext context)
    {
        if (store.Condition != null) return new MoveStoreAction(key, Amount: 0, Unknown: "on a condition", Counter: true);
        var value = StepValues.Unstored(store.Value)!;
        // Its own value read first, kept in a local for the decrement (x = this.T; this.T = x - 1).
        if (value is ArithmeticValue { Operator: "add" or "sub" } arithmetic && (arithmetic.Left is StoredValue kept ? kept.Value : arithmetic.Left) is QueryValue { Name: var name, Of: NamedValue { Name: "this" } }
            && name == store.Field && !ReadsAPower(arithmetic.Right) && Number(Value(arithmetic.Right, context, each: null)) is { } more)
            return new MoveStoreAction(key, (int)(arithmetic.Operator == "sub" ? -more : more), Adds: true, Counter: true);
        if (!ReadsAPower(value) && !value.Parts().Any(part => part is QueryValue { Name: var read, Of: NamedValue { Name: "this" } } && read == store.Field)
            && Number(Value(value, context, each: null)) is { } amount)
            return new MoveStoreAction(key, (int)amount, Counter: true);
        return new MoveStoreAction(key, Amount: 0, Unknown: value.ToString(), Counter: true);
    }

    /// <summary>A value that reads a creature's powers, which a projection changes: worked out now, it wouldn't be the value as the move runs.</summary>
    private static bool ReadsAPower(ProgramValue value) =>
        value.Parts().Any(part => part is QueryValue { Name: "GetPowerAmount" or "GetPower" or "HasPower" or "Powers" or "Amount" });

    /// <summary>PowerCmd.Apply&lt;T&gt;(choiceContext, target or targets, amount, applier, card): the power on each creature named.</summary>
    private static IEnumerable<SimAction> MovePower(CommandStep command, MoveContext context, Creature? each)
    {
        if (AimedMadePower(command, context.Program) is var (madeName, aimStore))
        {
            // A power made first whose one set-up is its aim (decision #603: The Insatiable's Sandpit, Target = each player): Apply(power, holder, amount, ...)
            // on the holder, the new copy aimed at the player the store names, as it lands (SimEngine.AimNewCopy, as a card's aimed copy: decision #322).
            var holders = Creatures(Value(command.Values[2], context, each));
            var aimed = Value(aimStore.Value, context, each) as Creature;
            var madeType = PowerType(madeName);
            if (holders == null || aimed == null || context.IdOf(aimed) is not { } player || !Who.IsPlayer(player)
                || Number(Value(command.Values[3], context, each)) is not { } madeAmount || madeType == null)
                return Gap("unread value", context);
            var holderIds = holders.Select(context.IdOf).OfType<int>().ToList();
            if (holderIds.Count == 0) return Array.Empty<SimAction>();
            return new[] { new MovePowerAction(PowerId.Of(madeType.Name), (int)madeAmount, holderIds, SimReaders.IsDebuffType(madeType)) { AimedAt = player } };
        }
        if (command.Command.GenericArguments is not [var powerName] || command.Values.Count < 3)
        {
            context.Gaps.Add("a power made first");
            return Array.Empty<SimAction>();
        }
        var targets = Creatures(Value(command.Values[1], context, each));
        var powerType = PowerType(powerName);
        if (targets == null || Number(Value(command.Values[2], context, each)) is not { } amount || powerType == null)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        // PowerCmd.Apply's scaling of a new one on an enemy for the players is the engine's (SimEngine.ApplyPower, from the power's code: decision #234).
        var ids = targets.Select(context.IdOf).OfType<int>().ToList();
        if (ids.Count == 0) return Array.Empty<SimAction>();
        // A temporary Strength, Dexterity or Thorns power (decisions #499, #560), as a card's (SimAdapter.PowerTo, decision #496): the stat its BeforeApplied
        // gives (Sign × its amount), the power itself kept by what landed, so its own AfterSideTurnEnd takes the stat back.
        if (TemporaryStatOf(powerType) is { } temporaryStat)
        {
            var stat = (SimReaders.IsDebuffType(powerType) ? -1 : 1) * (int)amount;
            return new[] { new MovePowerAction(temporaryStat, stat, ids, Debuff: stat < 0) { Temporary = new PowerId(powerType.Name) } };
        }
        return new[] { new MovePowerAction(PowerId.Of(powerType.Name), (int)amount, ids, SimReaders.IsDebuffType(powerType)) };
    }

    /// <summary>
    /// A PowerCmd.Apply(power, holder, amount, applier, cardSource) of a power the move makes first (ModelDb.Power&lt;T&gt;().ToMutable()) whose only set-up
    /// is the player its copy is aimed at (one store to its Target before it, decision #603: The Insatiable's Sandpit), of a power the simulator keeps
    /// a copy for each player of (SimModel.Instanced): its class and that store. Null for any other (Swipe's stolen card, a power not kept per player).
    /// </summary>
    private static (string Power, StoreStep Aim)? AimedMadePower(CommandStep apply, ModelProgram program)
    {
        if (apply.Command is not { FullName: "PowerCmd.Apply", GenericArguments.Count: 0 } || apply.Values.Count < 4) return null;
        var powerName = apply.Values[1].Parts().OfType<QueryValue>().FirstOrDefault(query => query is { Name: nameof(ModelDb.Power), GenericArguments.Count: 1 })?.GenericArguments[0];
        if (powerName == null || PowerType(powerName) is not { } powerType || SimModels.Get(powerType.Name) is not { Instanced: true }) return null;
        var prefix = ProgramReader.MadeMonsterPrefix + powerType.Name + ".";
        var setUp = program.All().OfType<StoreStep>().Where(store => store.Field.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        return setUp is [{ } aim] && aim.Field == prefix + "Target" && aim.Offset < apply.Offset && aim.Condition == null ? (powerType.Name, aim) : null;
    }

    /// <summary>
    /// CreatureCmd.Add&lt;T&gt;(combatState, slot): the monster T joins (MoveSpawnAction), with every HP it can start with that no enemy in the fight has
    /// and the powers its AfterAddedToRoom gives it, as a death's spawn (Spawn); its condition, fixed for the fight (MoveSpawnGap), holding on the
    /// board. One it can't read adds its gap and nothing, as before it was read.
    /// </summary>
    private static IEnumerable<SimAction> MoveSpawn(CommandStep add, MoveContext context)
    {
        var gap = MoveSpawnGap(add, context.Program);
        SimCondition? when = null;
        if (gap == null && add.Condition != null && add.Condition.Literals.Any(literal => MoveConditions.IsAskedAsTheStepRuns(literal.Test)))
        {
            // On a free slot (decision #416) or its own creature alive (decision #760), the rest of its test fixed for the fight: asked of the state as
            // the step runs.
            when = context.Board.Self is MonsterModel adder ? MoveConditions.OfStep(adder, add.Condition) : null;
            if (when == null) gap = "unread value";
        }
        else if (gap == null && add.Condition != null)
        {
            var holds = ProgramEvaluator.Holds(add.Condition, context.Board, context.Program);
            if (holds == false) return Array.Empty<SimAction>(); // fixed for the fight, and false: it adds none
            if (holds == null) gap = "unread value";
        }
        var afterJoin = gap == null ? AfterJoin(add, context) : PowerSet.Empty;
        if (gap == null && add.Command.GenericArguments.Count == 0 && PickOf(add.Values[0]) is { } pick)
        {
            // A random pick (decision #379): every option read, or none; the field it leaves out read on the board until a pick sets it.
            var options = pick.Options.Select(option => JoiningSpawn(option, add, context, afterJoin)).ToList();
            if (options.Any(option => option == null))
            {
                context.Gaps.Add("unread value");
                return Array.Empty<SimAction>();
            }
            var lastNow = pick.Field == null ? null
                : context.Board.Self?.GetType().GetField(pick.Field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(context.Board.Self) as MonsterModel;
            var picks = new MovePickSpawnAction(options!, pick.Field, lastNow?.GetType().Name) { AfterJoin = afterJoin };
            return new SimAction[] { when == null ? picks : new WhenAction(when, new SimAction[] { picks }) };
        }
        var type = gap == null ? MonsterType(add.Command.GenericArguments[0]) : null;
        var spawn = type != null ? JoiningSpawn(type, add, context, afterJoin) : null;
        if (gap != null || spawn == null)
        {
            context.Gaps.Add(gap ?? "unread value");
            return Array.Empty<SimAction>();
        }
        // An HP among several (a roll: Two-Tailed Rat's rat, decision #416) joins as one (SimEnemy.HpRolled, decision #593), never branched on.
        var joins = new MoveSpawnAction(spawn) { AfterJoin = afterJoin };
        return new SimAction[] { when == null ? joins : new WhenAction(when, new SimAction[] { joins }) };
    }

    /// <summary>
    /// The monster of <paramref name="type"/> joining in the enemy turn (Spawn: its HP none an enemy has, its starting powers), or null; with the numbers of
    /// its own its rules ask as a new one has them, its next move before its first roll, and the slot <paramref name="add"/> puts it in (decision #416);
    /// and what its own death adds, read with its starting powers and the ones the move then gives it (<paramref name="afterJoin"/>: JoinedSpawnsOf).
    /// </summary>
    private static SimSpawn? JoiningSpawn(Type type, CommandStep add, MoveContext context, PowerSet afterJoin)
    {
        if (CanonicalMonster(type) is not { } monster) return null;
        var taken = context.Combat.Enemies.Select(enemy => enemy.MaxHp).ToHashSet();
        var spawn = Spawn(type, monster, context.Combat, taken, CombatSide.Enemy);
        var joinsWith = spawn.Powers;
        foreach (var entry in afterJoin.Items) joinsWith = joinsWith.Add(entry.Name, delta: entry.Amount);
        var joining = JoinReadingOf(context.Combat);
        var (rolled, unrolled) = JoiningCanTransitionAway(type, NoSetUp, context.Combat);
        return spawn with
        {
            Monster = type.Name, UniqueFromEarlier = true, JoinUnread = joining.Unread, JoinPowers = joining.Powers, Fields = MoveConditions.CounterFields(monster, NamedCounts.Empty),
            NextMoveId = NewMonstersMove, Slot = SlotOf(add, context.Combat), Spawns = JoinedSpawnsOf(type, NoSetUp, joinsWith, context.Combat, depth: 0),
            RolledCanTransitionAway = rolled, UnrolledCanTransitionAway = unrolled,
        };
    }

    /// <summary>A monster's next move before its first roll (MonsterModel.NextMove's initial value, a MoveState with no move): its Id.</summary>
    private static readonly string? NewMonstersMove = SafeString(() => new MoveState().Id);

    /// <summary>
    /// The slot CreatureCmd.Add puts its creature in (its slot argument, decision #416): the encounter's next free one (MoveConditions.IsNextFreeSlot), a name
    /// the encounter lists or one it doesn't, none given (outside its slots); anything else isn't read.
    /// </summary>
    internal static SimSpawnSlot SlotOf(CommandStep add, ICombatState combat)
    {
        var parameters = add.Command.GenericArguments.Count == 1 ? 2 : 4;
        if (add.Values.Count < parameters) return SimSpawnSlot.Outside;
        var slot = add.Values[parameters - 1];
        if (MoveConditions.IsNextFreeSlot(slot)) return SimSpawnSlot.Free;
        // A name in the code (ldstr: "illusion"), quoted as the reader keeps it.
        if (StepValues.Unstored(slot) is NamedValue { Name: ['"', .., '"'] quoted } && quoted.Length >= 2 && quoted[1..^1] is var name)
        {
            try { return combat.Encounter?.Slots.Contains(name) == true ? SimSpawnSlot.Named : SimSpawnSlot.Outside; }
            catch (Exception exception) when (exception is InvalidOperationException or NullReferenceException) { return SimSpawnSlot.Unread; }
        }
        return SimSpawnSlot.Unread;
    }

    /// <summary>The powers the move applies to the creature <paramref name="add"/> made (AddedBy, decision #379), each its amount read on the board.</summary>
    private static PowerSet AfterJoin(CommandStep add, MoveContext context)
    {
        var powers = PowerSet.Empty;
        foreach (var apply in context.Program.All().OfType<CommandStep>())
        {
            if (!ReferenceEquals(AddedBy(apply, context.Program), add) || AfterJoinGap(apply, add) != null || PowerType(apply.Command.GenericArguments[0]) is not { } power
                || Number(ProgramEvaluator.Value(apply.Values[2], context.Board, context.Program)) is not { } amount) continue;
            powers = powers.Add(PowerId.Of(power.Name), delta: (int)amount);
        }
        return powers;
    }

    /// <summary>CreatureCmd.GainBlock(creature, amount, props, card): block on each enemy named, through the game's block math now.</summary>
    private static IEnumerable<SimAction> MoveBlock(CommandStep command, MoveContext context, Creature? each)
    {
        if (command.Values.Count < 3 || Creatures(Value(command.Values[0], context, each)) is not { } gainers || Number(Value(command.Values[1], context, each)) is not { } amount
            || Number(Value(command.Values[2], context, each)) is not { } props)
        {
            context.Gaps.Add("unread value");
            return Array.Empty<SimAction>();
        }
        var actions = new List<SimAction>();
        foreach (var gainer in gainers)
        {
            if (gainer.IsPlayer || context.IdOf(gainer) is not { } id) continue;
            var block = (int)Hook.ModifyBlock(context.Combat, gainer, amount, (MegaCrit.Sts2.Core.ValueProps.ValueProp)(int)props, null, null, out _);
            if (block > 0) actions.Add(new MoveBlockAction(block, new[] { id }));
        }
        return actions;
    }

    /// <summary>A value of the move worked out on the board: "this" the monster, its targets the living players, a loop's item "each".</summary>
    private static object? Value(ProgramValue value, MoveContext context, Creature? each) =>
        ProgramEvaluator.Value(value, context.Board, context.Program, new Dictionary<string, object?> { ["targets"] = context.Players, ["each"] = each });

    /// <summary>A number the evaluator gave (a property's int, a constant's decimal), or null.</summary>
    private static decimal? Number(object? value) => value switch
    {
        decimal number => number,
        int number => number,
        long number => number,
        bool flag => flag ? 1m : 0m,
        _ => null,
    };

    /// <summary>A creature or creatures (a list the move names), or null when it's neither.</summary>
    private static List<Creature>? Creatures(object? value) => value switch
    {
        Creature creature => new List<Creature> { creature },
        IEnumerable<Creature> creatures => creatures.ToList(),
        System.Collections.IEnumerable items => items.Cast<object?>().All(item => item is Creature) ? items.Cast<Creature>().ToList() : null,
        _ => null,
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type?> PowerTypes = new();

    /// <summary>The game's power class by its name (a step's type argument).</summary>
    private static Type? PowerType(string name) => PowerTypes.GetOrAdd(name, simple =>
        typeof(PowerModel).Assembly.GetTypes().FirstOrDefault(type => type.Name == simple && typeof(PowerModel).IsAssignableFrom(type)));

    private static PowerModel? Canonical(Type powerType) =>
        typeof(ModelDb).GetMethod(nameof(ModelDb.Power))!.MakeGenericMethod(powerType).Invoke(null, null) as PowerModel;

    /// <summary>The move whose code a MoveState performs (its _onPerform), for the forecast and the scan's checks.</summary>
    internal static System.Reflection.MethodInfo? PerformOf(MoveState move) =>
        Sts2State.Private(move, ReflectedMembers.OnPerform, fallback: null)?.Method;

    /// <summary>
    /// What a MoveState runs, for the simulation of it (MoveOf): its _onPerform; or, where that is code made around a move it holds (a closure whose
    /// code calls a delegate it keeps in a field: CreatureCmd.Stun's wrapper, the STUNNED move Creature.StunInternal sets, around the stunned move it's
    /// given), the move it holds, whose code it runs (Bowlbug Rock's DizzyMove clearing its IsOffBalance). The wrapper's own code is the stun's looks
    /// (NStunnedVfx); a held delegate that isn't one of the monster's own methods is left as it is (its code isn't read: the move does nothing read).
    /// </summary>
    internal static Delegate? Performer(MoveState move)
    {
        if (Sts2State.Private(move, ReflectedMembers.OnPerform, fallback: null) is not { } perform) return null;
        if (perform.Target is not { } closure || !closure.GetType().Name.StartsWith("<>c__DisplayClass", StringComparison.Ordinal)) return perform;
        const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        foreach (var field in closure.GetType().GetFields(fields))
        {
            if (!typeof(Delegate).IsAssignableFrom(field.FieldType) || field.GetValue(closure) is not Delegate { Target: MonsterModel } held) continue;
            if (CallsHeld(perform.Method, field.Name)) return held;
        }
        return perform;
    }

    /// <summary>
    /// The move of its own a stun's STUNNED move is (decision #586): the one move state of its monster's machine that runs the code the stun holds
    /// (Performer: Bowlbug Rock's DizzyMove, its Headbutt's stun when off balance), goes on to the same move after it (Creature.StunInternal's
    /// follow-up, the move it last made) and shows the same intents (StunIntent). What happens is that move's in every way the forecast reads, so its
    /// projection is held to that move. Null: no such move, or more than one.
    /// </summary>
    internal static string? StunnedAs(MonsterModel monster, MoveState stunned)
    {
        try
        {
            if (monster.MoveStateMachine is not { } machine || Performer(stunned) is not { Target: MonsterModel } held) return null;
            var follows = stunned.FollowUpState?.Id ?? stunned.FollowUpStateId;
            string? found = null;
            foreach (var (id, state) in machine.States)
            {
                if (state is not MoveState own || ReferenceEquals(own, stunned) || Performer(own)?.Method != held.Method) continue;
                if ((own.FollowUpState?.Id ?? own.FollowUpStateId) != follows) continue;
                if (!own.Intents.Select(intent => intent.GetType()).SequenceEqual(stunned.Intents.Select(intent => intent.GetType()))) continue;
                if (found != null) return null;
                found = id;
            }
            return found;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The move of its own a move's stun of itself makes (decision #647): CreatureCmd.Stun(base.Creature, stunMove[, nextMoveId]) in <paramref name="making"/>'s
    /// code sets a STUNNED move running <c>stunMove</c> (its own method: Bowlbug Rock's DizzyMove), going on to <c>nextMoveId</c> or, with none, the move
    /// it last made (Creature.StunInternal: the state log's last, the move it's making), with a stun's intent. As StunnedAs above: the one move state
    /// of its machine running that method, going on to that move, with the same intents. Null: none, more than one, or a part the code works out.
    /// </summary>
    private static string? StunnedAs(MonsterModel monster, CommandStep stun, MoveState making)
    {
        try
        {
            if (monster.MoveStateMachine is not { } machine) return null;
            var types = stun.Command.ParameterTypes;
            var moveAt = types.ToList().FindIndex(type => type.StartsWith("Func", StringComparison.Ordinal));
            // The method the delegate points to (LambdaValue.Method: ModelProgram's LambdaBetween).
            if (moveAt < 0 || moveAt >= stun.Values.Count || stun.Values[moveAt] is not LambdaValue { Method: { } method }) return null;
            var nextAt = types.ToList().FindIndex(type => type == "String");
            string follows;
            if (nextAt < 0 || nextAt >= stun.Values.Count || stun.Values[nextAt] is NullValue) follows = making.Id;
            else if (stun.Values[nextAt] is NamedValue { Name: ['"', .., '"'] named }) follows = named.Trim('"');
            else return null;
            string? found = null;
            foreach (var (id, state) in machine.States)
            {
                if (state is not MoveState own || Performer(own) is not { Target: MonsterModel } performer || performer.Method.Name != method) continue;
                if ((own.FollowUpState?.Id ?? own.FollowUpStateId) != follows) continue;
                if (!own.Intents.Select(intent => intent.GetType()).SequenceEqual(new[] { typeof(StunIntent) })) continue;
                if (found != null) return null;
                found = id;
            }
            return found;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// <paramref name="method"/>'s code (its async state machine's, for an async one) loads the field <paramref name="field"/> of its closure and calls a
    /// delegate's Invoke: it runs the delegate it holds there.
    /// </summary>
    private static bool CallsHeld(System.Reflection.MethodInfo method, string field) => HeldCalls.GetOrAdd((method, field), key =>
    {
        try
        {
            var body = key.Method.GetCustomAttributes(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute), inherit: false)
                is [System.Runtime.CompilerServices.AsyncStateMachineAttribute { StateMachineType: { } machine }]
                ? machine.GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) ?? key.Method
                : key.Method;
            var code = RuntimeCode.Read(body);
            return code.Any(instruction => instruction.Member is { Kind: CodeMemberKind.Field } loaded && loaded.Name == key.Field)
                && code.Any(instruction => instruction.IsCall && instruction.Member is { Name: nameof(Action.Invoke) } invoked && invoked.DeclaringType.StartsWith("Func", StringComparison.Ordinal));
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(System.Reflection.MethodInfo Method, string Field), bool> HeldCalls = new();
}
