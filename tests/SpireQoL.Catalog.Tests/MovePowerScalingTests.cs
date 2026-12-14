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
    /// Every PowerCmd.Apply call of every monster's moves on a branch (decision #837), through the monster's own methods a move calls (Fabricator's
    /// SpawnBot), followed by the walk MovePowers reads a move's powers with (MonsterCode.OwnCalls: decision #838): its power (a generic Apply's type
    /// argument, or the power ModelDb.Power made before a plain one), the power's type read from its own getter's code, and its target, read back from
    /// the call over the arguments pushed after it.
    /// </summary>
    private static List<MoveApply> Applies(BranchCode code) =>
        code.Monsters().SelectMany(monster => MonsterCode.Moves(monster).SelectMany(move => Applies(code, monster, move))).ToList();

    /// <summary>Every PowerCmd.Apply call of one monster's move on a branch, in the order the walk reaches them (Applies).</summary>
    private static List<MoveApply> Applies(BranchCode code, Type monster, MethodInfo move)
    {
        var found = new List<MoveApply>();
        var walk = MonsterCode.OwnCalls(move, body => code.Read(body).Select((instruction, at) => (at, instruction))
            .Where(each => each.instruction.IsCall).Select(each => (each.at, code.Callee(body, each.instruction))));
        foreach (var reached in walk.All())
        {
            var ops = code.Read(reached.Body);
            string? made = null;
            for (var i = 0; i < ops.Count; i++)
            {
                if (!ops[i].IsCall || ops[i].Member is not { } member) continue;
                if (member is { DeclaringType: "ModelDb", Name: "Power", GenericArguments: [var madePower] }) made = madePower;
                else if (member is { DeclaringType: "PowerCmd", Name: "Apply" })
                {
                    var power = member.GenericArguments is [var generic] ? generic : made;
                    var targetAt = member.ParameterTypes.ToList().FindIndex(type => type is "Creature" || type.StartsWith("IEnumerable", StringComparison.Ordinal));
                    var target = targetAt < 0 ? ApplyTarget.Another
                        : TargetOf(ops, CodeDecoder.Producer(ops, i, CodeDecoder.ArgumentDepth(member, targetAt)), targetsIsAnArgument: reached.Method == move && reached.Body == move);
                    found.Add(new MoveApply(monster.Name, power ?? "?", power == null ? null : PowerTypeOf(code, power), target));
                }
            }
        }
        return found;
    }

    /// <summary>
    /// Where a creature (or creatures) a move's code pushes at <paramref name="producer"/> comes from: base.Creature (MonsterModel.get_Creature) is its own
    /// creature; the move's targets parameter (its async state machine's field, or the argument itself) the move's targets; GetOpponentsOf its opponents.
    /// A foreach's item (a local or the state machine's field, stored once, from an enumerator's Current) is traced back to its collection: each of the
    /// move's targets in turn is the move's targets. Anything else (a teammate, a creature just added), or code the walk can't follow (a branch, a value
    /// stored more than once), is another creature (decision #839).
    /// </summary>
    private static ApplyTarget TargetOf(List<CodeOp> ops, int? producer, bool targetsIsAnArgument)
    {
        if (producer is not { } at) return ApplyTarget.Another;
        var instruction = ops[at];
        if (instruction.IsCall && instruction.Member is { Name: "get_Creature" }) return ApplyTarget.ItsOwnCreature;
        if (instruction.IsCall && instruction.Member is { Name: "GetOpponentsOf" }) return ApplyTarget.ItsOpponents;
        if (instruction.OpCode == OpCodes.Ldfld && instruction.Member is { Name: "targets" }) return ApplyTarget.TheMovesTargets;
        if (targetsIsAnArgument && IsLoad(instruction, OpCodes.Ldarg_1, OpCodes.Ldarg_S, OpCodes.Ldarg) && instruction.Slot == 1) return ApplyTarget.TheMovesTargets;
        // A foreach's item: what its one store took from an enumerator's Current, and the enumerator's from its collection's GetEnumerator.
        if (StoredOnce(ops, instruction) is not { } item || ops[item] is not { IsCall: true, Member.IsEnumeratorCurrent: true }) return ApplyTarget.Another;
        if (CodeDecoder.Producer(ops, item, depth: 0) is not { } enumerator || StoredOnce(ops, ops[enumerator]) is not { } made
            || ops[made] is not { IsCall: true, Member.Name: "GetEnumerator" }) return ApplyTarget.Another;
        return TargetOf(ops, CodeDecoder.Producer(ops, made, depth: 0), targetsIsAnArgument);
    }

    private static bool IsLoad(CodeOp instruction, params OpCode[] loads) => loads.Contains(instruction.OpCode);

    /// <summary>
    /// What leaves the value a local or a field of the async state machine (<paramref name="load"/>, the load of it) holds, where the code stores it
    /// once (a null stored as it's cleared after a loop aside): the producer of that store's value. Null for any other load, or more than one store.
    /// </summary>
    private static int? StoredOnce(List<CodeOp> ops, CodeOp load)
    {
        Func<CodeOp, bool> stores;
        if (IsLoad(load, OpCodes.Ldloc, OpCodes.Ldloc_S, OpCodes.Ldloc_0, OpCodes.Ldloc_1, OpCodes.Ldloc_2, OpCodes.Ldloc_3) && load.Slot is { } slot)
            stores = each => IsLoad(each, OpCodes.Stloc, OpCodes.Stloc_S, OpCodes.Stloc_0, OpCodes.Stloc_1, OpCodes.Stloc_2, OpCodes.Stloc_3) && each.Slot == slot;
        else if (load.OpCode == OpCodes.Ldfld && load.Member is { } field)
            stores = each => each.OpCode == OpCodes.Stfld && each.Member is { } stored && stored.DeclaringType == field.DeclaringType && stored.Name == field.Name;
        else return null;
        var values = Enumerable.Range(0, ops.Count).Where(at => stores(ops[at]))
            .Select(at => CodeDecoder.Producer(ops, at, depth: 0)).Where(value => value is not { } at || ops[at].OpCode != OpCodes.Ldnull).ToList();
        return values is [{ } only] ? only : null;
    }

    /// <summary>A power's PowerModel.Type on the branch, read from its getter's code (ldc.i4 then ret): Buff, Debuff, None; null where it isn't that shape.</summary>
    private static string? PowerTypeOf(BranchCode code, string power)
    {
        var type = code.Assembly.GetTypes().FirstOrDefault(candidate => candidate.Namespace == "MegaCrit.Sts2.Core.Models.Powers" && candidate.Name == power);
        var getter = type?.GetProperty("Type", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetGetMethod();
        if (getter == null) return null;
        return code.Read(getter) is [{ Integer: { } value }, { OpCode: var returns }] && returns == OpCodes.Ret ? code.EnumName("PowerType", value) : null;
    }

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
        // A foreach over the move's targets is traced back to them (decision #839): Hex's each target, and Dampen's (its own Dampen made first).
        Assert.Contains(debuffs, apply => apply is { Monster: nameof(SpectralKnight), Power: nameof(HexPower), Target: ApplyTarget.TheMovesTargets });
        Assert.Contains(debuffs, apply => apply is { Monster: nameof(MagiKnight), Power: nameof(DampenPower), Target: ApplyTarget.TheMovesTargets });
        // A power a move gives in its monster's own methods is found: Fabricator's Minion on each bot SpawnBot makes (a buff, on another creature).
        Assert.Contains(applies, apply => apply is { Monster: nameof(Fabricator), Power: nameof(MinionPower), Type: "Buff", Target: ApplyTarget.Another });
        // Every other debuff a move gives goes to its targets or its opponents (the players), which PowerCmd.Apply doesn't scale: one given another creature
        // (another enemy, where PowerCmd.Apply scales it) would be shown unscaled by MovePowers.
        Assert.Empty(debuffs.Where(apply => apply.Target == ApplyTarget.Another).Select(apply => apply.ToString()).Distinct());
    }

    /// <summary>
    /// The forecast audit holds every power a move gives (decision #842), a creature the move made included: what backs it is that Intent Details reads
    /// each one. Every PowerCmd.Apply the walk reaches in the installed game's moves (Applies, on its own branch's file) is one MovePowers reads, in order.
    /// </summary>
    [Fact]
    public void EveryPowerAMoveGivesIsReadForItsIntent()
    {
        GameModels.EnsureLoaded();
        // The installed game's own file, read by the scan's decoder: a reading apart from MovePowers' (Harmony's instructions of the running game).
        var live = typeof(MonsterModel).Assembly;
        var code = BranchCode.Of(live.Location);
        var differ = new List<string>();
        var compared = new List<string>();
        foreach (var monster in code.Monsters())
            foreach (var move in MonsterCode.Moves(monster))
            {
                if (live.GetType(monster.FullName!)?.GetMethod(move.Name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is not { } running) continue;
                var walked = Applies(code, monster, move).Select(apply => apply.Power).ToList();
                var read = MovePowers.CallsOf(running).Select(call => call.Power.Name).ToList();
                if (walked.Count > 0) compared.Add(monster.Name + "." + move.Name);
                if (!walked.SequenceEqual(read)) differ.Add($"{monster.Name}.{move.Name}: walked {string.Join(", ", walked)}; read {string.Join(", ", read)}");
            }
        Assert.True(differ.Count == 0, string.Join("\n", differ));
        Assert.Contains("Fabricator.FabricateMove", compared);
        Assert.Contains("Ovicopter.LayEggsMove", compared);
    }

    /// <summary>
    /// Every CreatureCmd.GainBlock a move gives its own creature (base.Creature pushed as its creature), wherever the walk reaches it (decision #843: the
    /// monster's own methods a move calls included), is one MovePowers.ReadBlock reads for Intent Details, on the installed game read by the scan's decoder.
    /// </summary>
    [Fact]
    public void EveryBlockAMoveGivesItselfIsReadForItsIntent()
    {
        GameModels.EnsureLoaded();
        var live = typeof(MonsterModel).Assembly;
        var code = BranchCode.Of(live.Location);
        var differ = new List<string>();
        var given = 0;
        foreach (var monster in code.Monsters())
            foreach (var move in MonsterCode.Moves(monster))
            {
                if (live.GetType(monster.FullName!)?.GetMethod(move.Name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is not { } running) continue;
                var walk = MonsterCode.OwnCalls(move, body => code.Read(body).Select((instruction, at) => (at, instruction))
                    .Where(each => each.instruction.IsCall).Select(each => (each.at, code.Callee(body, each.instruction))));
                var own = 0;
                foreach (var reached in walk.All())
                {
                    var ops = code.Read(reached.Body);
                    for (var i = 0; i < ops.Count; i++)
                        if (ops[i] is { IsCall: true, Member: { DeclaringType: "CreatureCmd", Name: "GainBlock" } member }
                            && TargetOf(ops, CodeDecoder.Producer(ops, i, CodeDecoder.ArgumentDepth(member, 0)), targetsIsAnArgument: false) == ApplyTarget.ItsOwnCreature)
                            own++;
                }
                given += own;
                var read = MovePowers.ReadBlock(running).Count;
                if (own != read) differ.Add($"{monster.Name}.{move.Name}: gives itself block {own} times, read {read}");
            }
        Assert.True(differ.Count == 0, string.Join("\n", differ));
        Assert.True(given > 10, $"block found in {given} calls");
    }
}
