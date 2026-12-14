using System.Reflection;
using System.Reflection.Emit;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A dev review of the owner's multiplayer run: Thieving Hopper's Flutter showed 5 on its intent and landed 12. PowerCmd.Apply scales a power with
/// ShouldScaleInMultiplayer on an enemy in a fight of more than one player (GetScaledAmountForMultiplayer); Intent Details shows the amount it lands.
/// </summary>
[Collection(GameFightCollection.Name)]
public class MovePowerScalingTests
{
    private static decimal? Flutter(int teammates)
    {
        var fight = new GameFight(teammates);
        var hopper = fight.Combat.CreateCreature(ModelDb.Monster<ThievingHopper>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(hopper);
        hopper.Monster!.SetUpForCombat();
        var move = hopper.Monster!.MoveStateMachine!.States.Values.OfType<MoveState>().Single(state => state.Id == "FLUTTER_MOVE");
        return MovePowers.Of(hopper.Monster, move).Single(applied => applied.Power == typeof(FlutterPower)).Amount;
    }

    [Fact]
    public void AMovesBuffIsShownAsItLandsForThePlayersInTheFight()
    {
        Assert.Equal(5m, Flutter(teammates: 0));
        var scaled = Flutter(teammates: 1);
        Assert.NotNull(scaled);
        Assert.True(scaled > 5m, $"two players: {scaled}");
    }

    /// <summary>The Ceremonial Beast's Stamp (PowerCmd.Apply&lt;PlowPower&gt;(ctx, base.Creature, PlowAmount, base.Creature, null)) in a fight of <paramref name="teammates"/> + 1 players.</summary>
    private static (decimal? Shown, decimal Landed) Plow(int teammates)
    {
        var fight = new GameFight(teammates);
        var beast = fight.Combat.CreateCreature(ModelDb.Monster<CeremonialBeast>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(beast);
        beast.Monster!.SetUpForCombat();
        var move = beast.Monster!.MoveStateMachine!.States.Values.OfType<MoveState>().Single(state => state.Id == "STAMP_MOVE");
        var shown = MovePowers.Of(beast.Monster, move).Single(applied => applied.Power == typeof(PlowPower)).Amount;
        // What PowerCmd.Apply lands on an enemy in a fight of more than one player (its ShouldScaleInMultiplayer, whatever the power's type).
        var plow = ModelDb.Power<PlowPower>();
        var given = MovePowers.Of(ModelDb.Monster<CeremonialBeast>(), move).Single(applied => applied.Power == typeof(PlowPower)).Amount!.Value;
        var landed = teammates == 0 ? given : plow.GetScaledAmountForMultiplayer(fight.Combat, beast, given, beast, cardSource: null);
        return (shown, landed);
    }

    [Fact]
    public void AMovesDebuffOnItsOwnMonsterIsShownAsItLandsForThePlayersInTheFight()
    {
        // Issue #635: Plow is a debuff the Stamp gives the Beast itself, and PowerCmd.Apply scales it there as it scales a buff: shown 150, landed 330.
        var alone = Plow(teammates: 0);
        Assert.Equal(alone.Landed, alone.Shown);
        var two = Plow(teammates: 1);
        Assert.True(two.Landed > alone.Landed, $"two players: {two.Landed}");
        Assert.Equal(two.Landed, two.Shown);
    }

    [Fact]
    public void EveryDebuffAMoveGivesItsOwnMonsterIsKnown()
    {
        // The moves whose debuff the change scales (read as given to base.Creature): every other debuff a move applies goes to its targets, the players.
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var monster in typeof(MonsterModel).Assembly.GetTypes().Where(type => typeof(MonsterModel).IsAssignableFrom(type) && !type.IsAbstract))
            foreach (var perform in MonsterCode.Moves(monster))
                foreach (var call in MovePowers.CallsOf(perform))
                    if (call.OnItsOwnCreature && ModelDb.GetById<PowerModel>(ModelDb.GetId(call.Power)).Type == MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff)
                        found.Add($"{monster.Name}: {call.Power.Name}");
        Assert.Equal(new[] { "CeremonialBeast: PlowPower" }, found);
    }

    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>Where the creature a PowerCmd.Apply call gives its power to comes from in a move's code.</summary>
    private enum ApplyTarget { ItsOwnCreature, TheMovesTargets, ItsOpponents, Another }

    /// <summary>One PowerCmd.Apply call a monster's move makes: the power, its type on that branch (PowerModel.Type), and where its target comes from.</summary>
    private sealed record MoveApply(string Monster, string Power, string? Type, ApplyTarget Target)
    {
        public override string ToString() => $"{Monster}: {Power}";
    }

    /// <summary>
    /// Every PowerCmd.Apply call of every monster's moves on a branch (decision #836), through the monster's own methods a move calls, three calls deep
    /// (Fabricator's SpawnBot): its power (a generic Apply's type argument, or the power ModelDb.Power made before a plain one), the power's type read
    /// from its own getter's code, and its target, read back from the call over the arguments pushed after it.
    /// </summary>
    private static List<MoveApply> Applies(BranchCode code)
    {
        var found = new List<MoveApply>();
        foreach (var monster in code.Monsters())
            foreach (var move in MonsterCode.Moves(monster))
            {
                var visited = new HashSet<MethodBase>();
                void Scan(MethodBase method, int depth, bool isTheMove)
                {
                    var body = ProgramReader.BodyOf(method);
                    if (!visited.Add(body)) return;
                    var ops = code.Read(body);
                    string? made = null;
                    for (var i = 0; i < ops.Count; i++)
                    {
                        if (!ops[i].IsCall || ops[i].Member is not { } member) continue;
                        if (member is { DeclaringType: "ModelDb", Name: "Power", GenericArguments: [var madePower] }) made = madePower;
                        else if (member is { DeclaringType: "PowerCmd", Name: "Apply" })
                        {
                            var power = member.GenericArguments is [var generic] ? generic : made;
                            var targetAt = member.ParameterTypes.ToList().FindIndex(type => type is "Creature" || type.StartsWith("IEnumerable", StringComparison.Ordinal));
                            var target = targetAt < 0 ? ApplyTarget.Another : TargetOf(ops, i, above: member.ParameterCount - targetAt - 1, isTheMove && body == method);
                            found.Add(new MoveApply(monster.Name, power ?? "?", power == null ? null : PowerTypeOf(code, power), target));
                        }
                        else if (depth < 3 && member.HasThis && code.Callee(body, ops[i]) is { DeclaringType: { } declaring } callee
                                 && declaring.Namespace == "MegaCrit.Sts2.Core.Models.Monsters" && declaring.Name != "MonsterModel" && callee.GetMethodBody() != null)
                            Scan(callee, depth + 1, isTheMove: false);
                    }
                }
                Scan(move, depth: 0, isTheMove: true);
            }
        return found;
    }

    /// <summary>
    /// Where the target of the Apply call at <paramref name="call"/> comes from: the instruction that leaves it on the stack, found walking back over the
    /// <paramref name="above"/> arguments pushed after it (each instruction's pops and pushes). Base.Creature (MonsterModel.get_Creature) is its own
    /// creature; the move's targets parameter (its async state machine's field, or the argument itself) the move's targets; GetOpponentsOf its
    /// opponents; anything else (a local, a teammate, a creature just added), or code the walk can't follow (a branch), another creature.
    /// </summary>
    private static ApplyTarget TargetOf(List<CodeOp> ops, int call, int above, bool targetsIsAnArgument)
    {
        var fromTheTop = above + 1;
        for (var j = call - 1; j >= 0; j--)
        {
            var instruction = ops[j];
            if (instruction.IsBranch) return ApplyTarget.Another;
            var pushed = Pushed(instruction);
            if (pushed >= fromTheTop)
            {
                if (instruction.IsCall && instruction.Member is { Name: "get_Creature" }) return ApplyTarget.ItsOwnCreature;
                if (instruction.IsCall && instruction.Member is { Name: "GetOpponentsOf" }) return ApplyTarget.ItsOpponents;
                if (instruction.OpCode == OpCodes.Ldfld && instruction.Member is { Name: "targets" }) return ApplyTarget.TheMovesTargets;
                if (targetsIsAnArgument && (instruction.OpCode == OpCodes.Ldarg_1 || (instruction.OpCode == OpCodes.Ldarg_S || instruction.OpCode == OpCodes.Ldarg) && instruction.Slot == 1)) return ApplyTarget.TheMovesTargets;
                return ApplyTarget.Another;
            }
            fromTheTop += Popped(instruction) - pushed;
        }
        return ApplyTarget.Another;
    }

    private static int Pushed(CodeOp instruction) => instruction.OpCode.StackBehaviourPush switch
    {
        StackBehaviour.Push0 => 0,
        StackBehaviour.Push1_push1 => 2,
        StackBehaviour.Varpush => instruction.Member is { ReturnsValue: true } ? 1 : 0,
        _ => 1,
    };

    private static int Popped(CodeOp instruction) => instruction.OpCode.StackBehaviourPop switch
    {
        StackBehaviour.Pop0 => 0,
        StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
        StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4
            or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
        StackBehaviour.Varpop => (instruction.Member?.ParameterCount ?? 0) + (instruction.Member is { HasThis: true } && instruction.OpCode != OpCodes.Newobj ? 1 : 0),
        _ => 3,
    };

    /// <summary>A power's PowerModel.Type on the branch, read from its getter's code (ldc.i4 then ret): Buff, Debuff, None; null where it isn't that shape.</summary>
    private static string? PowerTypeOf(BranchCode code, string power)
    {
        var type = code.Assembly.GetTypes().FirstOrDefault(candidate => candidate.Namespace == "MegaCrit.Sts2.Core.Models.Powers" && candidate.Name == power);
        var getter = type?.GetProperty("Type", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetGetMethod();
        if (getter == null) return null;
        return code.Read(getter) is [{ Integer: { } value }, { OpCode: var returns }] && returns == OpCodes.Ret ? code.EnumName("PowerType", value) : null;
    }

    /// <summary>
    /// The debuffs a move gives another creature than its own, its targets or its opponents, reviewed: each lands where MovePowers has it, on a player,
    /// and PowerCmd.Apply doesn't scale it. A new one (a debuff a move gives another enemy) fails here: MovePowers would show it unscaled where
    /// PowerCmd.Apply scales it on that enemy.
    /// </summary>
    private static readonly Dictionary<string, string> GivenAnotherCreature = new(StringComparer.Ordinal)
    {
        ["MagiKnight: DampenPower"] = "Dampen's move gives it to each of the move's targets in turn (foreach over targets, its own Dampen made first): the players",
        ["SpectralKnight: HexPower"] = "Hex's move gives it to each of the move's targets in turn (foreach over targets): the players",
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryDebuffAMoveGivesAnotherCreatureIsKnown(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var applies = Applies(BranchCode.Of(path));
        Assert.NotEmpty(applies);
        Assert.DoesNotContain(applies, apply => apply.Type == null);
        var debuffs = applies.Where(apply => apply.Type == "Debuff").ToList();
        Assert.Equal(new[] { "CeremonialBeast: PlowPower" }, debuffs.Where(apply => apply.Target == ApplyTarget.ItsOwnCreature).Select(apply => apply.ToString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(GivenAnotherCreature.Keys.Order(StringComparer.Ordinal), debuffs.Where(apply => apply.Target == ApplyTarget.Another).Select(apply => apply.ToString()).Distinct().Order(StringComparer.Ordinal));
    }
}
