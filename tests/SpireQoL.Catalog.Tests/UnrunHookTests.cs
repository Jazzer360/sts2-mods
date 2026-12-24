using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;
using HookReader = SpireQoL.Sim.HookReader;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// No hook of a class is left out of a simulation without a word (decision #903). One hook the reader stops in kept every hook of its class from running,
/// with nothing marked unknown: Chains of Binding was wrong that way behind a "covered" ledger entry (decision #891), and main's Painful Stabs' own answer
/// about its owner's death never ran. So on both branches every hook of every power, relic, monster, enchantment, affliction and orb is read, unknown where
/// it runs, or not run for a reason: the reader's own (HookReader.NotRun...), a review (HookReader.ReviewedHooks), or a turn's start or end stated where a
/// simulation reaches it (ReadModels.TurnStartGaps, TurnEndGaps). A hand-written model's hooks are its overrides, or reviewed here.
/// </summary>
public class UnrunHookTests
{
    /// <summary>The hooks a hand-written model leaves out, by "Class.Hook", each with why (read from its code on both branches).</summary>
    private static readonly Dictionary<string, string> HandWrittenLeftOut = new(StringComparer.Ordinal)
    {
        ["DampenPower.AfterApplied"] = "it takes the upgrades off its owner's cards in the enemies' turn, which nothing after it in a simulation plays; what it took is given back by the model's own rule (decision #723)",
        ["ImitationLearningPower.BeforeCardPlayed"] = "it clones the Power card played, which AfterCardPlayed auto-plays: the model plays it there, once a series",
        ["SandpitPower.AfterApplied"] = "it only moves creatures on screen",
        ["SandpitPower.AfterCreatureAddedToCombat"] = "it only moves creatures on screen",
        ["SandpitPower.AfterOstyRevived"] = "it only moves creatures on screen",
        ["SandpitPower.AfterPowerAmountChanged"] = "it only moves creatures on screen and changes the music",
        ["SandpitPower.AfterRemoved"] = "its kill as a copy reaches 0 is the model's own AfterSideTurnStartLate rule (decision #321)",
        ["SandpitPower.BeforeSideTurnEnd"] = "it only moves creatures on screen",
    };

    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>Every class whose hooks the simulator could run on a branch, with its reading.</summary>
    private static IEnumerable<(Type Type, ModelReading Reading)> Readings(BranchCode code)
    {
        var types = code.Assembly.GetTypes();
        foreach (var type in HookReader.Powers(types).Concat(HookReader.Relics(types)).Concat(MonsterCode.Monsters(types).Where(type => !type.IsAbstract))) yield return (type, code.HookReading(type));
        foreach (var type in HookReader.Enchantments(types)) yield return (type, HookReader.ReadEnchantment(type, code.Read));
        foreach (var type in HookReader.Afflictions(types)) yield return (type, HookReader.ReadAffliction(type, code.Read));
        foreach (var type in HookReader.Orbs(types)) yield return (type, HookReader.ReadOrb(type, code.Read));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryHookRunsOrSaysWhyNot(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var types = code.Assembly.GetTypes();
        var turnGaps = ReadModels.TurnStartGaps(types, code.Read).Select(gap => gap.Name).Concat(ReadModels.TurnEndGaps(types, code.Read).Select(gap => gap.Name)).ToHashSet(StringComparer.Ordinal);
        var unsaid = new List<string>();
        foreach (var (type, reading) in Readings(code).Where(read => !SimModels.IsHandWritten(read.Type.Name) && !read.Reading.Whole))
            if (!HookReader.StatedAsATurnsGap(reading.OnlyGaps) || !turnGaps.Contains(type.Name))
                unsaid.Add($"{type.Name}: {string.Join("; ", reading.Gaps)}");
        Assert.True(unsaid.Count == 0, $"{branch}: hooks the reader stops in, so none of their class's runs (read them, or review them in HookReader.ReviewedHooks): " + string.Join(" | ", unsaid));
        // The running rule says the same: no class of a reviewed build is unread.
        Assert.Empty(code.Specs().Where(spec => spec.Unread != null).Select(spec => spec.Name));
    }

    /// <summary>A hand-written model's class has every hook in its model (SimModel's own, by the game hook it answers) or reviewed here; a review nothing needs fails.</summary>
    [Fact]
    public void EveryHookOfAHandWrittenModelsClassIsItsModelsOrReviewed()
    {
        if (!File.Exists(BranchCode.BetaPath) || !File.Exists(BranchCode.MainPath)) return;
        var left = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in new[] { BranchCode.BetaPath, BranchCode.MainPath })
        {
            var code = BranchCode.Of(path);
            foreach (var (type, reading) in Readings(code).Where(read => SimModels.IsHandWritten(read.Type.Name)))
                foreach (var hook in reading.Hooks.Where(hook => hook.NotRun == null))
                    if (!SimModels.HandWritten(type.Name)!.Overrides(hook.Hook)
                        && !(EnumNames.TryParse<HookName>(hook.Hook, out var name) && SimModels.HandWritten(type.Name)!.Overrides(ReadModel.SimHookOf(name))))
                        left.Add($"{type.Name}.{hook.Hook}");
        }
        Assert.Equal(HandWrittenLeftOut.Keys.Order(StringComparer.Ordinal), left.Order(StringComparer.Ordinal));
    }

