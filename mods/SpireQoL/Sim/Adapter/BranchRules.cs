using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;

namespace SpireQoL.Sim;

/// <summary>
/// A fact about the running game's code: <see cref="Method"/>, declared on <see cref="Type"/>, names <see cref="Mentions"/> (a type, or a
/// member, by its name) in its body, an async method's state machine included; with no <see cref="Mentions"/>, the type declares the method.
/// </summary>
public sealed record CodeFact(Type Type, string Method, string? Mentions);

/// <summary>
/// A game rule whose code differs between Steam's branches (decision #169), told from the running game's own code (<see cref="Fact"/>, as
/// it is on beta: <see cref="OnBeta"/>), never from its version. <see cref="Sim"/>: the simulator's flag for main's behaviour (SimState.MainRules),
/// or none for a rule the adapter applies itself. The branch checks (GameBranchTests) read every fact on both branches' assemblies: one both
/// branches agree on fails them, so the rule, and main's path with it, comes out once main has caught up.
/// </summary>
public sealed record BranchRule(string Name, CodeFact Fact, bool OnBeta, MainRule Sim, string Why);

/// <summary>Every rule whose game code differs between the branches (decision #169), and which behaviour the running game has.</summary>
internal static class BranchRules
{
    public static readonly BranchRule OmnisliceSplashIsPowered = new(nameof(OmnisliceSplashIsPowered),
        new CodeFact(typeof(ThornsPower), nameof(ThornsPower.BeforeDamageReceived), nameof(Omnislice)), OnBeta: false, MainRule.SplashIsUnpowered,
        "beta's Omnislice splashes a powered hit (ValueProp.Move) with only the damage caps; main's splash is unpowered (Unpowered | Move) through " +
        "every damage modifier, and main's ThornsPower answers it anyway (cardSource is Omnislice): told by that Thorns case, made in the same change");

    public static readonly BranchRule DamageWorkedOutFirst = new(nameof(DamageWorkedOutFirst),
        new CodeFact(typeof(MegaCrit.Sts2.Core.Commands.CreatureCmd), "GetDamageResults", Mentions: null), OnBeta: true, MainRule.HpLossToldAsMade,
        "beta's CreatureCmd.Damage works out what a damage does (GetDamageResults: its redirects, block and HP loss, a dry run) once Hook.BeforeDamageReceived " +
        "is told (v0.115.0 works it out again after the hook; v0.114.0 used what it worked out before), then applies the results and tells the HP-loss " +
        "changes (ApplyDamageResults), Osty's result after his player's; main's works it out as it applies it, each HP-loss change told as it's made, and " +
        "lists Osty's result first: what a model does as it's told of its change (Buffer loses a stack) counts for the phases worked out after it on " +
        "main, and for none of the hit's on beta");

    public static readonly BranchRule DebuffTickSkippedOnTheEnemiesTurnOnly = new(nameof(DebuffTickSkippedOnTheEnemiesTurnOnly),
        new CodeFact(typeof(MegaCrit.Sts2.Core.Commands.PowerCmd), nameof(MegaCrit.Sts2.Core.Commands.PowerCmd.Apply), "get_CurrentSide"), OnBeta: true, MainRule.DebuffSkipsTickOnAnyTurn,
        "beta's PowerCmd.Apply sets a new debuff's SkipNextDurationTick on a creature of the players' side only during the enemies' turn " +
        "(combatState.CurrentSide == CombatSide.Enemy); main's sets it whenever one lands there, so a Weak, Vulnerable or Frail landing on you during " +
        "your own turn keeps its stack through the enemies' turn end on main and ticks down there on beta");

    public static readonly BranchRule PowersStayThroughTheDyingMove = new(nameof(PowersStayThroughTheDyingMove),
        new CodeFact(typeof(MegaCrit.Sts2.Core.Models.MonsterModel), nameof(MegaCrit.Sts2.Core.Models.MonsterModel.PerformMove), nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature.RemoveAllPowersAfterDeath)),
        OnBeta: true, MainRule.PowersGoAtDeath,
        "beta's CreatureCmd.Kill leaves a creature's powers on it while its move runs (IsPerformingMove) and MonsterModel.PerformMove takes them off once " +
        "the move ends; main's Kill takes them off as it dies: a Bowlbug Rock your Thorns kills during its attack still hears its hit fully blocked " +
        "(Imbalanced's AfterDamageGiven) on beta, and doesn't on main. The same change keeps a player killed during their own attack (IsAttacking) in " +
        "the fight's hooks with their powers until AttackCommand.Execute puts them out at its end (decision #456)");

    public static IReadOnlyList<BranchRule> All { get; } = new[]
    {
        OmnisliceSplashIsPowered, DamageWorkedOutFirst, DebuffTickSkippedOnTheEnemiesTurnOnly, PowersStayThroughTheDyingMove,
    };

    private static readonly ConcurrentDictionary<BranchRule, bool> Beta = new();

    /// <summary>The running game has beta's behaviour for this rule: its fact is as it is on beta (main's otherwise).</summary>
    public static bool BetaBehaviour(BranchRule rule) => Beta.GetOrAdd(rule, branchRule => Holds(branchRule.Fact) == branchRule.OnBeta);

    /// <summary>The simulator's flags for main's behaviour in the running game (SimState.MainRules).</summary>
    /// <remarks>Worked out once: the running game's code doesn't change, and it's read on every board read.</remarks>
    public static MainRule MainRulesNow() => MainRules.Value;

    /// <summary>Worked out once by whichever thread asks first (the load's worker: SimAdapter.ReadFightCode), never half-written for another.</summary>
    private static readonly Lazy<MainRule> MainRules = new(() => All.Where(rule => rule.Sim != MainRule.None && !BetaBehaviour(rule))
        .Aggregate(MainRule.None, (flags, rule) => flags | rule.Sim), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Whether the fact holds in the running game's code (false when its method isn't there).</summary>
    internal static bool Holds(CodeFact fact)
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var methods = fact.Type.GetMethods(declared).Where(method => method.Name == fact.Method).ToList();
        if (fact.Mentions == null) return methods.Count > 0;
        foreach (var method in methods)
        {
            // A generic method's body (PowerCmd.Apply<T>'s state machine, a generic type) can't be read here: a fact names what a plain overload says.
            if (method.IsGenericMethodDefinition) continue;
            var body = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType.GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                       ?? (MethodBase)method;
            if (Diagnostics.GameCode.Instructions(body).Any(instruction => Names(instruction.operand, fact.Mentions))) return true;
        }
        return false;
    }

    /// <summary>An instruction's operand names this type or member: itself, its declaring type, or a generic argument.</summary>
    private static bool Names(object? operand, string name) => operand switch
    {
        Type type => type.Name == name || type.IsGenericType && type.GetGenericArguments().Any(argument => argument.Name == name),
        MethodBase method => method.Name == name || method.DeclaringType?.Name == name
                             || method is MethodInfo { IsGenericMethod: true } generic && generic.GetGenericArguments().Any(argument => argument.Name == name),
        FieldInfo field => field.Name == name || field.DeclaringType?.Name == name,
        _ => false,
    };
}
