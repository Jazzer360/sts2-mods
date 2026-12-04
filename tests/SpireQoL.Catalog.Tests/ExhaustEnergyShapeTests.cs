using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's energy as it's exhausted, as many times as its own hook's shape says (decision #536: CardEnergy.ExhaustTimesOf), read from its code on
/// both branches, never assumed: Drum of Battle's AfterCardExhausted gains its energy once for each play its own GeneratePlayCount(CombatState, null)
/// gives (confirmed in game by the owner, 2026-12-04: 2 Echo Form, an upgraded True Grit as the turn's first card, its energy twice). A game patch
/// that drops the call reads as once (and changes hook-readings.txt); any other shape is unknown, and fails here. The engine's count
/// (SimEngine.ExhaustedEnergy) is GeneratePlayCount's as the game writes it today, held here on both branches: any change there fails the release.
/// </summary>
public class ExhaustEnergyShapeTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCardThatGainsEnergyAsItsExhaustedHasItsShapeRead(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var shapes = new Dictionary<string, CardEnergy.ExhaustShape>(StringComparer.Ordinal);
        foreach (var card in code.Cards())
            if (ProgramReader.Body(card, "AfterCardExhausted") is { } body
                && code.Read(body).Any(instruction => instruction.IsCall && instruction.Member is { DeclaringType: "PlayerCmd", Name: "GainEnergy" }))
                shapes[card.Name] = CardEnergy.ExhaustTimesOf(card, code.Read);
        Assert.Equal(SimExhaustTimes.PlayCount, shapes[CardId.DrumOfBattle.Name].Times);
        var unread = shapes.Where(shape => shape.Value.Times == SimExhaustTimes.Unread).Select(shape => $"{shape.Key}: {shape.Value.Text}").ToList();
        Assert.True(unread.Count == 0, "Cards whose energy as they're exhausted reads as neither once nor once per play count (unknown in game: read the new shape):\n" + string.Join("\n", unread));
        // Every such card has the engine's rule (CardEnergy.Rules), whose reading names its shape (HookReader.ReadCard: hook-readings.txt).
        foreach (var name in shapes.Keys) Assert.True(CardEnergy.Rules.ContainsKey(name), $"{name} gains energy as it's exhausted with no CardEnergy rule");
    }

    /// <summary>The ways Drum of Battle's loop is changed below: as the game has it, its counter starting at 1, going up by 2, or compared with &lt;=.</summary>
    public static TheoryData<string, string> LoopChanges => new()
    {
        { "beta", "none" }, { "beta", "start" }, { "beta", "step" }, { "beta", "compare" },
        { "main", "none" }, { "main", "start" }, { "main", "step" }, { "main", "compare" },
    };

    [Theory]
    [MemberData(nameof(LoopChanges))]
    public void DrumOfBattlesWholeLoopIsRead(string branch, string change)
    {
        // Decision #539: its loop's counter's start (0), its step (+1) and its test (< playCount) are each read from the code; a patch that changes any of
        // them reads as unknown, never as once a play. Its own code changed one instruction at a time stands for such a patch.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var drum = code.Cards().Single(card => card.Name == CardId.DrumOfBattle.Name);
        var body = ProgramReader.Body(drum, "AfterCardExhausted")!;
        List<CodeOp> Read(MethodBase method)
        {
            var ops = code.Read(method);
            if (method != body || change == "none") return ops;
            ops = ops.ToList();
            var test = ops.FindLastIndex(instruction => instruction.OpCode == OpCodes.Blt || instruction.OpCode == OpCodes.Blt_S);
            Assert.True(test > 3, "no jump back on i < playCount");
            var counter = ops[test - 3].Member!.Name;
            int Store(long value) => ops.FindIndex(instruction => instruction.OpCode == OpCodes.Stfld && instruction.Member?.Name == counter
                && ops[ops.IndexOf(instruction) - 1].Integer == value && ops[ops.IndexOf(instruction) - 1].OpCode.Name!.StartsWith("ldc", StringComparison.Ordinal));
            switch (change)
            {
                case "start":
                    var start = Store(0) - 1;
                    ops[start] = new CodeOp(ops[start].Offset, OpCodes.Ldc_I4_1) { Integer = 1 };
                    break;
                case "step":
                    var step = ops.FindIndex(instruction => instruction.OpCode == OpCodes.Add && ops[ops.IndexOf(instruction) + 1].Member?.Name == counter) - 1;
                    Assert.Equal(1, ops[step].Integer);
                    ops[step] = new CodeOp(ops[step].Offset, OpCodes.Ldc_I4_2) { Integer = 2 };
                    break;
                default:
                    ops[test] = new CodeOp(ops[test].Offset, OpCodes.Ble) { Targets = ops[test].Targets };
                    break;
            }
            return ops;
        }
        var shape = CardEnergy.ExhaustTimesOf(drum, Read);
        Assert.True((change == "none" ? SimExhaustTimes.PlayCount : SimExhaustTimes.Unread) == shape.Times, shape.Text);
        if (change == "none")
        {
            var loop = Assert.IsType<LoopStep>(Assert.Single(ProgramReader.Read(drum, code.Read, "AfterCardExhausted").Steps));
            Assert.Equal("from 0 by 1", loop.Counter?.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void GeneratePlayCountIsTheEnchantedReplaysPlusOneThenTheModifyPassThenTheAfterPass(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var cardModel = code.Assembly.GetTypes().Single(type => type is { Name: "CardModel", Namespace: "MegaCrit.Sts2.Core.Models" });
        var method = Assert.Single(cardModel.GetMethods(All), candidate => candidate.Name == CardEnergy.PlayCountMethod);
        var ops = code.Read(ProgramReader.BodyOf(method));
        // The calls it makes, in order, its awaiting left out: the replays, the Modify pass, the After pass, nothing else.
        static bool Awaits(CodeMember member) => member.DeclaringType.StartsWith("Task", StringComparison.Ordinal) || member.DeclaringType.StartsWith("AsyncTaskMethodBuilder", StringComparison.Ordinal);
        var calls = ops.Where(instruction => instruction.IsCall && instruction.Member is { } member && !Awaits(member)).Select(instruction => instruction.Member!.FullName).ToList();
        Assert.Equal(new[] { "CardModel.GetEnchantedReplayCount", "Hook.ModifyCardPlayCount", "Hook.AfterModifyingCardPlayCount" }, calls);
        // Read as a program: the After pass told the models the Modify pass named, the Modify pass asked of this card from its replays + 1, its target given.
        var step = Assert.IsType<CommandStep>(Assert.Single(ProgramReader.ReadMethod(cardModel, method, code.Read).Steps));
        Assert.Equal("Hook.AfterModifyingCardPlayCount", step.Command.FullName);
        Assert.Equal("combatState | this | out 4 of ModifyCardPlayCount(combatState, this, playCount=(this.GetEnchantedReplayCount() add 1), target, ?local)", string.Join(" | ", step.Values));
        Assert.Equal("Hook", Assert.IsType<QueryValue>(Assert.IsType<OutValue>(step.Values[2]).Call).Type);
        // What it gives back: the Modify pass's count, stored as the pass returns and never again, given to SetResult.
        var modify = ops.FindIndex(instruction => instruction.IsCall && instruction.Member is { FullName: "Hook.ModifyCardPlayCount" });
        Assert.Equal(OpCodes.Stfld, ops[modify + 1].OpCode);
        var count = ops[modify + 1].Member!.Name;
        Assert.DoesNotContain(ops.Skip(modify + 2), instruction => instruction.OpCode == OpCodes.Stfld && instruction.Member?.Name == count);
        var result = ops.FindIndex(instruction => instruction.IsCall && instruction.Member is { Name: "SetResult" });
        Assert.True(IsLoadLocal(ops[result - 1].OpCode), ops[result - 1].ToString());
        var stored = ops.FindLastIndex(result, instruction => IsStoreLocal(instruction.OpCode) && instruction.Slot == ops[result - 1].Slot);
        Assert.True(stored > 0 && ops[stored - 1].OpCode == OpCodes.Ldfld && ops[stored - 1].Member?.Name == count, "SetResult isn't given the Modify pass's count");
    }

    private static bool IsLoadLocal(OpCode opCode) => opCode == OpCodes.Ldloc_0 || opCode == OpCodes.Ldloc_1 || opCode == OpCodes.Ldloc_2 || opCode == OpCodes.Ldloc_3
        || opCode == OpCodes.Ldloc_S || opCode == OpCodes.Ldloc;

    private static bool IsStoreLocal(OpCode opCode) => opCode == OpCodes.Stloc_0 || opCode == OpCodes.Stloc_1 || opCode == OpCodes.Stloc_2 || opCode == OpCodes.Stloc_3
        || opCode == OpCodes.Stloc_S || opCode == OpCodes.Stloc;
}
