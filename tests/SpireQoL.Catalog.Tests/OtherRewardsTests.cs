using HarmonyLib;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Rewards;
using SpireQoL.Features;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>What the card reward check is told of the rewards beside it (decision #897, issue #618: 2 cards added where the pick adds 1).</summary>
[Collection(GameFightCollection.Name)]
public class OtherRewardsTests
{
    private static void Take(Reward reward) => AccessTools.PropertySetter(typeof(Reward), nameof(Reward.SuccessfullySelected)).Invoke(reward, new object[] { true });

    private static SpecialCardReward StolenCard(GameFight gameFight) => new(gameFight.Add<StrikeRegent>(), gameFight.Me);

    [Fact]
    public void AStolenCardTakenBackRightAfterThePickIsAnotherReward()
    {
        // SwipePower.BeforeDeath: the Thieving Hopper's stolen card is a reward of its own beside the fight's card reward, and joins the deck as it's clicked.
        var stolen = StolenCard(new GameFight());
        var others = new OtherRewards(new Reward[] { stolen });
        Assert.Null(others.Taken);
        Take(stolen);
        Assert.Same(stolen, others.Taken);
    }

    [Fact]
    public void OneTakenBeforeTheCardRewardOpenedIsntCounted()
    {
        var stolen = StolenCard(new GameFight());
        Take(stolen);
        Assert.Null(new OtherRewards(new Reward[] { stolen }).Taken);
    }

    [Fact]
    public void ALinkedSetsRewardsAreEachRead()
    {
        var gameFight = new GameFight();
        var gold = new GoldReward(amount: 20, gameFight.Me);
        var others = new OtherRewards(new Reward[] { new LinkedRewardSet(new List<Reward> { gold }, gameFight.Me) });
        Take(gold);
        Assert.Same(gold, others.Taken);
    }
}
