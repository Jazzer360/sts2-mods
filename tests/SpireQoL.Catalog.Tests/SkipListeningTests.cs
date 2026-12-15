using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What a projection's skipped commands set off (decision #867), read from the game's code: the hooks each command tells (CardCmd.Exhaust awaits
/// Hook.AfterCardExhausted, which calls every listener's AfterCardExhausted), and each listener of them with what its own code there does. The simulator
/// tests' copy (tests/SpireQoL.Sim.Tests/ReadModels/skip-listeners.json) is the installed game's (SPIREQOL_UPDATE_SNAPSHOT=1 regenerates it).
/// </summary>
public class SkipListeningTests
{
    private static string ListeningFile => Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Sim.Tests", "ReadModels", "skip-listeners.json");

    private static SkipListening Listening(BranchCode code) => code.Reading("skip listening", branch => ReadModels.Listening(branch.Assembly.GetTypes(), branch.Read));

    [Fact]
    public void AnExhaustTellsItsListenersFromItsCode()
    {
        var game = typeof(CharonsAshes).Assembly;
        var exhaust = new CodeMember(CodeMemberKind.Method, "CardCmd", "Exhaust") { Namespace = "MegaCrit.Sts2.Core.Commands", ParameterCount = 4 };
        var told = ReadModels.HooksTold(game, exhaust, RuntimeCode.Read);
        Assert.NotNull(told);
        Assert.Contains("AfterCardExhausted", told!);
        // Its CardPileCmd.Add to the exhaust pile, read in turn.
        Assert.Contains("AfterCardChangedPiles", told!);
    }

    /// <summary>
    /// CharonsAshes.AfterCardExhausted deals damage to every enemy when its owner's card is exhausted (CreatureCmd.Damage: what a projection follows, a
    /// hit's hooks); FeelNoPainPower.AfterCardExhausted gains block (CreatureCmd.GainBlock: what it doesn't), which tells AfterBlockGained in turn, where
    /// JuggernautPower deals damage.
    /// </summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void EachListenersAnswerIsReadFromItsCode(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var listening = Listening(BranchCode.Of(path));
        var charons = Assert.Single(listening.Listeners, listener => listener.Name == nameof(CharonsAshes) && listener.Hook == "AfterCardExhausted");
        Assert.True(charons.Follows);
        Assert.True(charons.OwnersOnly, "its card.Owner == base.Owner");
        var feelNoPain = Assert.Single(listening.Listeners, listener => listener.Name == nameof(FeelNoPainPower) && listener.Hook == "AfterCardExhausted");
        Assert.False(feelNoPain.Follows);
        Assert.Contains("AfterBlockGained", feelNoPain.Tells!);
        Assert.Contains(listening.Listeners, listener => listener.Name == nameof(JuggernautPower) && listener.Hook == "AfterBlockGained" && listener.Follows);
        // A temporary power's AfterPowerAmountChanged acts only on its own change (power == this).
        Assert.Contains(listening.Listeners, listener => listener.Name == nameof(AnticipatePower) && listener.Hook == "AfterPowerAmountChanged" && listener.OnlyItsOwn);
        // The players' hand's draw (CombatManager.SetupPlayerTurn's CardPileCmd.Draw) tells the draw's listeners.
        Assert.Contains("AfterCardDrawn", listening.DrawTells);
        Assert.DoesNotContain(SkipListening.NotRead, listening.DrawTells);
    }

    /// <summary>
    /// Toasty Mittens' pick (decision #866) and Infinite Blades' Shivs (Shiv.CreateInHand, another model's helper the reader follows into) are gone past
    /// by a projection, each with what its commands set off.
    /// </summary>
    [Fact]
    public void ASkippedBodyKeepsWhatItsCommandsSetOff()
    {
        var toasty = HookReader.Read(typeof(ToastyMittens), RuntimeCode.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.AfterPlayerTurnStart);
        Assert.Contains("AfterCardExhausted", toasty.Steps.OfType<Sim.UnknownStep>().Single().Tells!);
        var blades = HookReader.Read(typeof(InfiniteBladesPower), RuntimeCode.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.BeforeHandDraw);
        var skipped = blades.Steps.OfType<Sim.UnknownStep>().Single();
        Assert.True(skipped.ForecastIgnores);
        Assert.Contains("AfterCardGeneratedForCombat", skipped.Tells!);
    }

    [Fact]
    public void TheSimulatorTestsListeningIsTheInstalledGamesCode()
    {
        var actual = HookProgramJson.WriteSkipListening(ReadModels.Listening(CoverageLedger.ModelTypes(), RuntimeCode.Read));
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1")
        {
            File.WriteAllText(ListeningFile, actual.ReplaceLineEndings("\n") + "\n");
            return;
        }
        Assert.True(File.Exists(ListeningFile), $"missing {ListeningFile}: generate it with SPIREQOL_UPDATE_SNAPSHOT=1");
        Assert.True(File.ReadAllText(ListeningFile).ReplaceLineEndings("\n").TrimEnd() == actual.ReplaceLineEndings("\n").TrimEnd(),
            $"{ListeningFile} isn't what the installed game's code reads: regenerate it with SPIREQOL_UPDATE_SNAPSHOT=1 and explain the change");
    }
}
