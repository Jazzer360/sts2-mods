using SpireQoL.Diagnostics;
using SpireQoL.Sim;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every card class's own hooks (HookReader.CardHooks: the game's hook methods it overrides) on both branches' code, each run by the engine for a read card,
/// never run for a reason of the reader's (outside fights), reviewed (CardCoverage.CardHooksReviewed: an engine rule of its own follows it, or nothing a
/// prediction reads changes), or unknown where it acts (decision #515), never a gap: a card hook a game update adds fails here before its silent nothing
/// reaches a player, and in a player's game it's unknown where it acts (or its class unread).
/// </summary>
public class CardHookScanTests(ITestOutputHelper output)
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>Each card hook's status on a branch, by "Class.Hook".</summary>
    internal static SortedDictionary<string, string> Statuses(BranchCode code)
    {
        var statuses = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in HookReader.Cards(code.Assembly.GetTypes()))
        {
            var hooks = HookReader.CardHooks(type).Select(hook => hook.Name).ToHashSet(StringComparer.Ordinal);
            if (hooks.Count == 0) continue;
            var reading = HookReader.ReadCard(type, code.Read);
            foreach (var hook in reading.Hooks.Where(hook => hooks.Contains(hook.Hook)))
                statuses[HookReader.CardHookKey(type.Name, hook.Hook)] =
                    hook.Gap != null ? "neither: " + hook.Gap
                    : hook.Unknown != null ? "unknown where it acts"
                    : hook.NotRun?.StartsWith(HookReader.Reviewed, StringComparison.Ordinal) == true ? "reviewed"
                    : hook.NotRun != null ? "never run: " + hook.NotRun
                    : "run";
        }
        return statuses;
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCardHookIsRunReviewedOrUnknownWhereItActs(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var statuses = Statuses(BranchCode.Of(PathOf(branch)));
        foreach (var (hook, status) in statuses) output.WriteLine($"{hook}: {status}");
        var neither = statuses.Where(entry => entry.Value.StartsWith("neither", StringComparison.Ordinal)).Select(entry => $"{entry.Key}: {entry.Value}").ToList();
        Assert.True(neither.Count == 0, "Card hooks the engine doesn't run, neither reviewed nor unknown where they act (review them in CardCoverage.CardHooksReviewed, or give the simulator the hook):\n" + string.Join("\n", neither));
        // A review names a card hook that is one, and the engine doesn't run it (beta's cards: main lacks some).
        var stale = CardCoverage.CardHooksReviewed.Keys.Where(key => statuses.TryGetValue(key, out var status) ? status != "reviewed" : branch == "beta")
            .Select(key => $"{key}: {statuses.GetValueOrDefault(key) ?? "no such card hook"}").ToList();
        Assert.True(stale.Count == 0, "Reviewed, but not a card hook the engine doesn't run:\n" + string.Join("\n", stale));
        // The scan sees what it looks for: Void's run, Drum of Battle's reviewed, Midnight's unknown where it acts. Enthralled's ShouldPlay is run (decision
        // #524: true wherever an auto-play asks it), and Epic Retrieval's AfterArrowDislodged and Wah Hammer's ModifyDamageMultiplicative on beta (decisions #529,
        // #537: main has neither card).
        Assert.Equal("run", statuses["Void.AfterCardDrawn"]);
        // Kingly Kick's own cost as it's drawn (decision #753: ChangeDrawnCostStep).
        Assert.Equal("run", statuses["KinglyKick.AfterCardDrawn"]);
        Assert.Equal("run", statuses["Enthralled.ShouldPlay"]);
        if (branch == "beta")
        {
            Assert.Equal("run", statuses["EpicRetrieval.AfterArrowDislodged"]);
            Assert.Equal("run", statuses["WahHammer.ModifyDamageMultiplicative"]);
        }
        Assert.Equal("reviewed", statuses["DrumOfBattle.AfterCardExhausted"]);
        Assert.Equal("unknown where it acts", statuses["Midnight.AfterCardExhausted"]);
    }
}