    /// <summary>Each review (HookReader.ReviewedHooks, ReviewedClasses) is of a hook the reader still stops in on a branch: one it reads needs none.</summary>
    [Fact]
    public void EveryReviewedHookIsOneThatDoesntRead()
    {
        if (!File.Exists(BranchCode.BetaPath) || !File.Exists(BranchCode.MainPath)) return;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in new[] { BranchCode.BetaPath, BranchCode.MainPath })
            foreach (var (type, reading) in Readings(BranchCode.Of(path)))
                foreach (var hook in reading.Hooks.Where(hook => hook.NotRun?.StartsWith("reviewed: ", StringComparison.Ordinal) == true))
                {
                    used.Add($"{type.Name}.{hook.Hook}");
                    used.Add(type.Name);
                }
        Assert.Equal(Array.Empty<string>(), HookReader.ReviewedHooks.Keys.Concat(HookReader.ReviewedClasses.Keys).Except(used).ToArray());
    }

    /// <summary>
    /// A hook that doesn't read makes its class unknown wherever it is, a class the record never had too (decision #903: a game update's new one), but for a
    /// class with nothing except a turn's start that doesn't read, stated there (Coolant).
    /// </summary>
    [Fact]
    public void AClassWithAHookThatDoesntReadIsUnreadNotLeftOut()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var types = code.Assembly.GetTypes();
        var soulbound = types.Single(type => type.Name == PowerId.Soulbound.Name);
        List<CodeOp> Failing(System.Reflection.MethodBase method) => method.Name == "ApplyInternal" ? code.Read(method) : throw new InvalidOperationException("a game update");
        var specs = ReadModels.Specs(new[] { soulbound }, Failing);
        Assert.NotNull(Assert.Single(specs).Unread);
        Assert.DoesNotContain(code.Specs(), spec => spec.Name == PowerId.Coolant.Name);
    }

    /// <summary>
    /// Main's Painful Stabs answers whether its owner is taken out of the fight as it dies (not) and whether it goes with it (no): both ran for no one while its
    /// AfterAttack (Wounds, reviewed) didn't read.
    /// </summary>
    [Fact]
    public void MainsPainfulStabsAnswersItsOwnersDeath()
    {
        if (!File.Exists(BranchCode.MainPath)) return;
        var spec = Assert.Single(BranchCode.Of(BranchCode.MainPath).Specs(), spec => spec.Name == PowerId.PainfulStabs.Name);
        Assert.Null(spec.Unread);
        Assert.NotNull(spec.Of(HookName.ShouldCreatureBeRemovedFromCombatAfterDeath)?.Returns);
        Assert.NotNull(spec.Of(HookName.ShouldPowerBeRemovedAfterOwnerDeath)?.Returns);
    }

    /// <summary>Nothing in the game applies No Energy Gain (its review's reason): no code of either branch names it but the model list and its own.</summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void NothingAppliesNoEnergyGain(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var folder = Path.GetDirectoryName(PathOf(branch))!;
        var code = BranchCode.Of(PathOf(branch));
        var applied = new List<string>();
        foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true))
            foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (method.GetMethodBody() == null) continue;
                if (code.Read(method).Any(instruction => instruction.Member is { DeclaringType: "PowerCmd" } member && member.GenericArguments.Contains(PowerId.NoEnergyGain.Name))) applied.Add($"{type.Name}.{method.Name}");
            }
        Assert.Empty(applied);
    }
}
