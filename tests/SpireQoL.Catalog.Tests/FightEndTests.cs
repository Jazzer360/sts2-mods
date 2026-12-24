using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The fight's end inside a turn (decision #301), read from the game's code on both branches: each hook dispatch the simulator runs as a step reaches
/// no one once the fight is ending (its Hook method loops over IterateCombatHookListeners) unless the simulator says it still runs
/// (SimEngine.HooksAfterTheFightEnds: its Hook method loops over IterateHookListeners itself); and each game command the simulator stops for a branch
/// whose fight is over (every translated card command, every read step's command) returns at its start then (its code reads CombatManager.IsEnding,
/// IsOverOrEnding or ShouldSkipCombatEffect before anything it awaits and returns where it holds, or the first thing it awaits is a method of its own
/// class that does: decision #469), or is reviewed below with why stopping it changes nothing; a command with no such guard the simulator follows
/// there as it goes (SimEngine.CommandsFollowedAsTheFightEnds), held to having none.
/// </summary>
public class FightEndTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>
    /// Commands the simulator stops once the fight is over that don't return at their start then, each with why stopping it changes nothing it
    /// predicts (decision #469: read on the path the simulator stops, the whole command).
    /// </summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        ["DamageCmd.Attack"] = "it builds an AttackCommand, whose ExecuteInternal returns at its start once CombatManager.IsOverOrEnding (another class of the Commands namespace)",
        ["ArrowCmd.ShootArrowAtTarget"] = "it returns at its start for a dead target, and a play's target is dead once the fight is ending (every primary enemy is, and the secondary ones die with the last: CreatureCmd.Kill)",
        ["ArrowCmd.TryShootArrow"] = "the arrow sent away and the fight's log of the shot (CombatHistory.ArrowShot), which nothing reads once the fight is over, and Hook.AfterArrowShot (a combat hook: no one once the fight is ending)",
        ["ArrowCmd.ImpaleTarget"] = "it returns at its start for a dead target (the arrow back to its slot), and a play's target is dead once the fight is ending",
        ["CardCmd.Afflict"] = "its guard is that the card is in a combat pile while the fight is ending, and the card the simulator stops it for is the one a draw hook is told of, in its owner's hand (AfflictDrawnCardStep, decision #891)",
        ["CardPileCmd.Add"] = "its guard is that the pile is a combat pile while the fight is ending, and every pile the simulator moves a card into is one (the hand, the draw, discard and exhaust piles)",
        ["CardPileCmd.ShuffleIfNecessary"] = "it awaits the shuffle tutorial's popup first (ShuffleFtueCheck: once a profile, nothing of the fight), then CardPileCmd.Shuffle, which returns at its start once the fight is ending",
        ["CreatureCmd.SetCurrentHp"] = "an execution of the play's target (ExecuteAction), dead once the fight is ending: its HP stays 0 and nothing is told of it, and the CreatureCmd.Kill it calls returns at its start for a creature taken out of the fight (CombatState.RemoveCreature unattaches it)",
        ["PlayerCmd.GainGold"] = "its effects are your gold and Hook.AfterGoldGained (the run's listeners, whatever the fight's state: Dragon Fruit's max HP), which a fight that's over has no prediction left to show",
        ["PotionCmd.TryToProcure"] = "its effects are a potion in your belt and Hook.AfterPotionProcured (the run's listeners, whatever the fight's state: Belt Buckle's Dexterity), which a fight that's over has no prediction left to show",
        ["ArrowCmd.DislodgeArrow"] = "Hook.AfterArrowDislodged (a combat hook: Twine and Yah hear nothing once the fight is ending) and the arrow back to you, which matters to nothing after the fight",
        ["CardCmd.ApplyKeyword"] = "a keyword on a card in hand (Ethereal: it exhausts as the turn ends): no turn end follows a fight that's over",
        ["ArrowCmd.GainArrowSlot"] = "an arrow slot for the fight: nothing reads it once the fight is over",
        ["CardCmd.Enchant"] = "an enchantment on a card the play makes, acting on that card's play: no play follows a fight that's over",
        ["CardCmd.ApplySingleTurnSly"] = "Sly on a card for the turn: a discard of it, which it changes, doesn't follow a fight that's over",
        ["CardCmd.ApplySingleTurnRetain"] = "Retain on a card for the turn: nothing it changes (the flush as the turn ends) follows a fight that's over",
        ["CreatureCmd.Stun"] = "the stunned creature's next move: no move follows a fight that's over",
        ["PowerCmd.Remove"] = "a power off a creature: no turn follows a fight that's over for it to change",
        ["MelodyCmd.LoseAll"] = "a reset of your melodies in the fight's log (MelodiesLostEntry): no play follows a fight that's over to ask them",
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryHookDispatchStopsOnceTheFightEndsAsTheGamesDoes(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var hook = code.Assembly.GetTypes().Single(type => type.FullName == "MegaCrit.Sts2.Core.Hooks.Hook");
        var wrong = new List<string>();
        foreach (var (simulated, gameHooks) in SimEngine.HookDispatches)
            foreach (var gameHook in gameHooks)
            {
                var methods = hook.GetMethods(All).Where(method => method.Name == gameHook).ToList();
                Assert.True(methods.Count > 0, $"No Hook.{gameHook} ({branch})");
                var skips = methods.All(method => Reads(code, hook, method, new HashSet<MethodBase>(), member => member.Name == "IterateCombatHookListeners"));
                var runs = SimEngine.HooksAfterTheFightEnds.ContainsKey(simulated);
                if (skips == runs) wrong.Add($"{simulated} (Hook.{gameHook}): the game's {(skips ? "reaches no one" : "reaches every listener")} once the fight is ending, the simulator's {(runs ? "runs" : "doesn't")}");
            }
        Assert.True(wrong.Count == 0, $"Hook dispatches the simulator stops differently from the game ({branch}):\n" + string.Join("\n", wrong));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCommandTheSimulatorStopsReturnsOnceTheFightIsEnding(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var commands = SimAdapter.CommandsTranslated.Keys.Concat(ReadModel.StoppedOnceTheFightEnds.Values).Distinct()
            .Where(command => !SimEngine.CommandsFollowedAsTheFightEnds.ContainsKey(command)).Order(StringComparer.Ordinal);
        var unguarded = new List<string>();
        foreach (var command in commands)
        {
            var (typeName, name) = (command[..command.IndexOf('.')], command[(command.IndexOf('.') + 1)..]);
            var owner = code.Assembly.GetTypes().SingleOrDefault(type => type.Name == typeName && type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Commands", StringComparison.Ordinal) == true);
            if (owner == null) continue; // a power's own command (PoisonPower.Trigger): its read steps are guarded as their commands are
            var methods = owner.GetMethods(All).Where(method => method.Name == name).ToList();
            if (methods.Count == 0) continue; // not on this branch
            if (methods.Any(method => GuardedAtStart(code, owner, method, new HashSet<MethodBase>()))) continue;
            if (!Reviewed.ContainsKey(command)) unguarded.Add(command);
        }
        Assert.True(unguarded.Count == 0, $"Commands the simulator stops once the fight is over whose code doesn't return at its start then ({branch}):\n" + string.Join("\n", unguarded));
    }

    /// <summary>
    /// The commands the simulator runs as the fight ends (SimEngine.CommandsFollowedAsTheFightEnds, decision #469) don't return at their start then:
    /// one that does on a branch belongs with the commands it stops.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCommandTheSimulatorFollowsAsTheFightEndsGoesOnThen(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var guarded = new List<string>();
        foreach (var command in SimEngine.CommandsFollowedAsTheFightEnds.Keys)
        {
            var (typeName, name) = (command[..command.IndexOf('.')], command[(command.IndexOf('.') + 1)..]);
            var owner = code.Assembly.GetTypes().Single(type => type.Name == typeName && type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Commands", StringComparison.Ordinal) == true);
            var methods = owner.GetMethods(All).Where(method => method.Name == name).ToList();
            Assert.True(methods.Count > 0, $"No {command} ({branch})");
            if (methods.Any(method => GuardedAtStart(code, owner, method, new HashSet<MethodBase>()))) guarded.Add(command);
        }
        Assert.True(guarded.Count == 0, $"Commands the simulator follows as the fight ends that return at their start then ({branch}):\n" + string.Join("\n", guarded));
    }

    private static bool IsEndingGuard(CodeMember member) =>
        member.DeclaringType == "CombatManager" && member.Name is "get_IsEnding" or "get_IsOverOrEnding" or "get_ShouldSkipCombatEffect";

    /// <summary>
    /// The command returns at its start once the fight is ending, on the path the simulator stops (the whole command): its code reads the guard
    /// before anything it awaits (a command or a hook), and the guard holding returns with no other test (CreatureCmd.Heal's
    /// <c>IsEnding &amp;&amp; !creature.IsPlayer</c> stops a monster's heal, not a player's); or the first thing it awaits is a method of its own
    /// class that does so (an overload it hands its arguments to). A guard further on (CreatureCmd.Damage's, around the fight's log only) or in
    /// another method it calls later (GainMaxHp's Heal after SetMaxHp) stops only part of it.
    /// </summary>
    private static bool GuardedAtStart(BranchCode code, Type owner, MethodBase method, HashSet<MethodBase> visiting)
    {
        if (!visiting.Add(method)) return false;
        var body = AsyncBody(method) ?? method;
        var instructions = code.Read(body);
        for (var i = 0; i < instructions.Count; i++)
        {
            var instruction = instructions[i];
            if (!instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } member) continue;
            if (IsEndingGuard(member)) return ReturnsWhenHeld(instructions, i);
            // A finished task returned on an earlier test (PlayerCmd.LoseEnergy's amount <= 0) awaits nothing.
            if (member is { DeclaringType: "Task", Name: "get_CompletedTask" }) continue;
            var callee = code.Callee(body, instruction);
            var ownClass = callee != null && Within(callee.DeclaringType, owner);
            if (ownClass && GuardedAtStart(code, owner, callee!, visiting)) return true;
            if (member.ValueType is "Task" or "Task`1" or "ValueTask" or "ValueTask`1") return false;
        }
        return false;
    }

    /// <summary>
    /// The guard read at <paramref name="at"/> is tested at once, and where it holds the code goes to its return (a leave or a ret, through plain
    /// jumps and the value it returns) with no other test on the way.
    /// </summary>
    private static bool ReturnsWhenHeld(IReadOnlyList<CodeOp> instructions, int at)
    {
        if (at + 1 >= instructions.Count) return false;
        var test = instructions[at + 1];
        int next;
        if (test.OpCode == OpCodes.Brfalse || test.OpCode == OpCodes.Brfalse_S) next = at + 2;
        else if (test.OpCode == OpCodes.Brtrue || test.OpCode == OpCodes.Brtrue_S) next = IndexAt(instructions, test.Targets[0]);
        else return false;
        for (var steps = 0; next >= 0 && next < instructions.Count && steps < 32; steps++)
        {
            var instruction = instructions[next];
            if (instruction.OpCode == OpCodes.Leave || instruction.OpCode == OpCodes.Leave_S || instruction.OpCode == OpCodes.Ret) return true;
            if (instruction.OpCode == OpCodes.Br || instruction.OpCode == OpCodes.Br_S)
            {
                next = IndexAt(instructions, instruction.Targets[0]);
                continue;
            }
            if (instruction.IsBranch || instruction.OpCode == OpCodes.Switch || instruction.OpCode == OpCodes.Throw) return false;
            next++;
        }
        return false;
    }

    private static int IndexAt(IReadOnlyList<CodeOp> instructions, int offset)
    {
        for (var i = 0; i < instructions.Count; i++)
            if (instructions[i].Offset == offset) return i;
        return -1;
    }

    /// <summary>The method's code (its async body), or a method of its own class (or a nested one) it calls, calls a member <paramref name="matches"/> takes.</summary>
    private static bool Reads(BranchCode code, Type owner, MethodBase method, HashSet<MethodBase> visiting, Func<CodeMember, bool> matches)
    {
        if (!visiting.Add(method)) return false;
        var body = AsyncBody(method) ?? method;
        foreach (var instruction in code.Read(body))
        {
            if (!instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } member) continue;
            if (matches(member)) return true;
            if (code.Callee(body, instruction) is { } callee && Within(callee.DeclaringType, owner) && Reads(code, owner, callee, visiting, matches)) return true;
        }
        return false;
    }

    private static bool Within(Type? type, Type owner)
    {
        for (var current = type; current != null; current = current.DeclaringType)
            if (current == owner) return true;
        return false;
    }

    private static MethodBase? AsyncBody(MethodBase method)
    {
        var machine = method.GetCustomAttributesData().FirstOrDefault(attribute => attribute.AttributeType.Name == "AsyncStateMachineAttribute");
        return machine?.ConstructorArguments[0].Value is Type type ? type.GetMethod("MoveNext", All) : null;
    }
}
