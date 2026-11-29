using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A take from your hand with a filter (decision #448), where your hand's cards are read by profile (TakeFromHandAction.PickedFrom): the filter's own test of
/// each card is its profile's (SimDrawCard.TakenBy, the adapter's test of the card through the take's code), so the take knows its cards. Every card it lets
/// through (Second Wind's `c.Type != CardType.Attack`, Optimism's `c is Sadness`, Flak Cannon's statuses in your hand) leaves what your hand follows of it
/// (its Ethereal exhaust, its Burn) and its card event tells it; a pick its test sends one way or the other (The Hermit: a Curse exhausted, any other card
/// discarded) is each way of picking, each card's event its own. A card whose test isn't known (its profile's TakenBy marks it) leaves the take as it was.
/// </summary>
public class FilteredTakeTests
{
    private const string Filter = "Taker#0";
    private static readonly SimDrawCard Attack = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard Skill = new("skill") { Type = SimCardType.Skill, TakenBy = new[] { Filter } };
    private static readonly SimDrawCard Curse = new("curse") { Type = SimCardType.Curse, TakenBy = new[] { Filter } };

    /// <summary>Your hand <paramref name="handCount"/> cards beside the card played, three plain cards to draw, Burning Sticks unused where asked.</summary>
    private static SimState Board(int handCount, bool burningSticks = true, int enemyHit = 0)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = enemyHit > 0 ? new() { enemyHit } : new() } } };
        state.You.Hp = 50;
        state.You.HandCount = 1 + handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        if (burningSticks) state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        return state;
    }

    /// <summary>A Skill whose body is <paramref name="body"/>.</summary>
    private static SimPlay Taking(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "Taker", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Taker", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    /// <summary>Every card of your hand the filter lets through exhausted (Second Wind's loop over your non-Attacks), <paramref name="matching"/> of them.</summary>
    private static TakeFromHandAction EachExhausted(int matching, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Each) { Event = CardEvent.Exhausted, Filter = Filter, Matching = matching, PickedFrom = hand };

    [Fact]
    public void EachCardItLetsThroughIsTold()
    {
        // Second Wind (a Skill) with an Attack and a Skill in hand: the Skill is exhausted, and Burning Sticks copies it (before: `?`, the card not known).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Skill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ATakeOfNoSkillNeverCopies()
    {
        // Optimism's Sadness (a Curse) beside an Attack: the Curse is exhausted, not a Skill, so no copy (before: `?`).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Curse, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void AnEtherealCardItTakesNoLongerExhaustsAsYourTurnEnds()
    {
        // Second Wind with an Attack and an Ethereal Skill in hand, Feel No Pain 3: the Skill is exhausted once, by the play (3 block against the 10). Before:
        // the take was any card, the Ethereal one kept as fading, so it exhausted again as the turn ended (6 block): silently wrong.
        var ethereal = new SimDrawCard("ethereal skill") { Type = SimCardType.Skill, Fading = true, TakenBy = new[] { Filter } };
        var state = Board(handCount: 2, burningSticks: false, enemyHit: 10);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var outcome = SimEngine.Run(state, Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(ethereal, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }

    [Fact]
    public void ABurnItTakesNoLongerBurnsYou()
    {
        // Flak Cannon's statuses leaving your hand (its hand's share, no event of its own) with a Burn and two plain cards there: the Burn is gone, so it doesn't
        // burn you as the turn ends. Before: the take was any card, the Burn kept, 2 lost: silently wrong.
        var burn = new SimDrawCard("burn") { Type = SimCardType.Status, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2), TakenBy = new[] { Filter } };
        var state = Board(handCount: 3, burningSticks: false);
        state.You.TurnEndCards.Add(burn.TurnEnd!);
        var take = new TakeFromHandAction(HandTakeWay.Each) { Filter = Filter, Matching = 1, PickedFrom = new[] { new SimDrawGroup(new SimDrawCard("plain"), Count: 2), new SimDrawGroup(burn, Count: 1) } };
        var outcome = SimEngine.Run(state, Taking(take));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void ACardThatJoinedYourHandIsTakenAsItIs()
    {
        // A play that draws a Skill, then exhausts your non-Attacks, with only an Attack in hand as it starts: the Skill drawn is the one exhausted, copied.
        var state = Board(handCount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Skill, Count: 3) } };
        var outcome = SimEngine.Run(state, Taking(new DrawnCardAction(Count: 1), EachExhausted(matching: 0, new SimDrawGroup(Attack, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ACardWhoseTestIsntKnownLeavesTheTakeAsItWas()
    {
        // The filter's test of a card couldn't be read (its profile marks it): which cards are taken isn't known, so Burning Sticks' test of one is unknown.
        var unread = new SimDrawCard("unread") { Type = SimCardType.Skill, TakenBy = new[] { Filter, SimDrawCard.TestUnread(Filter) } };
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(EachExhausted(matching: 1, new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(unread, Count: 1))));
        Assert.Contains(ReadModel.TakenTypeUnread, outcome.UnmodelledReasons);
    }

    /// <summary>The Hermit's pick: a Curse exhausted, any other card discarded.</summary>
    private static TakeFromHandAction HermitPick(int matching, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Pick) { Event = CardEvent.Exhausted, EventIfNot = CardEvent.Discarded, Most = 1, Filter = Filter, Matching = matching, PickedFrom = hand };

    private static int DiscardedOf(SimState branch, string key) => branch.You.Draw!.Discard.Where(group => group.Card.Key == key).Sum(group => group.Count);

    [Fact]
    public void APickItsTestSendsEitherWayIsEachWayOfPicking()
    {
        // The Hermit with a Curse and a Skill in hand (its filter lets only the Curse through): two ways of picking, the Curse exhausted or the Skill discarded
        // into your discard pile as it is. Before: one branch where neither happened (the pick a card, either way).
        var notCurse = new SimDrawCard("not curse") { Type = SimCardType.Skill };
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(HermitPick(matching: 1, new SimDrawGroup(Curse, Count: 1), new SimDrawGroup(notCurse, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "not curse") == 1);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "not curse") == 0 && DiscardedOf(branch, "curse") == 0);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void APickOfOnlyCursesExhaustsACurse()
    {
        // The Hermit with two Curses in hand: one is exhausted, a Curse, not copied (before: `?`, the card exhausted not known).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(HermitPick(matching: 2, new SimDrawGroup(Curse, Count: 2))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void APickWithAFilterIsAmongTheCardsItLetsThrough()
    {
        // A pick of a Skill of your hand to exhaust (a pick's test of the card, with no other way), an Attack and an Ethereal Skill in hand: it takes the
        // Skill, which no longer exhausts as your turn ends (Feel No Pain 3 once: 7 of the 10).
        var ethereal = new SimDrawCard("ethereal skill") { Type = SimCardType.Skill, Fading = true, TakenBy = new[] { Filter } };
        var state = Board(handCount: 2, burningSticks: false, enemyHit: 10);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var take = new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, Filter = Filter, Matching = 1,
            PickedFrom = new[] { new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(ethereal, Count: 1) } };
        var outcome = SimEngine.Run(state, Taking(take));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(7, outcome.TakenMin);
        Assert.Equal(7, outcome.TakenMax);
    }
}
