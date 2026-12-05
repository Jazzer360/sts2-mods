using SpireQoL.Diagnostics;
using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #92, rule 1: the play check counts every skipped check by reason in the combat summary. A skip is typed (CheckSkip):
/// its reason is what it's counted under, its detail (card and action names, amounts) only in its log line.
/// </summary>
public class SkipReasonTests
{
    /// <summary>
    /// Every excuse the play check makes is a CheckSkip (ModelLines.Skip), so it's counted (decision #92, rule 1) and grouped by its
    /// reason: the names and amounts in its detail never split the count.
    /// </summary>
    [Theory]
    [InlineData("no tab", nameof(SkipReason.FiredDuringRandomAutoPlays), "Juggernaut", "no tab: fired during random auto-plays", "no tab: not checked (fired during random auto-plays): Juggernaut")]
    [InlineData("block", nameof(SkipReason.RandomAutoPlays), "predicted 4, actual 7", "block: random auto-plays", "block: not checked (random auto-plays): predicted 4, actual 7")]
    [InlineData("state after the play", nameof(SkipReason.AutoPlayedCards), null, "state after the play: auto-played cards", "state after the play: not checked (auto-played cards)")]
    [InlineData("", nameof(SkipReason.AnotherActionDuringChoice), "BloodPotion: proc Juggernaut missing", "another action ran during your choice",
        "not checked (another action ran during your choice): BloodPotion: proc Juggernaut missing")]
    [InlineData("damage to enemies", nameof(SkipReason.FightEndedKillingHitUnlogged), "predicted 6-9, actual 3",
        "damage to enemies: the fight ended: the game logs nothing from the killing hit on",
        "damage to enemies: not checked (the fight ended: the game logs nothing from the killing hit on): predicted 6-9, actual 3")]
    public void SkipsAreCountedByReasonAndLoggedWithTheirDetail(string what, string why, string? detail, string reason, string line)
    {
        var skip = new CheckSkip(what, Reason(why), detail);
        Assert.Equal(reason, skip.Reason);
        Assert.Equal(line, skip.Line);
        Assert.Equal(reason, (skip with { Detail = detail + " and more" }).Reason);
    }

    [Fact]
    public void ModelLinesKeepEachSkipAndItsLine()
    {
        var lines = new ModelLines();
        lines.Add("a note");
        lines.Skip("budget", SkipReason.RandomAutoPlays);
        Assert.Equal(new[] { "a note", "budget: not checked (random auto-plays)" }, lines);
        Assert.Equal("budget: random auto-plays", Assert.Single(lines.Skips).Reason);
    }

    /// <summary>
    /// Decision #108: only a skip no model could close is expected (the play ended the fight: the game stopped logging or cleaned up
    /// first; or it ended your turn; decision #577 sorts the rest, each reason's group its own since decision #578). The others here count against the turn.
    /// </summary>
    [Theory]
    [InlineData("state after the play", nameof(SkipReason.FightEnded), true)]
    [InlineData("block", nameof(SkipReason.FightEndedKillingHitUnlogged), true)]
    [InlineData("state after the play", nameof(SkipReason.TurnEnded), true)]
    [InlineData("block", nameof(SkipReason.RandomAutoPlays), false)]
    [InlineData("lethal", nameof(SkipReason.BoardAfterCapOrUnmodelled), false)]
    public void OnlyTheFightOrTurnEndingIsExpected(string what, string why, bool expected) => Assert.Equal(expected, new CheckSkip(what, Reason(why)).Group == SkipGroup.Expected);

    /// <summary>Decisions #92, #107: when a card's search stopped at a cap, the issues about the simulator's tabs aren't reported; the others are.</summary>
    [Theory]
    [InlineData("no tab: EnragePower fired", true)]
    [InlineData("didn't fire: Kunai", true)]
    [InlineData("block: predicted 4, actual 0", true)]
    [InlineData("damage to enemies: predicted 3, actual 6", true)]
    [InlineData("damage to you: predicted 0, actual 2", true)]
    [InlineData("after play enemy HP: Cultist predicted 10, actual 4", false)]
    [InlineData("draws: predicted 2, actual 1", false)]
    [InlineData("lethal: E1 predicted to die before acting in every outcome of this play, but after it: 50%", true)]
    public void TabIssuesDependOnTheSimulation(string issue, bool fromSim) => Assert.Equal(fromSim, ProcAudit.SimDependent(issue));

    /// <summary>A reason by its declared name (test data can't hold a SkipReason).</summary>
    private static SkipReason Reason(string name)
        => (SkipReason)(typeof(SkipReason).GetField(name)?.GetValue(null) ?? throw new ArgumentException($"no SkipReason named {name}"));
}
