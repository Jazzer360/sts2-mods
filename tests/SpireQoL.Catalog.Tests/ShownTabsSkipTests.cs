using SpireQoL.Features;
using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check's shown-tabs check (decision #861): with Proc Tags off its frame doesn't run, so no proc tab is drawn in your hand and there is nothing
/// shown to hold to the play's start. That skip is nothing to check, apart from "none recorded in hand" with Proc Tags on, which stays a gap.
/// </summary>
public class ShownTabsSkipTests
{
    [Fact]
    public void ProcTagsIsOnUnlessItsSwitchIsOff()
    {
        Assert.True(ProcIndicatorsFeature.IsOn(new Dictionary<string, bool>()));
        Assert.True(ProcIndicatorsFeature.IsOn(new Dictionary<string, bool> { [ProcIndicatorsFeature.FeatureId] = true }));
        Assert.False(ProcIndicatorsFeature.IsOn(new Dictionary<string, bool> { [ProcIndicatorsFeature.FeatureId] = false }));
        // Another feature's switch leaves it as it is.
        Assert.True(ProcIndicatorsFeature.IsOn(new Dictionary<string, bool> { ["card-indicators"] = false }));
    }

    [Fact]
    public void ItsIdIsTheSettingsKey()
    {
        Assert.Equal("proc-indicators", ProcIndicatorsFeature.FeatureId);
        Assert.True(new ProcIndicatorsFeature(ctx: null!).EnabledByDefault);
    }

    [Fact]
    public void ProcTagsOffIsNothingToCheckAndNoneRecordedAGap()
    {
        Assert.Equal(SkipGroup.Expected, SkipReason.ShownProcTagsOff.Group);
        Assert.Equal(SkipGroup.Gap, SkipReason.ShownNoneRecorded.Group);
    }
}
