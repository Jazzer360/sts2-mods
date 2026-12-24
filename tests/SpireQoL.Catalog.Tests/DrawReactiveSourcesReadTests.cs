using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The play check's excuse for a source a drawn card set off asks the source's code whether it reacts to a card being drawn (ProcAudit.DrawReactive:
/// decision #720), where it named them; the shuffle check's skip asks whether the simulator follows it too (DrawReactiveUnfollowed). Every source the list
/// named is found, one that doesn't react to draws isn't, and the ones read from their code (their draws and auto-plays in the prediction) don't skip the
/// shuffle check.
/// </summary>
public class DrawReactiveSourcesReadTests
{
    [Theory]
    [InlineData(typeof(PagestormPower))]
    [InlineData(typeof(IterationPower))]
    [InlineData(typeof(HellraiserPower))]
    [InlineData(typeof(ChainsOfBindingPower))]
    [InlineData(typeof(AutomationPower))]
    public void TheDrawReactiveSourcesAreReadFromTheirCode(Type type) => Assert.True(Diagnostics.ProcAudit.DrawReactive(type));

    [Theory]
    [InlineData(typeof(StrengthPower))]
    [InlineData(typeof(Anchor))]
    public void ASourceNotReactingToDrawsIsntOne(Type type) => Assert.False(Diagnostics.ProcAudit.DrawReactive(type));

    [Theory]
    [InlineData(typeof(PagestormPower), false)]
    [InlineData(typeof(IterationPower), false)]
    [InlineData(typeof(HellraiserPower), false)]
    [InlineData(typeof(ChainsOfBindingPower), false)] // read since decision #891
    public void OnlyADrawReactionTheSimulatorDoesntFollowSkipsTheShuffleCheck(Type type, bool skips)
    {
        GameModels.EnsureLoaded();
        Assert.Equal(skips, Diagnostics.ProcAudit.DrawReactiveUnfollowed(type));
    }
}
