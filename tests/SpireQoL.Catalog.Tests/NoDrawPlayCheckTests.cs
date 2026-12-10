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
}
