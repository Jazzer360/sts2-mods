using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Ways of picking that end the same are one (decision #443): a branch of a pick of yours whose state equals another's apart from the picks made, where
/// the other is everything a way of picking an earlier or the same pick gives, is left out (SimEngine.MergeEqualPicks), the pick it was made in given
/// one option fewer. A chance over the picks (SimOutcome.ChoiceBounds) gives what it gave, from fewer branches; branches equal only after some rolls stay
/// apart, since a way of picking is held whole.
/// </summary>
public class PickMergeTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    /// <summary>Two plain cards and a Burn in your hand beside the card played, three plain cards to draw.</summary>
    private static SimState PlainPlainBurn()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1 + 3;
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3) } };
        return state;
    }

    /// <summary>A card that discards two cards you pick from your hand (Prepared+'s, Hidden Daggers' body), your hand's cards by profile.</summary>
    private static SimPlay DiscardsTwo() => new()
    {
        Name = "Prepared", HandCard = 7, HandDelta = -1,
        Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Discarded, Most = 2, PickedFrom = new[] { new SimDrawGroup(Plain, Count: 2), new SimDrawGroup(Burn, Count: 1) } } },
    };

    [Fact]
    public void TwoCardsPickedInEitherOrderAreOneWayOfPicking()
    {
        // Two of two plain cards and a Burn discarded: both plain cards (the Burn burns you for 2 as your turn ends), or a plain card and the Burn, picked
        // plain card first or Burn first (nothing burns you). The two orders end the same, so they're one way: two branches, not three, and the same range.
        var outcome = SimEngine.Run(PlainPlainBurn(), DiscardsTwo());
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Equal(1, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
        var burned = outcome.Chance(branch => branch.You.Hp < 50);
        Assert.Equal(0, burned.Low, precision: 9);
        Assert.Equal(1, burned.High, precision: 9);
    }

    [Fact]
    public void TheMergesWalksCountTowardTheWorkCap()
    {
        // The work of merging ways of picking is neither a step nor a copy (decision #902): counted by the branches walked, it stops a search as they do, every
        // share of the rolls kept; under its cap it changes nothing.
        var whole = new SimWork();
        SimEngine.Run(PlainPlainBurn(), SimScript.Of(DiscardsTwo()), whole);
        Assert.Null(whole.CapHit);
        Assert.InRange(whole.Walked, 1, 100);
        var capped = SimEngine.Run(PlainPlainBurn(), SimScript.Of(DiscardsTwo()), new SimWork { WalkCap = whole.Walked - 1 });
        Assert.True(capped.Truncated);
        Assert.Equal("the work cap", capped.CapHit);
        Assert.Equal(1, capped.Branches.Sum(branch => branch.Weight), precision: 9);
        Assert.False(SimEngine.Run(PlainPlainBurn(), SimScript.Of(DiscardsTwo()), new SimWork { WalkCap = whole.Walked }).Truncated);
    }

    [Fact]
    public void AMergedWayStandsForEveryPickItMerged()
    {
        // The play check gives the cards you picked (decision #438): a plain card and the Burn, in one choice. Either order matches them, and both end the
        // same: one branch, no pick left to make.
        var picked = new[] { (IReadOnlyList<SimPickedCard>)new[] { new SimPickedCard(HandId: 0, Profile: "burn"), new SimPickedCard(HandId: 0, Profile: "plain") } };
        var outcome = SimEngine.Run(PlainPlainBurn().WithMadePicks(picked), DiscardsTwo());
        Assert.False(outcome.AnyUnmodelled);
        var branch = Assert.Single(outcome.Branches);
        Assert.Empty(branch.Choices);
        Assert.Equal(0, outcome.TakenMax);
    }

    /// <summary>A branch of <paramref name="hp"/> HP with <paramref name="weight"/> and the picks <paramref name="choices"/>.</summary>
    private static SimState Branch(int hp, double weight, params SimChoice[] choices)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } }, Weight = weight, Choices = choices };
        state.You.Hp = hp;
        return state;
    }

    [Fact]
    public void EveryWayOfAPickEndingTheSameIsNoPick()
    {
        // Three ways of one pick, each ending at 40 HP: one branch with all of the weight, and no pick recorded.
        var merged = SimEngine.MergeEqualPicks(new List<SimState>
        {
            Branch(hp: 40, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 0, Options: 3)),
            Branch(hp: 40, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 1, Options: 3)),
            Branch(hp: 40, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 2, Options: 3)),
        });
        var branch = Assert.Single(merged);
        Assert.Empty(branch.Choices);
        Assert.Equal(1, branch.Weight, precision: 9);
    }

    [Fact]
    public void TwoOfThreeWaysEndingTheSameLeaveAPickOfTwo()
    {
        // Ways 0 and 2 end at 40 HP, way 1 at 30: a pick of two (40 or 30), each half the weight, so the chance of ending under 35 is still 0 to 100%.
        var branches = new List<SimState>
        {
            Branch(hp: 40, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 0, Options: 3)),
            Branch(hp: 30, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 1, Options: 3)),
            Branch(hp: 40, weight: 1.0 / 3, new SimChoice(Point: 5, Option: 2, Options: 3)),
        };
        var merged = SimEngine.MergeEqualPicks(branches);
        Assert.Equal(2, merged.Count);
        Assert.All(merged, branch => Assert.Equal(0.5, branch.Weight, precision: 9));
        Assert.All(merged, branch => Assert.Equal(2, Assert.Single(branch.Choices).Options));
        Assert.Equal(new[] { 0, 1 }, merged.Select(branch => branch.Choices[0].Option).Order());
        var chance = new SimOutcome { Branches = merged }.Chance(branch => branch.You.Hp < 35);
        Assert.Equal(0, chance.Low, precision: 9);
        Assert.Equal(1, chance.High, precision: 9);
    }

    [Fact]
    public void AWayEqualToAnotherOnlyAfterARollStaysApart()
    {
        // Way 0 rolls 40 or 30 HP, way 1 ends at 40: the 40 of way 0 is half of that way, not the whole, so nothing merges. Picking way 0 gives a 50% chance
        // of ending under 35, way 1 none: 0 to 50%, as before.
        var branches = new List<SimState>
        {
            Branch(hp: 40, weight: 0.25, new SimChoice(Point: 5, Option: 0, Options: 2)),
            Branch(hp: 30, weight: 0.25, new SimChoice(Point: 5, Option: 0, Options: 2)),
            Branch(hp: 40, weight: 0.5, new SimChoice(Point: 5, Option: 1, Options: 2)),
        };
        var merged = SimEngine.MergeEqualPicks(branches);
        Assert.Equal(3, merged.Count);
        var chance = new SimOutcome { Branches = merged }.Chance(branch => branch.You.Hp < 35);
        Assert.Equal(0, chance.Low, precision: 9);
        Assert.Equal(0.5, chance.High, precision: 9);
    }

    [Fact]
    public void AWayAfterARollIsntLeftOutForAnEarlierPicksWay()
    {
        // Way 0 of the first pick rolls: one roll ends at 30 HP, the other comes to a second pick whose way 1 ends at 40, the same as the first pick's way 1.
        // A roll comes between the picks, so the second pick's way isn't the earlier way's: nothing merges.
        var branches = new List<SimState>
        {
            Branch(hp: 30, weight: 0.25, new SimChoice(Point: 5, Option: 0, Options: 2)),
            Branch(hp: 20, weight: 0.125, new SimChoice(Point: 5, Option: 0, Options: 2), new SimChoice(Point: 9, Option: 0, Options: 2)),
            Branch(hp: 40, weight: 0.125, new SimChoice(Point: 5, Option: 0, Options: 2), new SimChoice(Point: 9, Option: 1, Options: 2)),
            Branch(hp: 40, weight: 0.5, new SimChoice(Point: 5, Option: 1, Options: 2)),
        };
        Assert.Equal(4, SimEngine.MergeEqualPicks(branches).Count);
    }

    [Fact]
    public void TheCardsAPlayPutBackInAnotherOrderAreTheSameHand()
    {
        // Decision #447: the hand a card play keeps (SimState.PlayHandChanges) is the same hand whatever order its cards were picked in, so ways of picking
        // two cards in either order merge inside the play, not only once it's over (before: the list's order was in the branch key).
        var burnFirst = PlainPlainBurn();
        burnFirst.PlayHandChanges = new[] { new SimDrawGroup(Burn, Count: -1), new SimDrawGroup(Plain, Count: -1) };
        var plainFirst = PlainPlainBurn();
        plainFirst.PlayHandChanges = new[] { new SimDrawGroup(Plain, Count: -1), new SimDrawGroup(Burn, Count: -1) };
        Assert.Equal(burnFirst.Key(), plainFirst.Key());
        // Another hand is another key: two plain cards put back, or none.
        var plainTwice = PlainPlainBurn();
        plainTwice.PlayHandChanges = new[] { new SimDrawGroup(Plain, Count: -1), new SimDrawGroup(Plain, Count: -1) };
        Assert.NotEqual(burnFirst.Key(), plainTwice.Key());
        Assert.NotEqual(burnFirst.Key(), PlainPlainBurn().Key());
        // A card that joined and was put back again is no change.
        var joinedAndBack = PlainPlainBurn();
        joinedAndBack.PlayHandChanges = new[] { new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Plain, Count: -1) };
        Assert.Equal(PlainPlainBurn().Key(), joinedAndBack.Key());
    }

    [Fact]
    public void TwoCardsPickedInEitherOrderMergeBeforeTheRestOfThePlay()
    {
        // A two-card discard, then a hit on a random one of three enemies in the same play: the two orders of a plain card and the Burn merge before the
        // hit, so it splits two ways of picking, not three (fewer copies), and what's shown is what it was.
        var state = PlainPlainBurn();
        state.Enemies.Add(new SimEnemy { Id = 2, Name = "E2", Hp = 50 });
        state.Enemies.Add(new SimEnemy { Id = 3, Name = "E3", Hp = 50 });
        var play = DiscardsTwo();
        play.Body.Add(new FixedHitsAction(SimPlay.Target.Random, TargetId: Who.None, new Dictionary<int, int> { [1] = 5, [2] = 5, [3] = 5 }, Times: 1));
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
        Assert.Equal(6, outcome.Copies); // 8 with the orders apart until the play ended (decision #498: a roll's last target is its branch itself; 8 and 11 before)
    }
}
