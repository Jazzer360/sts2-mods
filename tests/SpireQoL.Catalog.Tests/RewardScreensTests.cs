using SpireQoL.Features;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>Which card reward a pick is checked as (decision #929): each by its own screen.</summary>
public class RewardScreensTests
{
    private const ulong First = 11, Second = 12;

    [Fact]
    public void ASecondCardRewardWithNoFrameBetweenIsAnother() =>
        Assert.Equal(RewardScreens.Step.CheckThenOpen, RewardScreens.Next(watched: First, stillOpen: false, shown: Second));

    [Fact]
    public void ARewardIsWatchedFromItsOpeningToItsScreensGoing()
    {
        Assert.Equal(RewardScreens.Step.None, RewardScreens.Next(watched: null, stillOpen: false, shown: null));
        Assert.Equal(RewardScreens.Step.Open, RewardScreens.Next(watched: null, stillOpen: false, shown: First));
        Assert.Equal(RewardScreens.Step.None, RewardScreens.Next(watched: First, stillOpen: true, shown: First));
        // Covered by the map: the same reward, its pick still to come.
        Assert.Equal(RewardScreens.Step.None, RewardScreens.Next(watched: First, stillOpen: true, shown: null));
        Assert.Equal(RewardScreens.Step.Check, RewardScreens.Next(watched: First, stillOpen: false, shown: null));
    }

    [Theory]
    [InlineData(typeof(MegaCrit.Sts2.Core.Rewards.CardReward), "OnSelect", "CardPileCmd", "Add", "NOverlayStack", "Remove")]
    [InlineData(typeof(MegaCrit.Sts2.Core.Models.Relics.BingBong), "AfterCardChangedPiles", "CardPileCmd", "Add", "CardCmd", "PreviewCardPileAdd")]
    public void TheGameTakesTheScreenAwayOnceThePickIsDone(Type type, string method, string first, string firstName, string then, string thenName)
    {
        // The order the check rests on, read from the installed game: the card added (each listener awaited in it) before the screen is taken away, and Bing
        // Bong's copy added inside its own hook, awaited there for what it previews.
        var hook = type.GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)!;
        var calls = Procs.Programs.RuntimeCode.Read(Procs.Programs.ProgramReader.BodyOf(hook)).Select(instruction => instruction.Member).OfType<Procs.Programs.CodeMember>().ToList();
        var adds = calls.FindIndex(call => call.DeclaringType == first && call.Name == firstName);
        var goes = calls.FindLastIndex(call => call.DeclaringType == then && call.Name == thenName);
        Assert.True(adds >= 0 && goes > adds, $"{type.Name}.{method}: {first}.{firstName} at {adds}, {then}.{thenName} at {goes}");
    }
}
