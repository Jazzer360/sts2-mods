using SpireQoL.Sim;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every card class's own hooks read (decision #535) have a status, on both branches' code: nothing to run, read (a listener from its owner's piles),
/// reviewed (its only gaps its code in hand as the turn ends, unfollowed by review: decision #510) or unread (a simulation with it in a player's piles
/// unknown, with its reason): never in between, its hooks silently nothing. A class read now as unread fails here, so a game update's is reviewed before a
/// player meets its `?`; one with a gap of any kind (its own value an upgrade of a copy can change, its copy's own facts) is unread, never skipped.
/// </summary>
public class CardReadScanTests(ITestOutputHelper output)
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCardClassIsReadReviewedOrUnreadNeverInBetween(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var unread = new List<string>();
        var reviewed = new List<string>();
        foreach (var type in HookReader.Cards(code.Assembly.GetTypes()).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            if (SimModels.IsHandWritten(type.Name)) continue;
            var (status, why) = ReadModels.CardStatusOf(type.Name, HookReader.ReadCard(type, code.Read));
            if (status == ReadModels.CardReadStatus.Unread) unread.Add($"{type.Name}: {why}");
            if (status == ReadModels.CardReadStatus.Reviewed) reviewed.Add(type.Name);
            if (status is ReadModels.CardReadStatus.Unread or ReadModels.CardReadStatus.Reviewed) output.WriteLine($"{type.Name}: {status} {why}");
        }
        Assert.True(unread.Count == 0, "Card classes whose own hooks aren't read whole (read the gap, or review it; a player's simulation with one is unknown):\n" + string.Join("\n", unread));
        // The reviewed ones are the owner's calls (decision #510): Debt's gold, Doubt's Weak and Shame's Frail stay unfollowed.
        Assert.Equal(new[] { "Debt", "Doubt", "Shame" }, reviewed);
    }

    [Fact]
    public void AClassWhoseOnlyGapIsItsOwnValueIsUnread()
    {
        // Decision #535: its own value an upgrade of a copy can change (HookReader.ReadCard's "(its values)" gap) was neither read nor unread: its hooks
        // silently nothing. Now unread, with the gap as its reason. So is a copy's own facts read where they aren't followed.
        foreach (var gap in new[]
                 {
                     new HookReading("(its values)", "gap: its own Energy, which an upgrade of a copy can change"),
                     new HookReading("AfterCardDrawn (its copy)", "gap: its copy's own facts, which the simulator follows only for a card acting in its owner's hand as the turn ends"),
                 })
        {
            var reading = new ModelReading(new ModelSpec("SomeCard", ModelKind.Card, new[] { new HookProgram(HookName.AfterCardDrawn, Array.Empty<HookStep>()) }),
                new[] { new HookReading("AfterCardDrawn", null), gap });
            var (status, why) = ReadModels.CardStatusOf("SomeCard", reading);
            Assert.Equal(ReadModels.CardReadStatus.Unread, status);
            Assert.Contains(gap.Gap!, why);
        }
    }
}
