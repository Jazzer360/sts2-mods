using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The enemies' side's turn end's listeners (decision #303): every power and relic class on both game branches whose code acts as a side's turn ends
/// (a turn's-end hook it overrides) is followed there (a hand-written model, or read whole and compiled) or listed as a gap with why
/// (ReadModels.TurnEndGaps: the state after that turn's end is unknown where it's on the board), so a class a game update adds can't act there
/// unseen. The simulator tests' copy (tests/SpireQoL.Sim.Tests/ReadModels/turn-end-gaps.json) is the installed game's (SPIREQOL_UPDATE_SNAPSHOT=1
/// regenerates it).
/// </summary>
public class TurnEndGapTests
{
    private static string GapsFile => Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Sim.Tests", "ReadModels", "turn-end-gaps.json");

    private static readonly string[] TurnEndHooks = { "BeforeSideTurnEndVeryEarly", "BeforeSideTurnEndEarly", "BeforeSideTurnEnd", "AfterSideTurnEnd", "AfterSideTurnEndLate" };

    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void EveryClassActingAtATurnsEndIsFollowedOrMarked(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var types = code.Assembly.GetTypes();
        var read = code.Specs().Where(spec => spec.Unread == null).Select(spec => spec.Name).ToHashSet(StringComparer.Ordinal);
        var unread = code.Specs().Where(spec => spec.Unread != null).Select(spec => spec.Name).ToHashSet(StringComparer.Ordinal);
        var gaps = ReadModels.TurnEndGaps(types, code.Read).ToDictionary(gap => gap.Name, StringComparer.Ordinal);
        var unseen = new List<string>();
        foreach (var type in HookReader.Powers(types).Concat(HookReader.Relics(types)))
        {
            // Its own override of a turn's-end hook, from its code (not from its name or a list).
            if (!HookReader.Hooks(type).Any(hook => TurnEndHooks.Contains(hook.Name))) continue;
            if (SimModels.IsHandWritten(type.Name) || read.Contains(type.Name) || unread.Contains(type.Name) || gaps.ContainsKey(type.Name)) continue;
            unseen.Add(type.Name);
        }
        Assert.True(unseen.Count == 0, $"{branch}: acts as a side's turn ends, neither followed nor marked: {string.Join(", ", unseen)}");
        // A listed class isn't followed: no read model, no hand-written one.
        Assert.DoesNotContain(gaps.Keys, name => read.Contains(name) || SimModels.IsHandWritten(name));
        // Every gap that acts says why it isn't followed.
        Assert.All(gaps.Values.Where(gap => gap.ActsForAnEnemy || gap.ActsForAPlayer), gap => Assert.Contains("isn't simulated there", gap.Why, StringComparison.Ordinal));
    }

    /// <summary>
    /// No Draw is read from its code (decision #702), its AfterSideTurnEnd waiting on its owner taking part (participants.Contains(base.Owner)). Doom's kill
    /// of the doomed (DoomPower.BeforeSideTurnEnd) is read from its code (decision #310), and so is Battleworn Dummy's time limit (AfterSideTurnEnd: a
    /// Decrement, or its escape, its encounter's RanOutOfTime only the event reads: decision #623), so none is a gap.
    /// </summary>
    [Fact]
    public void WhoActsThereIsReadFromTheHooks()
    {
        var gaps = ReadModels.TurnEndGaps(CoverageLedger.ModelTypes(), RuntimeCode.Read).ToDictionary(gap => gap.Name, StringComparer.Ordinal);
        Assert.DoesNotContain(PowerId.Doom.Name, gaps.Keys);
        Assert.DoesNotContain(PowerId.BattlewornDummyTimeLimit.Name, gaps.Keys);
        // No Draw is read from its code (decision #702: its ShouldDraw read): its AfterSideTurnEnd runs as a read model's, so it's no gap.
        Assert.DoesNotContain(PowerId.NoDraw.Name, gaps.Keys);
    }

    /// <summary>
    /// Chains of Binding's BeforeSideTurnEnd (decision #630): `if (!participants.Contains(base.Owner)) return`, its own flag cleared, then each Bound card
    /// of its owner's cleared (a foreach over PlayerCombatState.AllCards, its enumerator through IEnumerator&lt;T&gt;, which changes nothing: before, the
    /// reader took its Current for a change to a collection and gave up on the body). Read: the Bound cleared waits on its owner taking part, which the
    /// Queen's players never do as the enemies' side's turn ends, so the state after that turn's end is known with it on them.
    /// </summary>
    [Fact]
    public void ChainsOfBindingClearsBoundOnlyAsItsOwnersTurnEnds()
    {
        var reading = HookReader.Read(typeof(MegaCrit.Sts2.Core.Models.Powers.ChainsOfBindingPower), RuntimeCode.Read);
        Assert.True(reading.Hooks.Single(hook => hook.Hook == nameof(HookName.BeforeSideTurnEnd)).Translated);
        var program = reading.Spec.Of(HookName.BeforeSideTurnEnd)!;
        var clear = Assert.Single(program.Steps.OfType<ClearAfflictionsStep>());
        Assert.Equal(SimAffliction.Bound, clear.Affliction);
        Assert.Contains("TakesPart", clear.When!.ToString(), StringComparison.Ordinal);
        var gaps = ReadModels.TurnEndGaps(CoverageLedger.ModelTypes(), RuntimeCode.Read).ToDictionary(gap => gap.Name, StringComparer.Ordinal);
        Assert.False(gaps[PowerId.ChainsOfBinding.Name].ActsForAPlayer);
        Assert.True(gaps[PowerId.ChainsOfBinding.Name].ActsForAnEnemy); // its other hooks aren't read: an enemy's, taking part, would act unfollowed
    }

    [Fact]
    public void TheSimulatorTestsGapsAreTheInstalledGamesCode()
    {
        var actual = HookProgramJson.WriteTurnEndGaps(ReadModels.TurnEndGaps(CoverageLedger.ModelTypes(), RuntimeCode.Read));
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1")
        {
            File.WriteAllText(GapsFile, actual.ReplaceLineEndings("\n") + "\n");
            return;
        }
        Assert.True(File.Exists(GapsFile), $"missing {GapsFile}: generate it with SPIREQOL_UPDATE_SNAPSHOT=1");
        Assert.True(File.ReadAllText(GapsFile).ReplaceLineEndings("\n").TrimEnd() == actual.ReplaceLineEndings("\n").TrimEnd(),
            $"{GapsFile} isn't what the installed game's code reads: regenerate it with SPIREQOL_UPDATE_SNAPSHOT=1 and explain the change");
    }
}
