using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check holds a No Draw play to its tab (decision #710: its read model's trigger tab, where every outcome of some aim stops a draw). A firing with
/// no tab is excused only where the simulation at the target played at stopped a draw in some outcomes but not every one (a roll decided it:
/// ProcAudit.StoppedADrawByARoll); one every outcome there stopped had its tab due, and is reported.
/// </summary>
[Collection(GameFightCollection.Name)]
public class NoDrawPlayCheckTests
{
    [Fact]
    public void NoDrawIsADrawStopperWithATab()
    {
        GameModels.EnsureLoaded();
        var noDraw = SimModels.Get(PowerId.NoDraw.Name);
        Assert.NotNull(noDraw);
        Assert.Equal(TabKind.Trigger, noDraw!.Tab);
        Assert.True(noDraw.Overrides(nameof(SimModel.ShouldDraw)));
    }

    [Fact]
    public void ADrawStoppedInEveryOutcomeIsHeldToItsTab()
    {
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll((Least: 1, Most: 1)));
        Assert.True(Diagnostics.ProcAudit.StoppedADrawByARoll((Least: 0, Most: 1)));
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll((Least: 0, Most: 0)));
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(null));
    }

    /// <summary>
    /// Decision #721: a play whose hand choice auto-plays a pick (Decisions, Decisions) is held part by part. A stop in the pick's play (a flash past
    /// the pick's first play, history index 10) is held to the pick's own outcome, never excused by the card's own play before it stopping one by a roll.
    /// </summary>
    [Fact]
    public void AStopIsHeldToThePartOfThePlayItCameIn()
    {
        var roll = (Least: 0, Most: 1);
        var none = (Least: 0, Most: 0);
        // No pick: the play's own outcome.
        Assert.True(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 4 }, pickFrom: null, own: roll, before: null));
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 4 }, pickFrom: null, own: none, before: roll));
        // A stop in the pick's play: the card's own roll before it doesn't excuse it.
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 12 }, pickFrom: 10, own: none, before: roll));
        Assert.True(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 12 }, pickFrom: 10, own: roll, before: none));
        // A stop before the pick's play (as the history stood at its first play's entry, or earlier): the card's own outcome.
        Assert.True(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 10 }, pickFrom: 10, own: none, before: roll));
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 6 }, pickFrom: 10, own: roll, before: none));
        // A stop in each part: each held to its own.
        Assert.True(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 6, 12 }, pickFrom: 10, own: roll, before: roll));
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(new[] { 6, 12 }, pickFrom: 10, own: roll, before: none));
        // No flash: nothing to excuse.
        Assert.False(Diagnostics.ProcAudit.StoppedADrawByARoll(Array.Empty<int>(), pickFrom: null, own: roll, before: null));
    }
}
