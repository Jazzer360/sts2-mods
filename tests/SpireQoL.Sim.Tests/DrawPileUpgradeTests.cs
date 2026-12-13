using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your piles upgraded (CardCmd.Upgrade of every card in them: Apotheosis's; SimDrawPile.WithUpgraded): each card that an upgrade could change becomes its
/// upgraded profile, in the piles asked for only, and copies that end up alike are one group again, every copy counted.
/// </summary>
public class DrawPileUpgradeTests
{
    private static readonly SimDrawCard StrikePlus = new("strike+");
    private static readonly SimDrawCard Strike = new("strike") { Upgradable = true, UpgradedTo = StrikePlus };
    private static readonly SimDrawCard Wound = new("wound");

    private static SimDrawPile Piles() => new()
    {
        Top = { Strike },
        Rest = { new SimDrawGroup(Strike, 2), new SimDrawGroup(StrikePlus, 1), new SimDrawGroup(Wound, 1) },
        Discard = { new SimDrawGroup(Strike, 1) },
    };

    [Fact]
    public void TheDrawPilesCardsAreUpgradedAndAlikeCopiesJoin()
    {
        var upgraded = Piles().WithUpgraded(draw: true, discard: false)!;
        Assert.Equal("strike+", Assert.Single(upgraded.Top).Key);
        // Two Strikes upgraded join the Strike+ already there: three, then the Wound, in the profiles' order.
        Assert.Equal(new[] { ("strike+", 3), ("wound", 1) }, upgraded.Rest.Select(group => (group.Card.Key, group.Count)));
        Assert.Equal("strike", Assert.Single(upgraded.Discard).Card.Key);
        Assert.Null(upgraded.DiscardOrder);
    }

    [Fact]
    public void TheDiscardPilesCardsAreUpgradedAlone()
    {
        var upgraded = Piles().WithUpgraded(draw: false, discard: true)!;
        Assert.Equal("strike", Assert.Single(upgraded.Top).Key);
        Assert.Equal(new[] { ("strike", 2), ("strike+", 1), ("wound", 1) }, upgraded.Rest.Select(group => (group.Card.Key, group.Count)));
        Assert.Equal("strike+", Assert.Single(upgraded.Discard).Card.Key);
        Assert.NotNull(upgraded.DiscardOrder); // its followed copies' order, none here
    }
}
