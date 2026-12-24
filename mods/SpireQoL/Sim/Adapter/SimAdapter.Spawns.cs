using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The creatures a creature's death adds to the fight, read from code (decision #195): each of its powers' AfterDeath (Surprise's gremlins,
/// Infested's Wrigglers, Stock's next Axebot), each creature it adds set up as its code sets it up before it joins (decision #276), with the HP its
/// own class rolls (every value it can start with, never the roll) and the powers its AfterAddedToRoom gives it.
/// </summary>
public static partial class SimAdapter
{
    /// <summary>What a spawn can't be read from (a reviewed kind of gap: SpawnTests); such a creature isn't added, and a read SpawnStep finding none is unknown.</summary>
    internal static readonly IReadOnlyDictionary<string, string> SpawnGaps = new Dictionary<string, string>
    {
        ["a loop"] = "creatures added in a loop the reader can't count (a foreach, a bound it can't work out on the board)",
        ["set up"] = "a property set on a monster before it joins that the adapter can't set on a copy of it (no such property, a value it can't work out)",
        ["unread"] = "a condition or a monster the evaluator can't read on the board",
        ["changeable"] = "a test or a value on the way to it that a play can change before the death, other than its source's own amount (decision #315)",
        ["asked as it dies"] = "a test of its source's amount that doesn't hold on the board: asked as the death runs, and should a play make it hold, the creature it adds isn't read (decision #315)",
        ["powers"] = "a power its code applies to a creature it made before it joins, whose class, amount, condition or rounds the adapter can't read (decision #346)",
    };

    /// <summary>The adds a step holds (itself, or the CreatureCmd.Adds in a loop's body), each by its code offset (SimSpawn.At).</summary>
    private static IEnumerable<CommandStep> AddsIn(ProgramStep step) => step switch
    {
        CommandStep { Command.FullName: "CreatureCmd.Add" } add => new[] { add },
        LoopStep loop => loop.Body.SelectMany(AddsIn),
        _ => Array.Empty<CommandStep>(),
    };

    /// <summary>
    /// The creature a PowerCmd.Apply gives its power to, when it's one the code made itself (a local of CombatState.CreateCreature: Surprise's
    /// fatGremlin), by that local's key (ProgramReader.LocalKey); null for any other target.
    /// </summary>
    internal static string? MadeTarget(CommandStep apply)
    {
        var at = apply.Command.GenericArguments.Count == 1 ? 1 : 2; // Apply<T>(context, target, ...); Apply(context, power, target, ...)
        return at < apply.Values.Count && apply.Values[at] is StoredValue { Value: QueryValue { Name: "CreateCreature" } } made ? ProgramReader.LocalKey(made) : null;
    }

    /// <summary>The made creatures a step's PowerCmd.Applies give powers to (MadeTarget).</summary>
    private static IEnumerable<string> MadeTargets(ProgramStep step) => step switch
    {
        CommandStep { Command.FullName: "PowerCmd.Apply" } apply when MadeTarget(apply) is { } key => new[] { key },
        LoopStep loop => loop.Body.SelectMany(MadeTargets),
        _ => Array.Empty<string>(),
    };

    /// <summary>
    /// A PowerCmd.Apply to a made creature, read on the power's board: its class (Apply&lt;T&gt;, or the ModelDb.Power&lt;T&gt;() it's given) and its amount
    /// (the argument after the target); null when either can't be read.
    /// </summary>
    private static (PowerId Power, int Amount)? MadePower(CommandStep apply, ProgramBoard board, ModelProgram program, IReadOnlyDictionary<string, object?> parameters)
    {
        var generic = apply.Command.GenericArguments.Count == 1;
        var powerName = generic ? apply.Command.GenericArguments[0]
            : apply.Values.Count > 1 ? apply.Values[1].Parts().OfType<QueryValue>().FirstOrDefault(query => query is { Name: nameof(ModelDb.Power), GenericArguments.Count: 1 })?.GenericArguments[0] : null;
        var amountAt = generic ? 2 : 3;
        if (powerName == null || PowerType(powerName) is not { } powerType || amountAt >= apply.Values.Count) return null;
        return Number(ProgramEvaluator.Value(apply.Values[amountAt], board, program, parameters)) is { } amount ? (PowerId.Of(powerType.Name), (int)amount) : null;
    }

    /// <summary>
    /// What a test or a value in a power's AfterDeath reads that a play or a turn can change before the death (decision #311's rule outside a card's
    /// steps, decision #315): whether it reads its own Amount (Stock's base.Amount: the spawn keeps the amount it was read with, SimSpawn.ReadAtAmount,
    /// and the death asks it as it runs), and the first other such input, named. A hook's parameters (the dying creature, wasRemovalPrevented) are
    /// what the read model's step asks as it runs; its own Owner and the fight are fixed; any other state of its own is what its hooks and the
    /// commands on it change (never fixed as a card's own values are: ConditionReader.ChangeableInput's card rule doesn't hold for a power).
    /// </summary>
    internal static (bool ReadsOwnAmount, string? Other) SpawnInputs(ProgramValue value, Type powerType, ModelProgram program)
    {
        static bool OwnAmount(ProgramValue part) => part is QueryValue { Name: nameof(PowerModel.Amount), IsProperty: true, Of: NamedValue { Name: "this" } };
        var readsOwnAmount = value.Parts().Any(OwnAmount);
        var withoutAmount = value.Map(part => OwnAmount(part) ? new ConstantValue(0) : null);
        foreach (var part in withoutAmount.Parts())
            if (part is QueryValue { Of: NamedValue { Name: "this" } } own && !ConditionReader.FixedQueries.Contains(own.Name)) return (readsOwnAmount, $"its {own.Name}");
        return (readsOwnAmount, ConditionReader.ChangeableInput(withoutAmount, new ConditionReader.Context(powerType, RuntimeCode.Read, Board: null, program)));
    }

    private static (bool ReadsOwnAmount, string? Other) SpawnInputs(ProgramCondition condition, Type powerType, ModelProgram program)
    {
        var readsOwnAmount = false;
        foreach (var literal in condition.Literals)
        {
            var (amount, other) = SpawnInputs(literal.Test, powerType, program);
            readsOwnAmount |= amount;
            if (other != null) return (readsOwnAmount, other);
        }
        return (readsOwnAmount, null);
    }

    /// <summary>
    /// The creatures <paramref name="creature"/>'s death adds (SimEnemy.Spawns), in the order its powers' AfterDeath code adds them, each with the power
    /// that adds it (SimSpawn.Source): a CreatureCmd.Add&lt;T&gt;, a CreatureCmd.Add of a creature CombatState.CreateCreature made from
    /// ModelDb.Monster&lt;T&gt;(), or a CreatureCmd.Add of a monster its code makes and sets up first ((T)ModelDb.Monster&lt;T&gt;().ToMutable() and its
    /// properties set: Infested's StartStunned, Stock's StockAmount), each round of a counter loop its own, on a condition that holds when it dies now
    /// (its hook's target the creature, its removal not prevented). Null when it adds none. Each creature it adds carries what its own death adds in turn
    /// (SimSpawn.Spawns: JoinedSpawnsOf), <paramref name="depth"/> being how many joined creatures deep this one is (0: on the board), and
    /// <paramref name="slotKnown"/> whether the slot it stands in is known by name (a creature that hasn't joined yet may join in one that isn't).
    /// </summary>
    internal static List<SimSpawn>? SpawnsOf(Creature creature, ICombatState combat, List<string>? gaps = null, int depth = 0, bool slotKnown = true)
    {
        List<SimSpawn>? spawns = null;
        var taken = combat.Enemies.Select(enemy => enemy.MaxHp).ToHashSet();
        foreach (var power in creature.Powers)
        {
            var source = PowerId.Of(power.GetType().Name);
            // A creature its code adds that the adapter can't read: listed as such, so its death is unknown, never one that adds nothing; for each add
            // in the step it can't read (by its code offset, decision #345), or for any of its source's (the whole code unread).
            void Unread(string gap, ProgramStep? at = null)
            {
                gaps?.Add(gap);
                spawns ??= new List<SimSpawn>();
                var adds = at == null ? new List<int?> { null } : AddsIn(at).Select(add => (int?)add.Offset).ToList();
                foreach (var offset in adds) spawns.Add(new SimSpawn("", Array.Empty<int>()) { Source = source, Unread = SpawnGaps[gap], At = offset });
            }
            try
            {
                var program = ModelPrograms.Of(power.GetType(), "AfterDeath");
                if (!program.All().Any(step => step is CommandStep { Command.FullName: "CreatureCmd.Add" })) continue;
                var parameters = new Dictionary<string, object?> { ["target"] = creature, ["creature"] = creature, ["wasRemovalPrevented"] = false };
                var board = ProgramBoard.Of(power);
                var powerType = power.GetType();
                // Its code reads its own amount on the way to a creature (decision #315): each it adds keeps the amount it was read with.
                var readsOwnAmount = false;
                var first = spawns?.Count ?? 0;
                var changeableSetUp = new HashSet<string>(StringComparer.Ordinal);
                // The powers its code applies to a creature it made before that creature joins (decision #346: Surprise's Heist on its Fat Gremlin),
                // by the made creature's local, and the ones whose power, amount, condition or rounds it can't read (its creature then unread).
                var madePowers = new Dictionary<string, List<(PowerId Power, int Amount)>>(StringComparer.Ordinal);
                var madePowersUnread = new HashSet<string>(StringComparer.Ordinal);
                static bool Adds(ProgramStep step) => step is CommandStep { Command.FullName: "CreatureCmd.Add" } || step is LoopStep loop && loop.Body.Any(Adds);
                void Walk(IReadOnlyList<ProgramStep> steps, Dictionary<string, List<(string Property, object? Value)>> setUp, IReadOnlyDictionary<string, object?> bound)
                {
                    foreach (var step in steps)
                    {
                        // A test a play can change is never decided on the board (decision #315): its own amount is asked as the death runs; anything
                        // else makes the creature it adds unread (the death unknown).
                        var (testsOwnAmount, changeable) = step.Condition == null ? (false, null) : SpawnInputs(step.Condition, powerType, program);
                        if (changeable != null)
                        {
                            if (Adds(step)) Unread("changeable", step);
                            madePowersUnread.UnionWith(MadeTargets(step));
                            continue;
                        }
                        readsOwnAmount |= testsOwnAmount && Adds(step);
                        var holds = step.Condition == null ? true : ProgramEvaluator.Holds(step.Condition, board, program, bound);
                        if (holds == null) madePowersUnread.UnionWith(MadeTargets(step));
                        if (holds == null && Adds(step)) Unread("unread", step);
                        // Its amount's test not holding on the board: the read step asks it again as the death runs (the same amount, the same
                        // answer); should a play make it hold, the creature isn't read.
                        if (holds == false && testsOwnAmount && Adds(step)) Unread("asked as it dies", step);
                        if (holds != true) continue;
                        switch (step)
                        {
                            // A foreach applying powers to a creature it made (Surprise's Heist for each of its owner's Thievery): its body once per item of
                            // its collection on the board, the item its `each` (each.DynamicVars.Gold.IntValue); a collection it can't read leaves the
                            // creature unread, never added without them.
                            case LoopStep loop when loop.Items != null && !Adds(loop) && MadeTargets(loop).ToList() is { Count: > 0 } targets:
                                if (ProgramEvaluator.Items(loop.Items, board, program) is not { } items) madePowersUnread.UnionWith(targets);
                                else foreach (var item in items)
                                    Walk(loop.Body, setUp, new Dictionary<string, object?>(bound) { ["each"] = item });
                                break;
                            case CommandStep { Command.FullName: "PowerCmd.Apply" } apply when MadeTarget(apply) is { } madeKey:
                                if (MadePower(apply, board, program, bound) is { } given)
                                    (madePowers.TryGetValue(madeKey, out var already) ? already : madePowers[madeKey] = new List<(PowerId, int)>()).Add(given);
                                else madePowersUnread.Add(madeKey);
                                break;
                            case LoopStep loop:
                                // A counter loop (for i < n): each round makes and adds its own creature.
                                if (loop.While != null && SpawnInputs(loop.While, powerType, program) is var (boundReadsAmount, boundChangeable)
                                    && (boundChangeable != null || boundReadsAmount))
                                {
                                    if (Adds(loop)) Unread("changeable", loop);
                                    continue;
                                }
                                if (CounterRounds(loop, board, program, bound) is not { } rounds)
                                {
                                    if (Adds(loop)) Unread("a loop", loop);
                                    continue;
                                }
                                for (var round = 0; round < rounds; round++)
                                    Walk(loop.Body, new Dictionary<string, List<(string, object?)>>(setUp, StringComparer.Ordinal), InRound(loop, round, bound));
                                break;
                            // A property set on a monster the code makes before it joins: kept for that monster's CreatureCmd.Add.
                            case StoreStep made when made.Field.StartsWith(ProgramReader.MadeMonsterPrefix, StringComparison.Ordinal):
                            {
                                var monsterClass = made.Field[ProgramReader.MadeMonsterPrefix.Length..made.Field.LastIndexOf('.')];
                                var property = made.Field[(made.Field.LastIndexOf('.') + 1)..];
                                // A value a play can change (decision #315): its own amount (Stock's StockAmount = Amount - 1) kept as read with; any
                                // other input leaves the monster unread.
                                var (setUpReadsAmount, setUpChangeable) = SpawnInputs(made.Value, powerType, program);
                                readsOwnAmount |= setUpReadsAmount;
                                if (setUpChangeable != null) changeableSetUp.Add(monsterClass);
                                setUp[monsterClass] = (setUp.TryGetValue(monsterClass, out var earlier) ? earlier : new List<(string, object?)>())
                                    .Append((property, ProgramEvaluator.Value(made.Value, board, program, bound))).ToList();
                                break;
                            }
                            case CommandStep { Command.FullName: "CreatureCmd.Add" } add:
                            {
                                var madeClass = add.Values.Count > 0 ? ProgramReader.MadeMonster(add.Values[0]) : null;
                                var name = SpawnedMonster(add) ?? madeClass;
                                if (name == null || MonsterType(name) is not { } type)
                                {
                                    Unread("unread", add);
                                    continue;
                                }
                                if (madeClass != null && changeableSetUp.Contains(madeClass))
                                {
                                    Unread("changeable", add);
                                    continue;
                                }
                                var properties = madeClass != null && setUp.TryGetValue(madeClass, out var set) ? set : NoSetUp;
                                var monster = madeClass != null ? SetUp(type, properties, combat) : CanonicalMonster(type);
                                if (monster == null)
                                {
                                    Unread("set up", add);
                                    continue;
                                }
                                // Made as it's added (Add<T>, Add(monster, ...)), its HP is none the creatures this death added before it joined with; a
                                // creature made earlier (CombatState.CreateCreature, then Add(creature): Surprise's Fat Gremlin) was given its HP then.
                                var madeAsAdded = add.Command.GenericArguments.Count == 1 || madeClass != null;
                                // A creature made earlier joins with the powers its code applied to it first (decision #346), or is unread without them.
                                var made = add.Values.Count > 0 && add.Values[0] is StoredValue madeCreature ? ProgramReader.LocalKey(madeCreature) : null;
                                if (made != null && madePowersUnread.Contains(made))
                                {
                                    Unread("powers", add);
                                    continue;
                                }
                                var spawn = Spawn(type, monster, combat, taken);
                                if (made != null && madePowers.TryGetValue(made, out var applied))
                                    foreach (var (power, amount) in applied) spawn = spawn with { Powers = spawn.Powers.Add(power, delta: amount) };
                                var (rolled, unrolled) = JoiningCanTransitionAway(type, properties, combat);
                                var (slot, slotName) = SlotOf(add, combat, board, program, bound, slotKnown);
                                (spawns ??= new List<SimSpawn>()).Add(spawn with
                                {
                                    Source = source, Monster = name, UniqueFromEarlier = madeAsAdded, At = add.Offset,
                                    Slot = slot, Spawns = JoinedSpawnsOf(type, properties, spawn.Powers, combat, depth, slot, slotName),
                                    RolledCanTransitionAway = rolled, UnrolledCanTransitionAway = unrolled,
                                });
                                break;
                            }
                        }
                    }
                }
                Walk(program.Steps, new Dictionary<string, List<(string, object?)>>(StringComparer.Ordinal), parameters);
                if (readsOwnAmount && spawns != null)
                    for (var index = first; index < spawns.Count; index++) spawns[index] = spawns[index] with { ReadAtAmount = power.Amount };
            }
            catch
            {
                Unread("unread");
            }
        }
        // What follows each one's joining: a listener of Hook.AfterCreatureAddedToCombat the simulator runs no model for makes it unknown; the powers
        // the fight's own listeners give it join with it (decision #695).
        if (spawns != null && JoinReadingOf(combat) is { } joining && (joining.Unread != null || joining.Powers != null))
            for (var index = 0; index < spawns.Count; index++) spawns[index] = spawns[index] with { JoinUnread = joining.Unread, JoinPowers = joining.Powers };
        return spawns;
    }

    /// <summary>
    /// What the fight's listeners of Hook.AfterCreatureAddedToCombat do to an enemy joining it, as the adapter reads them (decision #695): why what
    /// follows isn't simulated (<see cref="Unread"/>), or the powers the fight's own listeners give it (<see cref="Powers"/>, null for none).
    /// </summary>
    internal sealed record JoinReading(string? Unread, IReadOnlyList<SimJoinPower>? Powers);

    private static readonly JoinReading NothingOnJoining = new(null, null);

    /// <summary>
    /// What the fight's listeners do to an enemy joining it (<see cref="JoinReading"/>), as they stand on the board read (a creature's powers change
    /// during the fight; each fight listener's code is read once: <see cref="FightListenerRules"/>).
    /// </summary>
    internal static JoinReading JoinReadingOf(ICombatState combat) => ReadJoining(combat);

    /// <summary>
    /// The fight's hook listeners (the hook's own loop, in its order) whose class overrides AfterCreatureAddedToCombat: one the simulator runs a model
    /// for is run there (SimEngine.AddedToCombat); one of the fight itself, on no creature (the run's modifiers, a Dread act's dominion: CombatState's
    /// listeners after every creature's), is read from its code (<see cref="FightListenerRules"/>); the first of any other (a hand-written one is
    /// reviewed for each hook it leaves out: Sandpit's only moves creatures on screen), or a fight listener whose code isn't read so, makes what
    /// follows a creature joining unknown, with why.
    /// </summary>
    private static JoinReading ReadJoining(ICombatState combat)
    {
        try
        {
            List<SimJoinPower>? powers = null;
            foreach (var model in combat.IterateHookListeners())
            {
                if (model.GetType().GetMethod(nameof(AbstractModel.AfterCreatureAddedToCombat), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public) is not { } method
                    || method.DeclaringType == typeof(AbstractModel) || SimModels.Has(SimReaders.ModelName(model))) continue;
                if (!IsFightListener(model) || FightListenerRules(model.GetType()) is not { } rules)
                    return new JoinReading($"{SimReaders.ModelName(model)}'s AfterCreatureAddedToCombat isn't simulated: what it does to a creature joining the fight isn't known"
                        + (IsFightListener(model) && FightListenerGap(model.GetType()) is { } gap ? $" ({gap})" : ""), null);
                foreach (var rule in rules)
                    switch (OnTheBoard(rule, model, combat))
                    {
                        case null:
                            return new JoinReading($"{SimReaders.ModelName(model)}'s {rule.Power} for a creature joining the fight isn't decided on this board", null);
                        case { } given when given.Amount != 0:
                            (powers ??= new List<SimJoinPower>()).Add(given);
                            break;
                    }
            }
            return powers == null ? NothingOnJoining : new JoinReading(null, powers);
        }
        catch
        {
            return new JoinReading("the fight's listeners couldn't be read for a creature joining it", null);
        }
    }

    /// <summary>
    /// A fight listener's power for an enemy joining on this board (decision #701): its amount (a constant, or a number of the room the fight is in, worked
    /// out once here: Waterfall Giant's dominion's Explosive by its encounter), given where its tests of the room hold (0 where one doesn't: nothing given),
    /// and the power that keeps it off the creature carried for the simulator to test as it joins; null where the board can't tell one of them.
    /// </summary>
    internal static IReadOnlyList<SimJoinPower>? FightListenerPowersOn(AbstractModel listener, ICombatState combat)
    {
        if (FightListenerRules(listener.GetType()) is not { } rules) return null;
        var given = new List<SimJoinPower>();
        foreach (var rule in rules)
        {
            if (OnTheBoard(rule, listener, combat) is not { } power) return null;
            given.Add(power);
        }
        return given;
    }

    /// <summary>One rule of a fight listener on this board (<see cref="FightListenerPowersOn"/>): null where the board can't tell it.</summary>
    private static SimJoinPower? OnTheBoard(FightJoinRule rule, AbstractModel model, ICombatState combat)
    {
        foreach (var (field, holds) in rule.OnBoard)
            switch (SimReaders.FightBoardValue(model, field, combat))
            {
                case null: return null;
                case var value when value != 0m != holds: return new SimJoinPower(rule.Power, Amount: 0);
            }
        var amount = rule.Amount switch
        {
            HookConstant constant => constant.Value,
            HookField { Field: var field } => SimReaders.FightBoardValue(model, field, combat),
            _ => null,
        };
        return amount is { } known ? new SimJoinPower(rule.Power, (int)known) { Without = rule.Without } : null;
    }

    /// <summary>
    /// A listener of the fight itself, on no creature and no card (CombatState.IterateHookListeners' modifiers, badges, run models and a Dread act's
    /// dominion), named by what it isn't, so a kind main doesn't have (the dominion) needs no name of its own.
    /// </summary>
    private static bool IsFightListener(AbstractModel model) =>
        model is not (PowerModel or RelicModel or CardModel or OrbModel or MonsterModel or AfflictionModel or EnchantmentModel or PotionModel);

    /// <summary>
    /// A power a fight listener's AfterCreatureAddedToCombat gives an enemy joining (decisions #695, #701), as its code reads: the power, its amount (a
    /// constant, or a board field of a number of the room the fight is in), the power that keeps it off the creature (its filter's !c.HasPower&lt;T&gt;()),
    /// and its tests of the room the fight is in (board fields, each holding or not).
    /// </summary>
    internal sealed record FightJoinRule(PowerId Power, HookValue Amount)
    {
        public PowerId? Without { get; init; }

        public IReadOnlyList<(string Field, bool Holds)> OnBoard { get; init; } = Array.Empty<(string, bool)>();
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, (IReadOnlyList<FightJoinRule>? Rules, string? Gap)> FightListenerReadings = new();

    /// <summary>
    /// The powers a fight listener's AfterCreatureAddedToCombat gives an enemy joining (decisions #695, #701), read from its code (HookReader, its own
    /// virtual methods dispatched as the call does: DominionModel's AfterEnemiesEnteredCombat, which Kaiser Crab's dominion overrides): each step a
    /// PowerCmd.Apply by no one on the creature added (HookTarget.Added), of a constant amount or a number of the room the fight is in (Waterfall Giant's
    /// dominion's Explosive by its encounter), on no condition, or on that creature not being on the players' side, not having a power (its Minion), and
    /// tests of the room the fight is in; none where its code does nothing to an enemy. Null where any of its steps is anything else, or the hook isn't read:
    /// that listener's join is unknown.
    /// </summary>
    internal static IReadOnlyList<FightJoinRule>? FightListenerRules(Type type) => FightListenerReadings.GetOrAdd(type, ReadFightListener).Rules;

    private static string? FightListenerGap(Type type) => FightListenerReadings.GetOrAdd(type, ReadFightListener).Gap;

    private static (IReadOnlyList<FightJoinRule>? Rules, string? Gap) ReadFightListener(Type type)
    {
        try
        {
            var reading = HookReader.Read(type, RuntimeCode.Read);
            var hook = reading.Hooks.FirstOrDefault(each => each.Hook == nameof(HookName.AfterCreatureAddedToCombat));
            if (hook is not { Translated: true }) return (null, hook?.Gap ?? "its AfterCreatureAddedToCombat isn't read");
            var rules = new List<FightJoinRule>();
            foreach (var step in reading.Spec.Of(HookName.AfterCreatureAddedToCombat)?.Steps ?? (IReadOnlyList<HookStep>)Array.Empty<HookStep>())
            {
                if (step is not ApplyPowerStep { Target: HookTarget.Added, GoesAtZero: false, Temporary: null, By.Who: HookWho.NoOne } apply
                    || apply.Amount is not (HookConstant or HookField)
                    || apply.Amount is HookField { Field: var amountField } && !(amountField.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal) && HookReader.IsBoardNumber(type.Name, amountField))
                    || PowerType(apply.Power) is not { } powerType)
                    return (null, $"a step it takes isn't a power on the creature added of an amount read: {step.GetType().Name}");
                var rule = new FightJoinRule(PowerId.Of(powerType.Name), apply.Amount);
                var holds = true;
                foreach (var test in AllOf(apply.When))
                    switch (Plain(test))
                    {
                        // The creature added on the players' side (DominionModel's and Murderous's creature.Side == Player returns): never, as an enemy joins.
                        case HookFactValue { Fact: HookFact.CreatureOnPlayersSide, Creature.Who: HookWho.Asked }:
                            holds = false;
                            break;
                        case HookNot { Inner: HookFactValue { Fact: HookFact.CreatureOnPlayersSide, Creature.Who: HookWho.Asked } }:
                            break;
                        // The creature added without a power (Waterfall Giant's dominion's Where(c => !c.HasPower<MinionPower>())): tested as it joins.
                        case HookNot { Inner: HookFactValue { Fact: HookFact.CreatureHasPower, Creature.Who: HookWho.Asked, Of: { } without } }
                            when rule.Without == null || rule.Without == PowerId.Of(without):
                            rule = rule with { Without = PowerId.Of(without) };
                            break;
                        // A test of the room the fight is in (its is CombatRoom), decided on the board.
                        case HookMath { Operation: HookOperation.NotEqual, Left: HookField { Field: var boardField }, Right: HookConstant { Value: 0m } }
                            when boardField.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal):
                            rule = rule with { OnBoard = rule.OnBoard.Append((boardField, true)).ToList() };
                            break;
                        case HookNot { Inner: var negated } when HookBound.Through(negated) is HookMath { Operation: HookOperation.NotEqual, Left: HookField { Field: var notBoardField }, Right: HookConstant { Value: 0m } }
                            && notBoardField.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal):
                            rule = rule with { OnBoard = rule.OnBoard.Append((notBoardField, false)).ToList() };
                            break;
                        case HookConstant { Value: not 0m }:
                            break;
                        case HookConstant:
                            holds = false;
                            break;
                        default:
                            return (null, $"a step's condition isn't read as an enemy joins: {test}");
                    }
                if (holds) rules.Add(rule);
            }
            return (rules, null);
        }
        catch (Exception exception)
        {
            return (null, $"its code couldn't be read: {exception.GetType().Name}");
        }
    }

    /// <summary>The tests a condition ands (none: always), each as it's read.</summary>
    private static IEnumerable<HookValue> AllOf(HookValue? when) => when switch
    {
        null => Array.Empty<HookValue>(),
        HookTest { Test: var test } => AllOf(test),
        HookBound bound => AllOf(bound.Value),
        HookMath { Operation: HookOperation.And, Left: var left, Right: var right } => AllOf(left).Concat(AllOf(right)),
        _ => new[] { when },
    };

    /// <summary>A test without the places it's asked at (HookTest), a not of a not its test.</summary>
    private static HookValue Plain(HookValue test) => test switch
    {
        HookTest { Test: var inner } => Plain(inner),
        HookBound bound => Plain(bound.Value),
        HookNot { Inner: var negated } => Plain(negated) is HookNot { Inner: var twice } ? twice : new HookNot(Plain(negated)),
        _ => test,
    };


    /// <summary>A counter loop's rounds (for i &lt; n, n worked out on the power's board), or null for any other loop or a bound it can't work out.</summary>
    private static int? CounterRounds(LoopStep loop, ProgramBoard board, ModelProgram program, IReadOnlyDictionary<string, object?> parameters)
    {
        if (loop.Items != null || loop.While is not { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] }) return null;
        // Its counter's start and step as its code has them (decision #539): one that isn't a constant going up can't be told.
        return Number(ProgramEvaluator.Value(bound.Right, board, program, parameters)) is { } most ? ProgramEvaluator.CounterRounds(loop.Counter, (int)most, bound.Operator == Comparison.LessOrEqual) : null;
    }

    /// <summary>
    /// A counter loop's <paramref name="bound"/> names in its round <paramref name="round"/>: its counter (the local its test compares) at its start plus
    /// that many steps, what a value of the round reads (decision #887: Infested's GetWrigglerSlotName(i)); as they were where its counter isn't followed.
    /// </summary>
    internal static IReadOnlyDictionary<string, object?> InRound(LoopStep loop, int round, IReadOnlyDictionary<string, object?> bound) =>
        loop is { While.Terms: [[{ Test: CompareValue { Left: NamedValue counter } }]], Counter: { Start: ConstantValue start, Step: ConstantValue step } }
            ? new Dictionary<string, object?>(bound, StringComparer.Ordinal) { [counter.Name] = (decimal)(start.Value + round * step.Value) } : bound;

    private static readonly IReadOnlyDictionary<string, object?> NothingBound = new Dictionary<string, object?>(StringComparer.Ordinal);

    /// <summary>
    /// The slot CreatureCmd.Add puts its creature in (decisions #416, #887), and its name where it's known: its slot argument, or the one
    /// CombatState.CreateCreature made the creature it's given with (Surprise's Fat Gremlin); none given is outside the encounter's slots. The encounter's
    /// next free one (MoveConditions.IsNextFreeSlot), or a name the code gives (<see cref="IsFixedSlot"/>), worked out on the board, one of the
    /// encounter's (Named) or not (Outside). Anything else isn't read, nor is the adder's own slot where <paramref name="slotKnown"/> is false.
    /// </summary>
    internal static (SimSpawnSlot Slot, string? Name) SlotOf(CommandStep add, ICombatState combat, ProgramBoard board, ModelProgram program,
        IReadOnlyDictionary<string, object?> bound, bool slotKnown = true)
    {
        if (SlotArgument(add) is not { } slot) return (SimSpawnSlot.Unread, null);
        if (MoveConditions.IsNextFreeSlot(slot)) return (SimSpawnSlot.Free, null);
        if (!IsFixedSlot(slot) || !slotKnown && slot.Parts().Any(IsSlotName)) return (SimSpawnSlot.Unread, null);
        if (!ProgramEvaluator.Told(slot, board, program, bound, out var told)) return (SimSpawnSlot.Unread, null);
        if (told is not string name) return (told == null ? SimSpawnSlot.Outside : SimSpawnSlot.Unread, null);
        try { return (combat.Encounter?.Slots.Contains(name) == true ? SimSpawnSlot.Named : SimSpawnSlot.Outside, name); }
        catch (Exception exception) when (exception is InvalidOperationException or NullReferenceException) { return (SimSpawnSlot.Unread, null); }
    }

    /// <summary>
    /// The value of the slot <paramref name="add"/>'s creature is made with: its own argument (NullValue for none given), or CombatState.CreateCreature's for
    /// a creature made before; null where that one isn't made there.
    /// </summary>
    private static ProgramValue? SlotArgument(CommandStep add)
    {
        if (add.Command.ParameterTypes is [nameof(Creature)])
            return add.Values is [var given] && StepValues.Unstored(given) is QueryValue { Name: nameof(CombatState.CreateCreature), Arguments: [_, _, var madeIn] } ? madeIn : null;
        var parameters = add.Command.GenericArguments.Count == 1 ? 2 : 4;
        return add.Values.Count < parameters ? new NullValue() : add.Values[parameters - 1];
    }

    /// <summary>How an add's slot is read, without a board (SpawnTests' scan of every spawner): Free, the fixed value its code gives, or Unread.</summary>
    internal static string SlotKindOf(CommandStep add) => SlotArgument(add) switch
    {
        null => nameof(SimSpawnSlot.Unread),
        var slot when MoveConditions.IsNextFreeSlot(slot) => nameof(SimSpawnSlot.Free),
        var slot when IsFixedSlot(slot) => StepValues.Unstored(slot)!.ToString()!,
        _ => nameof(SimSpawnSlot.Unread),
    };

    private static bool IsSlotName(ProgramValue part) => part is QueryValue { Name: nameof(Creature.SlotName), IsProperty: true };

    /// <summary>
    /// The slot is the same whenever the creature joins: a name in the code ("illusion", "sneaky"), the slot its power's owner stands in
    /// (this.Owner.SlotName, given as a creature is made and never after: Stock's), or what a static method of the game makes of a constant or
    /// a loop's counter (PhrogParasiteElite.GetWrigglerSlotName(i)).
    /// </summary>
    private static bool IsFixedSlot(ProgramValue slot) => StepValues.Unstored(slot) switch
    {
        NullValue or NamedValue => true,
        QueryValue { Name: nameof(Creature.SlotName), IsProperty: true, Of: QueryValue { Name: nameof(PowerModel.Owner), IsProperty: true, Of: NamedValue { Name: "this" } } } => true,
        QueryValue { Of: null, IsProperty: false } made => made.Arguments.All(argument => StepValues.Unstored(argument) is ConstantValue or NamedValue),
        _ => false,
    };

    /// <summary>
    /// The monster a CreatureCmd.Add adds, by its class's name: its type argument, or the ModelDb.Monster&lt;T&gt;() a creature it's given was
    /// made from (CombatState.CreateCreature). Null for a monster given as a model the code makes and sets up first (ProgramReader.MadeMonster).
    /// </summary>
    internal static string? SpawnedMonster(CommandStep add)
    {
        if (add.Command.GenericArguments is [var generic]) return generic;
        if (add.Command.ParameterTypes is not [nameof(Creature), ..] || add.Values.Count == 0) return null;
        return add.Values[0].Parts().OfType<QueryValue>().FirstOrDefault(query => query is { Name: nameof(ModelDb.Monster), Type: nameof(ModelDb), GenericArguments.Count: 1 })?.GenericArguments[0];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type?> MonsterTypes = new();

    private static Type? MonsterType(string name) => MonsterTypes.GetOrAdd(name, simple =>
        typeof(MonsterModel).Assembly.GetTypes().FirstOrDefault(type => type.Name == simple && typeof(MonsterModel).IsAssignableFrom(type) && !type.IsAbstract));

    /// <summary>The canonical monster of a class (ModelDb.Monster&lt;T&gt;()).</summary>
    private static MonsterModel? CanonicalMonster(Type type) => typeof(ModelDb).GetMethod(nameof(ModelDb.Monster))!.MakeGenericMethod(type).Invoke(null, null) as MonsterModel;

    /// <summary>
    /// The monsters set up before they join, per fight (each made once: ModelDb.Monster&lt;T&gt;().ToMutable() with its properties set as the code sets
    /// them), by class and what's set: what their HP, starting powers and first move are read from.
    /// </summary>
    private static readonly ConditionalWeakTable<ICombatState, System.Collections.Concurrent.ConcurrentDictionary<string, MonsterModel?>> SetUpMonsters = new();

    /// <summary>
    /// A copy of the monster of <paramref name="type"/> with each property set as the code sets it before the monster joins (Wriggler.StartStunned,
    /// Axebot.StockAmount), through the property's own setter: the game's own code works out its HP and starting powers from it. Null when a
    /// property can't be set (none of that name, a value of another kind).
    /// </summary>
    private static MonsterModel? SetUp(Type type, IReadOnlyList<(string Property, object? Value)> properties, ICombatState combat)
    {
        var key = type.Name + ":" + string.Join(";", properties.Select(property => property.Property + "=" + property.Value));
        return SetUpMonsters.GetOrCreateValue(combat).GetOrAdd(key, _ => MadeMonster(type, properties));
    }

    /// <summary>A new copy of the monster of <paramref name="type"/> (ModelDb.Monster&lt;T&gt;().ToMutable()) with each property set as SetUp sets it; null as there.</summary>
    private static MonsterModel? MadeMonster(Type type, IReadOnlyList<(string Property, object? Value)> properties)
    {
        if (CanonicalMonster(type)?.ToMutable() is not { } monster) return null;
        foreach (var (name, value) in properties)
        {
            var property = type.GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (property?.SetMethod == null || Number(value) is not { } number) return null;
            object? given = property.PropertyType == typeof(bool) ? number != 0m
                : property.PropertyType == typeof(int) ? (int)number
                : property.PropertyType == typeof(decimal) ? number
                : null;
            if (given == null) return null;
            property.SetValue(monster, given);
        }
        return monster;
    }

    /// <summary>What a monster joining holds as its next move's MoveState.CanTransitionAway (JoiningCanTransitionAway), per fight, by class and what's set.</summary>
    private static readonly ConditionalWeakTable<ICombatState, System.Collections.Concurrent.ConcurrentDictionary<string, (bool? Rolled, bool? Unrolled)>> JoiningTransitions = new();

    /// <summary>
    /// Whether the next move a monster joining holds can transition away (decision #830: what a stun on it asks, SimEngine.StunTakes), as CreatureCmd.Add
    /// leaves it on both branches. <c>Unrolled</c>, joining on the enemies' turn: the move a new monster holds before its first roll (MonsterModel.NextMove's
    /// first value). <c>Rolled</c>, joining on the players' turn, where CombatManager.AfterCreatureAdded rolls its first move: the first move its rules give
    /// (MonsterMoveStateMachine.FindNextMoveState keeps an initial state that's a move, else walks its branches to one), never made yet, so false only for
    /// one it must make once first (MoveState.MustPerformOnceBeforeTransitioning); where the branches reach moves that differ there, null. Read on a copy
    /// set up as <paramref name="properties"/> sets it (MadeMonster), on a creature of its own off the board, its machine made as AddCreature makes it
    /// (MonsterModel.SetUpForCombat). Null where it can't be read.
    /// </summary>
    internal static (bool? Rolled, bool? Unrolled) JoiningCanTransitionAway(Type type, IReadOnlyList<(string Property, object? Value)> properties, ICombatState combat)
    {
        var key = type.Name + ":" + string.Join(";", properties.Select(property => property.Property + "=" + property.Value));
        return JoiningTransitions.GetOrCreateValue(combat).GetOrAdd(key, _ => ReadJoiningCanTransitionAway(type, properties, combat));
    }

    private static (bool? Rolled, bool? Unrolled) ReadJoiningCanTransitionAway(Type type, IReadOnlyList<(string Property, object? Value)> properties, ICombatState combat)
    {
        try
        {
            if (MadeMonster(type, properties) is not { } monster) return (null, null);
            _ = new Creature(monster, MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slotName: null) { CombatState = combat };
            monster.SetUpForCombat();
            var unrolled = CanTransitionAway(monster.NextMove);
            if (monster.MoveStateMachine is not { } machine || IntentReader.Graph(machine, monster) is not { } graph) return (null, unrolled);
            // Its initial state, which its list of states may not hold (Myte's INIT_MOVE): IntentReader.InitialNode.
            var initial = graph.Nodes.ContainsKey(graph.InitialId) ? null : IntentReader.InitialNode(machine, monster);
            var firstMoves = new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var waiting = new Stack<string>();
            waiting.Push(graph.InitialId);
            while (waiting.Count > 0)
            {
                var id = waiting.Pop();
                if (!seen.Add(id)) continue;
                switch (graph.Nodes.GetValueOrDefault(id) ?? (id == graph.InitialId ? initial : null))
                {
                    case MoveNodeMove: firstMoves.Add(id); break;
                    case MoveNodeRandom random: foreach (var branch in random.Branches) waiting.Push(branch.To); break;
                    case MoveNodeConditional conditional: foreach (var branch in conditional.Branches) waiting.Push(branch.To); break;
                    // A state the graph doesn't hold (an empty next state goes back to the initial one): not read.
                    default: return (null, unrolled);
                }
            }
            var each = firstMoves.Select(id => machine.States.GetValueOrDefault(id) is MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState move ? CanTransitionAway(move) : null).Distinct().ToList();
            return (each is [{ } rolled] ? rolled : null, unrolled);
        }
        catch (Exception exception)
        {
            ModEntry.Log.Detail($"[sim] the first move of a {type.Name} joining couldn't be read: {exception.GetType().Name}: {exception.Message}");
            return (null, null);
        }
    }

    /// <summary>A monster added as its class makes it, nothing set on it first.</summary>
    private static readonly IReadOnlyList<(string Property, object? Value)> NoSetUp = Array.Empty<(string, object?)>();

    /// <summary>
    /// How many creatures deep the adds of creatures that join are read (decision #555): a death adds a creature whose death adds one, whose death adds
    /// one... A creature joining deeper has no adds read, and its death that adds one is unknown (decision #554). Stock's Axebots go two deep (the next
    /// one adds the last, which adds none).
    /// </summary>
    internal const int MaxJoinedSpawnDepth = 3;

    /// <summary>
    /// The creatures a creature joining the fight adds as it dies (SimSpawn.Spawns, decision #555), read as a board creature's are (SpawnsOf): its
    /// monster made and set up as the code adding it sets it up (MadeMonster: Stock's next Axebot, StockAmount = Amount - 1), on a creature of its own
    /// in the fight but not on its board (new Creature, as MonsterRules makes one: nothing added), given each power it joins with as a new one
    /// off the board (ModelDb.Power&lt;T&gt;().ToMutable().ApplyInternal: Stock 1 on the next Axebot), each one's AfterDeath read there. Null where none of
    /// its powers' AfterDeath adds a creature, and where it can't be read or goes deeper than <see cref="MaxJoinedSpawnDepth"/>: a death of it that
    /// adds one is then unknown (ReadModel's SpawnStep), never one that adds none. It stands where it joins (<paramref name="slotName"/>: Stock's next
    /// Axebot takes the slot of the one that died, and the one after it the same), its slot not known where only that it's a free one is, or nothing is.
    /// </summary>
    private static List<SimSpawn>? JoinedSpawnsOf(Type type, IReadOnlyList<(string Property, object? Value)> properties, PowerSet powers, ICombatState combat, int depth,
        SimSpawnSlot slot, string? slotName)
    {
        if (powers.Count == 0) return null;
        try
        {
            var givers = new List<(Type Power, int Amount)>();
            foreach (var entry in powers.Items)
            {
                if (PowerType(entry.Name.Name) is not { } powerType) return null;
                givers.Add((powerType, entry.Amount));
            }
            // None whose death adds one: nothing to read (most creatures that join).
            if (!givers.Any(giver => ModelPrograms.Of(giver.Power, "AfterDeath").All().Any(step => step is CommandStep { Command.FullName: "CreatureCmd.Add" }))) return null;
            if (depth + 1 > MaxJoinedSpawnDepth || MadeMonster(type, properties) is not { } monster) return null;
            var creature = new Creature(monster, MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slotName) { CombatState = combat };
            foreach (var (powerType, amount) in givers)
            {
                if (Canonical(powerType)?.ToMutable() is not { } power) return null;
                power.ApplyInternal(creature, amount, silent: true);
            }
            return SpawnsOf(creature, combat, gaps: null, depth: depth + 1, slotKnown: slot is SimSpawnSlot.Named or SimSpawnSlot.Outside);
        }
        catch (Exception exception)
        {
            ModEntry.Log.Detail($"[sim] what a {type.Name} that joins adds as it dies couldn't be read: {exception.GetType().Name}: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// A monster joining: every HP it can start with, equally likely (Creature.SetUniqueMonsterHpValue: a value in its range no enemy in the
    /// fight has, from all of them when none is free; the creatures the same death adds exclude each other in the engine: SimSpawn.UniqueFromEarlier),
    /// scaled for the players (ScaleMonsterHpForMultiplayer), each value before the scaling kept (SimSpawn.RawHp); and the powers its AfterAddedToRoom
    /// gives itself.
    /// </summary>
    private static SimSpawn Spawn(Type type, MonsterModel monster, ICombatState combat, IReadOnlySet<int> taken, CombatSide? side = null)
    {
        var players = combat.Players.Count;
        var act = combat.RunState.CurrentActIndex;
        var range = Enumerable.Range(monster.MinInitialHp, monster.MaxInitialHp - monster.MinInitialHp + 1).ToList();
        var free = range.Where(hp => !taken.Contains(hp)).ToList();
        if (free.Count == 0) free = range;
        int Scaled(int hp) => players == 1 ? hp : (int)Creature.ScaleHpForMultiplayer(hp, combat.Encounter, players, act);
        var hps = free.Select(Scaled).ToList();
        // The whole range too (decision #597): what the engine picks from as it joins, less what the enemies in the fight then have.
        return new SimSpawn(Combat.TurnEndModel.SafeTitle(monster), hps)
        {
            Powers = StartingPowers(type, monster, side: side), RawHp = players == 1 ? null : free, RangeHp = range.Select(Scaled).ToList(), RangeRawHp = players == 1 ? null : range,
        };
    }

    /// <summary>
    /// The powers a monster's AfterAddedToRoom gives itself (PowerCmd.Apply&lt;T&gt;(base.Creature, amount)), amounts read on the monster as it's set
    /// up, each on its condition read there (Axebot's Stock while its StockAmount is above 0); a power on a condition or of an amount it can't read
    /// isn't given (a gap the spawn scan lists). With <paramref name="side"/>, the side whose turn it is as it joins (decision #592: an enemy's move adds it in
    /// the enemies' turn, Tough Egg's Hatch 2); with none, a test of the side whose turn it is can't be read (a death's spawn joins on either side's turn).
    /// </summary>
    internal static PowerSet StartingPowers(Type type, MonsterModel monster, List<string>? gaps = null, CombatSide? side = null)
    {
        var powers = PowerSet.Empty;
        var program = ModelPrograms.Of(type, "AfterAddedToRoom");
        var board = ProgramBoard.Of(monster) with { Side = side };
        foreach (var apply in program.All().OfType<CommandStep>().Where(command => command.Command.FullName == "PowerCmd.Apply"))
        {
            var holds = apply.Condition == null ? true : ProgramEvaluator.Holds(apply.Condition, board, program);
            if (holds == false) continue;
            if (holds == null || apply.Command.GenericArguments is not [var power] || apply.Values.Count < 3
                || apply.Values[1] is not QueryValue { Name: nameof(MonsterModel.Creature), Of: NamedValue { Name: "this" } }
                || Number(ProgramEvaluator.Value(apply.Values[2], board, program)) is not { } amount || PowerType(power) is not { } powerType)
            {
                gaps?.Add($"{type.Name}: {apply.Name}");
                continue;
            }
            powers = powers.Add(PowerId.Of(powerType.Name), delta: (int)amount);
            powers = AfterAppliedOnItsOwner(powerType, powers, gaps);
        }
        return powers;
    }

    /// <summary>
    /// What a starting power's own AfterApplied gives its owner as it lands (Illusion's Minion, when its owner has none), modelled or not: a creature joins
    /// with its starting powers on it (SimEngine.SpawnPowers), no PowerCmd.Apply run, so nothing runs a read model's AfterApplied there. Each
    /// PowerCmd.Apply&lt;T&gt;(base.Owner, amount), unconditional or on its owner having (or not having) a power, asked of the powers given so far. Any other
    /// of its steps that applies a power is a gap the spawn scan lists.
    /// </summary>
    private static PowerSet AfterAppliedOnItsOwner(Type powerType, PowerSet powers, List<string>? gaps)
    {
        var program = ModelPrograms.Of(powerType, "AfterApplied");
        foreach (var apply in program.All().OfType<CommandStep>().Where(command => command.Command.FullName == "PowerCmd.Apply"))
        {
            bool? holds = apply.Condition == null ? true : OwnerHas(apply.Condition, powers);
            if (holds == false) continue;
            if (holds == null || apply.Command.GenericArguments is not [var power] || apply.Values.Count < 3
                || apply.Values[1] is not QueryValue { Name: nameof(PowerModel.Owner), Of: NamedValue { Name: "this" } }
                || Number(ProgramEvaluator.Value(apply.Values[2], ProgramBoard.Of(Canonical(powerType)!), program)) is not { } amount || PowerType(power) is not { } given)
            {
                gaps?.Add($"{powerType.Name}.AfterApplied: {apply.Name}");
                continue;
            }
            powers = powers.Add(PowerId.Of(given.Name), delta: (int)amount);
        }
        return powers;
    }

    /// <summary>A condition whose every test is its owner having a power (this.Owner.HasPower&lt;T&gt;()), asked of <paramref name="powers"/>; null for any other.</summary>
    private static bool? OwnerHas(ProgramCondition condition, PowerSet powers)
    {
        var any = false;
        foreach (var conjunction in condition.Terms)
        {
            var all = true;
            foreach (var literal in conjunction)
            {
                if (literal.Test is not QueryValue { Name: "HasPower", GenericArguments: [var power], Of: QueryValue { Name: nameof(PowerModel.Owner), Of: NamedValue { Name: "this" } } }
                    || PowerType(power) is not { } type) return null;
                all &= powers.Has(PowerId.Of(type.Name)) == literal.Holds;
            }
            any |= all;
        }
        return any;
    }
}
