using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// Reads an enemy's move rules (MonsterMoveStateMachine) into the pure forecast model (IntentForecast, decision #72): its states,
/// the moves it has been given this fight (StateLog), and each random branch's weight and each condition as they stand now
/// (their game lambdas, pure queries on the enemy's state). Reads, never rolls.
/// </summary>
internal static class IntentReader
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>The forecast for an enemy, or null when there's none to show (dead, no rules, its intent on screen hidden).</summary>
    public static (List<ForecastTurn> Turns, MoveStateMachineView View)? Forecast(Creature enemy)
    {
        if (!enemy.IsAlive || enemy.Monster is not { } monster || monster.MoveStateMachine is not { } machine) return null;
        var current = monster.NextMove;
        // The move on screen is hidden from you: its rules would give it away.
        if (current.Intents.Any(abstractIntent => abstractIntent is HiddenIntent or UnknownIntent)) return null;
        var graph = Graph(machine);
        if (graph == null) return null;
        var log = machine.StateLog.Select(monsterState => monsterState.Id).ToList();
        var turns = IntentForecast.Forecast(graph, Node(current), log);
        return turns.Count == 0 ? null : (turns, new MoveStateMachineView(machine));
    }

    /// <summary>
    /// The move rules as the pure model, or null when they can't be read. With <paramref name="monster"/>, each conditional branch also carries
    /// its condition as the simulator's (MoveConditions, decision #195), for asking a simulated state.
    /// </summary>
    public static MoveGraph? Graph(MonsterMoveStateMachine machine, MonsterModel? monster = null)
    {
        try
        {
            var nodes = new Dictionary<string, MoveNode>();
            foreach (var (id, state) in machine.States)
            {
                if (NodeOf(state, monster) is not { } node) return null; // a kind of state the forecast doesn't know
                nodes[id] = node;
            }
            var initial = Sts2State.Private(machine, ReflectedMembers.InitialState, fallback: null);
            return initial == null ? null : new MoveGraph(nodes, initial.Id);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>A move state as the pure model (MoveGraph's nodes), or null for a kind of state the forecast doesn't know.</summary>
    private static MoveNode? NodeOf(MonsterState state, MonsterModel? monster) => state switch
    {
        MoveState moveState => Node(moveState),
        RandomBranchState randomBranchState => new MoveNodeRandom(randomBranchState.Id, randomBranchState.States.Select(stateWeight => Branch(stateWeight, monster)).ToList()),
        ConditionalBranchState conditionalBranchState => new MoveNodeConditional(conditionalBranchState.Id, Conditions(conditionalBranchState))
        {
            Conditions = monster == null ? null : MoveConditions.BranchesOf(conditionalBranchState).Select(branch => MoveConditions.Of(monster, branch.Lambda)).ToList(),
        },
        _ => null,
    };

    /// <summary>
    /// A machine's initial state as the pure model, where its list of states doesn't hold it (Myte's and Phantasmal Gardener's INIT_MOVE, a branch on
    /// the slot they're in: MonsterMoveStateMachine keeps it apart, and its first roll starts there); null where it can't be read.
    /// </summary>
    internal static MoveNode? InitialNode(MonsterMoveStateMachine machine, MonsterModel? monster = null)
    {
        try { return Sts2State.Private(machine, ReflectedMembers.InitialState, fallback: null) is { } initial ? NodeOf(initial, monster) : null; }
        catch { return null; }
    }

    /// <summary>
    /// An enemy's move rules for comparing its next move (decision #307: SimEnemy.Rules): its graph with each condition as the simulator's, the move on
    /// screen, its moves so far and which moves show an attack (MonsterModel.IntendsToAttack's Attack or Death Blow intent). Null where they can't be
    /// read, or the move on screen is hidden (its rules would give it away). Never a roll: the next move is worked out in the simulation.
    /// </summary>
    public static SimMoveRules? Rules(Creature enemy)
    {
        if (!enemy.IsAlive || enemy.Monster is not { } monster || monster.MoveStateMachine is not { } machine) return null;
        var current = monster.NextMove;
        if (current.Intents.Any(abstractIntent => abstractIntent is HiddenIntent or UnknownIntent)) return null;
        if (Graph(machine, monster) is not { } graph) return null;
        var attacks = machine.States.Values.OfType<MoveState>()
            .Where(move => move.Intents.Any(intent => intent.IntentType is IntentType.Attack or IntentType.DeathBlow)).Select(move => move.Id).ToHashSet(StringComparer.Ordinal);
        return new SimMoveRules(graph, current.Id, machine.StateLog.Select(monsterState => monsterState.Id).ToList(), attacks) { States = StatesKept(monster) };
    }

    /// <summary>
    /// The move states a monster keeps in properties of its own (TerrorEel's TerrorState), by property: what a stun's code names as the move after it
    /// (StunStep.NextMoveOf, decision #571). Null for a monster with none (most).
    /// </summary>
    private static Dictionary<string, string>? StatesKept(MonsterModel monster)
    {
        Dictionary<string, string>? states = null;
        foreach (var property in StateProperties(monster.GetType()))
            if (property.GetValue(monster) is MonsterState state) (states ??= new Dictionary<string, string>(StringComparer.Ordinal))[property.Name] = state.Id;
        return states;
    }

    /// <summary>A monster class's properties that hold a move state (its own, public or not), found once per class.</summary>
    private static PropertyInfo[] StateProperties(Type monster) => StatePropertiesOf.GetOrAdd(monster, type => type
        .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(property => typeof(MonsterState).IsAssignableFrom(property.PropertyType) && property.GetIndexParameters().Length == 0 && property.DeclaringType != typeof(MonsterModel))
        .ToArray());

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo[]> StatePropertiesOf = new();

    private static MoveNodeMove Node(MoveState moveState) =>
        new(moveState.Id, moveState.FollowUpState?.Id ?? moveState.FollowUpStateId) { MustPerformOnce = moveState.MustPerformOnceBeforeTransitioning };

    /// <summary>
    /// A random branch as the pure model: its weight as its lambda gives it now, and with <paramref name="monster"/> that lambda's code as the
    /// simulator's (decision #411: MoveConditions.WeightWays), for asking a simulated state.
    /// </summary>
    private static RandomBranch Branch(RandomBranchState.StateWeight stateWeight, MonsterModel? monster)
    {
        var repeat = stateWeight.repeatType switch
        {
            MoveRepeatType.CanRepeatForever => MoveRepeat.CanRepeatForever,
            MoveRepeatType.CanRepeatXTimes => MoveRepeat.CanRepeatXTimes,
            MoveRepeatType.CannotRepeat => MoveRepeat.CannotRepeat,
            _ => MoveRepeat.UseOnlyOnce,
        };
        float weight;
        try { weight = stateWeight.GetWeight(); } catch { weight = float.NaN; } // its lambda can't answer now: only matters if reached
        return new RandomBranch(stateWeight.stateId, repeat, stateWeight.maxTimes, stateWeight.cooldown, weight)
        {
            Ways = monster == null ? null : MoveConditions.WeightWays(monster, stateWeight.weightLambda),
        };
    }

    /// <summary>Each branch of a conditional state with whether its condition holds now (ConditionalBranch.Evaluate).</summary>
    private static List<(string, bool?)> Conditions(ConditionalBranchState conditionalBranchState)
    {
        var list = new List<(string, bool?)>();
        if (typeof(ConditionalBranchState).GetProperty(ReflectedMembers.ConditionalBranches.Name, Any)?.GetValue(conditionalBranchState) is not System.Collections.IEnumerable branches)
            throw new InvalidOperationException("ConditionalBranchState.States not found");
        foreach (var branch in branches)
        {
            var type = branch.GetType();
            var id = (string)(type.GetField(ReflectedMembers.BranchTo.Name, Any)?.GetValue(branch) ?? throw new InvalidOperationException("ConditionalBranch.id"));
            var evaluate = type.GetMethod(ReflectedMembers.BranchEvaluate.Name, Any) ?? throw new InvalidOperationException("ConditionalBranch.Evaluate");
            bool? holds;
            try { holds = (float)evaluate.Invoke(branch, null)! > 0f; } catch { holds = null; } // only matters if reached
            list.Add((id, holds));
        }
        return list;
    }
}

/// <summary>Looks up a forecast move's game state (for its intents), by id.</summary>
internal sealed class MoveStateMachineView
{
    private readonly MonsterMoveStateMachine _machine;
    public MoveStateMachineView(MonsterMoveStateMachine machine) => _machine = machine;
    public MoveState? Move(string id) => _machine.States.GetValueOrDefault(id) as MoveState;
}
