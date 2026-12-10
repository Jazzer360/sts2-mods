using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check's excuse for a source a random hit or kill set off (decision #95) asks the source's code whether it reacts to a death or a hit dealt, or to
/// damage or HP its owner loses (ProcAudit.KillReactive, HpLossReactive: decision #717), where it named them. Every source the lists named is found, and one
/// that reacts to neither isn't.
/// </summary>
public class ReactiveSourcesReadTests
{
    [Theory]
    [InlineData(typeof(GremlinHorn))]
    [InlineData(typeof(CompostPower))]
    [InlineData(typeof(MightyWings))]
    public void TheKillReactiveSourcesAreReadFromTheirCode(Type type) => Assert.True(Diagnostics.ProcAudit.KillReactive(type));

    [Theory]
    [InlineData(typeof(TungstenRod))]
    [InlineData(typeof(SelfFormingClay))]
    [InlineData(typeof(EmotionChip))]
    [InlineData(typeof(CentennialPuzzle))]
    [InlineData(typeof(DemonTongue))]
    [InlineData(typeof(RedSkull))]
    [InlineData(typeof(InfernoPower))]
    [InlineData(typeof(RupturePower))]
    public void TheHpLossReactiveSourcesAreReadFromTheirCode(Type type) => Assert.True(Diagnostics.ProcAudit.HpLossReactive(type));

    [Theory]
    [InlineData(typeof(StrengthPower))]
    [InlineData(typeof(Anchor))]
    public void ASourceReactingToNeitherIsNeither(Type type)
    {
        Assert.False(Diagnostics.ProcAudit.KillReactive(type));
        Assert.False(Diagnostics.ProcAudit.HpLossReactive(type));
    }
}
