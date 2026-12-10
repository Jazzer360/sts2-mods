using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every method of the game's models that tests its test mode (TestMode.IsOn or IsOff), on both branches, with what the program reader makes of the
/// branch (decision #574: TestModeBranches): "same" where its two ways do the same and the test way is read, "differ" where they don't. A way that differs
/// in what it does is a reviewed one here, with why it changes nothing a fight's prediction follows; any other fails, as does a method that's new, gone or
/// read differently, so a game update's test-mode branch is looked at before anyone plays it.
/// </summary>
public class TestModeBranchTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Each method's verdict as reviewed, and for one whose ways differ, why that changes no prediction.</summary>
    private static readonly Dictionary<string, (string Verdict, string Why)> Reviewed = new(StringComparer.Ordinal)
    {
        ["RollingBoulderPower.AfterPlayerTurnStart"] = ("same: CreatureCmd.Damage either way",
            "in a fight, each creature's CreatureCmd.Damage is a callback of the boulder's scene node, made for HittableEnemies, the test way's targets: read as the test way, its hits in the screen's order (DamageStep.InScreenOrder)"),
        ["SandpitPower.AfterApplied"] = ("differ: 0 step(s) in test mode, 2 in a fight",
            "a fight's way stores _initialAmount and _initialTargetPosition, which only its creatures' placing on screen (UpdateCreaturePositions, nothing in test mode) reads; Sandpit stays hand-written (the owner's call)"),
        ["SandpitPower.AfterPowerAmountChanged"] = ("same: nothing either way does is read", "a fight's way places its creatures on screen and sets the music"),
        ["SandpitPower.AfterRemoved"] = ("same: nothing either way does is read", "a fight's way moves its creatures on screen and hides them; both ways kill as the code goes on"),
        ["SandpitPower.UpdateCreaturePositions"] = ("same: nothing either way does is read", "a fight's way places its creatures on screen"),
        ["DecimillipedeSegment.AnimSegmentsAttack"] = ("same: nothing either way does is read", "a fight's way animates the segments and shows the rocks"),
        ["DecimillipedeSegment.AfterDeath"] = ("same: nothing either way does is read", "a fight's way changes its body's texture"),
        ["FoulPotion.ShowPotionVfx"] = ("same: nothing either way does is read", "a fight's way shows the slime on the merchant"),
        ["Vakuu.GetAssetPaths"] = ("differ: what it returns", "the backgrounds it loads: an event's scene"),
        ["CallingBell.GenerateRewards"] = ("differ: what it returns", "its relic rewards as it's obtained, outside a fight: fixed relics in test mode"),
        ["Cauldron.GenerateRewards"] = ("differ: loop while ?local < Potions [data Local.@27.Add(new PotionReward(Cauldron._testPotions.Item((?local rem Potions)).ToMutable(), this.Owner))] in test mode, loop while ?local < Potions [data Local.@27.Add(new PotionReward(this.Owner))] in a fight",
            "its potion rewards as it's obtained, outside a fight: fixed potions in test mode (its test potions' array read by index since decision #701)"),
        ["LargeCapsule.GetStrikeForCharacter"] = ("differ: what it returns", "the Strike it adds as it's obtained, outside a fight: the test character's"),
        ["LargeCapsule.GetDefendForCharacter"] = ("differ: what it returns", "the Defend it adds as it's obtained, outside a fight: the test character's"),
        ["ScrollBoxes.GetCardPool"] = ("differ: what it returns", "the card pool its offer comes from as it's obtained, outside a fight: the test character's"),
        ["EventModel.GetAssetPaths"] = ("differ: what it returns", "an event's scene assets"),
        ["DollRoom.BeforeEventStarted"] = ("differ: 0 step(s) in test mode, 1 in a fight", "a fight's way plays the room's ambience: an event, outside a fight"),
        ["ActModel.GetRandomList"] = ("differ: a test of test mode inside a loop", "a run's acts picked (an act not yet discovered first): outside a fight"),
        ["WaterfallGiant.IncrementBuildUpAnimationTrack"] = ("differ: 0 step(s) in test mode, 1 in a fight",
            "a fight's way counts PressureBuildupIdx, which only its animation, music and whether its body fades after death (ShouldFadeAfterDeath) read"),
        ["AbstractModel.NeverEverCallThisOutsideOfTests_SetIsMutable"] = ("differ: 1 step(s) in test mode, 0 in a fight", "only the game's own tests call it"),
        ["CardModel.NeverEverCallThisOutsideOfTests_ClearOwner"] = ("differ: 1 step(s) in test mode, 0 in a fight", "only the game's own tests call it"),
        ["Slither.set_TestEnergyCostOverride"] = ("differ: 1 step(s) in test mode, 0 in a fight", "a test override of the enchanted card's cost, which only the game's tests set (SimAdapter.Calls reads it never in a fight)"),
    };

    /// <summary>The method a body is the code of: itself, or the method whose state machine, lambda or local function it is (its name in angle brackets).</summary>
    private static string OuterName(Type declaring, MethodInfo method)
    {
        if (declaring.Name.StartsWith('<') && declaring.Name.IndexOf('>') is > 1 and var end) return declaring.Name[1..end];
        if (method.Name.StartsWith('<') && method.Name.IndexOf('>') is > 1 and var close) return method.Name[1..close];
        return method.Name;
    }

    private static IEnumerable<Type> WithNested(Type type) => new[] { type }.Concat(type.GetNestedTypes(All).SelectMany(WithNested));

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryTestModeBranchIsReadOrReviewed(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true && !type.IsNested))
            foreach (var declaring in WithNested(type))
                foreach (var method in declaring.GetMethods(All))
                {
                    List<CodeOp> ops;
                    try { ops = code.Read(method); }
                    catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or BadImageFormatException) { continue; }
                    if (!ops.Any(instruction => instruction.Member is { DeclaringType: "TestMode", Name: "get_IsOn" or "get_IsOff" })) continue;
                    var name = OuterName(declaring, method);
                    var outer = type.GetMethods(All).FirstOrDefault(candidate => candidate.Name == name);
                    if (outer == null) { found[$"{type.Name}.{name}"] = "differ: no method of its class by that name"; continue; }
                    var returnsValue = outer.ReturnType.Name is not ("Void" or "Task" or "ValueTask");
                    found[$"{type.Name}.{name}"] = ProgramReader.TestModeVerdict(type, outer, code.Read)
                        ?? (returnsValue ? "differ: what it returns" : "same: nothing either way does is read");
                }
        var issues = new List<string>();
        foreach (var (method, verdict) in found.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            if (!Reviewed.TryGetValue(method, out var reviewed)) { if (!verdict.StartsWith("same:", StringComparison.Ordinal)) issues.Add($"{method}: {verdict} (not reviewed)"); }
            else if (reviewed.Verdict != verdict) issues.Add($"{method}: {verdict}, reviewed as {reviewed.Verdict}");
        issues.AddRange(Reviewed.Keys.Where(method => !found.ContainsKey(method) && branch == "beta").Select(method => $"{method}: reviewed, but no longer tests test mode"));
        Assert.True(issues.Count == 0, $"{branch}: test-mode branches to review:\n" + string.Join("\n", issues));
    }
}
