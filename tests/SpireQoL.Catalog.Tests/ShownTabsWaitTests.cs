using SpireQoL.Cards;
using SpireQoL.Diagnostics;
using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The shown-tabs check waits for what it compares (decision #583): a simulation still running as the play began (the 2026-12-04 dev stream's Defend
/// at t≈1087, whose searches took 0.3 ms) is finished in the background, and the tabs shown are compared with the play's prediction once both are
/// done; still running at the last wait, it's not finished; a search stopped at a cap is the cap's gap.
/// </summary>
public class ShownTabsWaitTests
{
    private static TabSpec Tab(string key, bool crossed = false, int? number = null, bool aimed = false) =>
        new(key, Icon: null, Crossed: crossed, Number: number, Aimed: aimed);

    private static ShownSide Side(params TabSpec[] tabs) => new(tabs, Capped: false);

    private static ShownSide CappedSide() => new(Array.Empty<TabSpec>(), Capped: true);

    [Fact]
    public void BothFinishedAsThePlayBeganAreComparedAtOnce()
    {
        var calls = 0;
        var waiting = new ShownTabsWait(_ => { calls++; return Side(Tab("proc:Juggernaut", number: 5)); });
        Assert.True(waiting.TryFinish(Side(Tab("proc:Juggernaut", number: 5)), last: false, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Null(skip);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void AShownSimulationStillRunningIsComparedOnceItsDone()
    {
        var asked = new List<bool>();
        var waiting = new ShownTabsWait(wait =>
        {
            asked.Add(wait);
            return asked.Count < 3 ? null : Side(Tab("lethal"));
        });
        var atPlay = Side(Tab("lethal", aimed: true));
        Assert.False(waiting.TryFinish(atPlay, last: false, out _, out _));
        Assert.False(waiting.TryFinish(atPlay, last: false, out _, out _));
        Assert.True(waiting.TryFinish(atPlay, last: false, out var differences, out var skip));
        Assert.Null(skip);
        Assert.Equal(new[] { "tabs shown: lethal shown as plain, predicted plain aimed as the play began" }, differences);
        Assert.Equal(new[] { false, false, false }, asked);
    }

    [Fact]
    public void ThePlaysOwnPredictionStillRunningIsWaitedForFirst()
    {
        var calls = 0;
        var waiting = new ShownTabsWait(_ => { calls++; return Side(Tab("proc:Thorns", crossed: true)); });
        Assert.False(waiting.TryFinish(atPlay: null, last: false, out _, out _));
        Assert.Equal(0, calls);
        Assert.True(waiting.TryFinish(Side(Tab("proc:Thorns", crossed: true)), last: false, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Null(skip);
    }

    [Fact]
    public void AShownSideStoppedBeforeItWasOverIsNotFinishedAtOnce()
    {
        // Decision #680: a search of the shown side cancelled meanwhile never finishes; it's said at once, not at the last ask a minute on.
        var asked = new List<bool>();
        var waiting = new ShownTabsWait(wait => { asked.Add(wait); return ShownSide.NeverFinished; });
        Assert.True(waiting.TryFinish(Side(Tab("proc:Thorns", crossed: true)), last: false, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Same(SkipReason.ShownNotFinished, skip);
        Assert.Equal(new[] { false }, asked);
    }

    [Fact]
    public void ThePlaysSideStoppedBeforeItWasOverStopsTheShownSide()
    {
        // Decision #680: the play's own prediction never finishes (its search stopped, or nothing kept running): there's nothing to compare, so the
        // shown side is asked its last answer at once, which stops its searches, rather than waited for until the play check's last ask.
        var asked = new List<bool>();
        var waiting = new ShownTabsWait(wait => { asked.Add(wait); return null; });
        Assert.True(waiting.TryFinish(ShownSide.NeverFinished, last: false, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Same(SkipReason.ShownNotFinished, skip);
        Assert.Equal(new[] { true }, asked);
    }

    [Fact]
    public void StillRunningAtTheLastWaitIsNotFinished()
    {
        var asked = new List<bool>();
        var waiting = new ShownTabsWait(wait => { asked.Add(wait); return null; });
        Assert.True(waiting.TryFinish(Side(), last: true, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Same(SkipReason.ShownNotFinished, skip);
        Assert.Equal(new[] { true }, asked);
        // The play's own still running at the last: nothing to compare with, but the shown side has its last ask, which stops its searches
        // (decision #677: a pinned search left running ran on to its caps).
        var lastAsked = new ShownTabsWait(last => { asked.Add(last); return Side(); });
        Assert.True(lastAsked.TryFinish(atPlay: null, last: true, out _, out var notFinished));
        Assert.Same(SkipReason.ShownNotFinished, notFinished);
        Assert.Equal(new[] { true, true }, asked);
    }

    [Fact]
    public void ASearchStoppedAtACapIsTheCapsGap()
    {
        Assert.True(new ShownTabsWait(_ => CappedSide()).TryFinish(Side(), last: false, out var differences, out var skip));
        Assert.Null(differences);
        Assert.Same(SkipReason.ShownCapped, skip);
        Assert.True(new ShownTabsWait(_ => Side()).TryFinish(CappedSide(), last: false, out _, out var atPlayCapped));
        Assert.Same(SkipReason.ShownCapped, atPlayCapped);
        Assert.Equal(SkipGroup.Gap, SkipReason.ShownCapped.Group);
        Assert.NotEqual(SkipReason.ShownNotFinished.Text, SkipReason.ShownCapped.Text);
    }

    [Fact]
    public void WhatThePlayerSeesOfEachTabIsCompared()
    {
        var differences = ShownTabsWait.Differences(
            new[] { Tab("proc:Juggernaut", number: 5), Tab("proc:Thorns", crossed: true), Tab("proc:Kunai") },
            new[] { Tab("proc:Juggernaut", number: 6), Tab("proc:Thorns", crossed: true), Tab("lethal") });
        Assert.Equal(new[]
        {
            "tabs shown: proc:Juggernaut shown as plain 5, predicted plain 6 as the play began",
            "tabs shown: proc:Kunai shown (plain), not predicted as the play began",
            "tabs shown: lethal not shown, predicted (plain) as the play began",
        }, differences);
        Assert.Null(ShownTabsWait.Differences(new[] { Tab("proc:Kunai") }, new[] { Tab("proc:Kunai") }));
    }
}
