using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// One rule for every pick of yours inside a play (decision #440, after decisions #167 and #437): each card the simulation follows that the pick could take is
/// a way of picking, and so is one card it doesn't follow (a plain card) where the pile or hand holds one. A plain card isn't taken for you where a followed
/// card could be picked instead; I Am Invincible is no exception but one followed card among others. A pick from your hand onto your draw pile's top counts
/// the cards an earlier play of the same card play put back (a replay: Burst, Echo Form) and the cards an auto-play inside the play drew.
/// </summary>
public class PickWaysTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
    private static readonly SimDrawCard Ethereal = new("ethereal") { Fading = true };

    /// <summary>A board with <paramref name="handCount"/> cards in your hand, the card played among them.</summary>
    private static SimState Board(int handCount)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = handCount;
        return state;
    }

    /// <summary>Cards from your hand onto your draw pile's top (Thinking Ahead's body), played <paramref name="plays"/> times (a replay one play more).</summary>
    private static SimPlay PutBack(int putBack, int plays, params SimDrawGroup[] hand) => new()
    {
        Name = "ThinkingAhead", HandCard = 7, HandDelta = -1 - putBack * plays, Plays = plays,
        Card = new SimCardPlay(new SimCard("ThinkingAhead", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: plays, AutoPlay: false),
        Body = { new TakeFromHandAction(HandTakeWay.Pick) { Most = putBack, OntoDrawTop = hand } },
    };

    [Fact]
    public void APickOntoTheTopFromYourHandIsAPlainCardOrTheFollowedOne()
    {
        // A plain card and a Burn in your hand, one goes back on top: the plain card back, the Burn burns you for 2 as your turn ends; the Burn back, it
        // doesn't. Both are yours to pick (before: the plain card was taken for you, 2 certainly).
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3) } };
        var outcome = SimEngine.Run(state, PutBack(putBack: 1, plays: 1, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void APickFromYourDiscardPileOntoTheTopIsAPlainCardOrTheFollowedOne()
    {
        // Wah Ki over a plain card and a Burn, then a draw: the card picked is the card drawn. The plain card drawn, nothing burns you; the Burn drawn, it
        // burns you for 2 (before: the plain card, certainly).
        var state = Board(handCount: 5);
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1) } };
        var play = new SimPlay
        {
            Name = "WahKi", HandCard = 7, HandDelta = -1 + 1, Draws = 1,
            Body = { new PickDiscardOntoDrawTopAction(), new CardEventAction(CardEvent.Drawn, Count: 1) },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void APickFromAPileIntoYourHandIsAPlainCardOrTheFollowedOne()
    {
        // Wish over plain cards and a Burn: a plain card taken, nothing burns you; the Burn taken, it burns you for 2 (before: a plain card, certainly).
        var state = Board(handCount: 5);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3), new SimDrawGroup(Burn, Count: 1) } };
        var play = new SimPlay
        {
            Name = "Wish", HandCard = 7, HandDelta = -1 + 1,
            Body = { new TakeToHandAction(Count: 1, new Dictionary<string, int> { ["plain"] = 3, ["burn"] = 1 }) },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void AReplaysSecondPickIsntOfferedTheCardTheFirstPutBack()
    {
        // Thinking Ahead played twice (Burst) with a Burn and an Ethereal card in your hand: the first play puts one back, the second the other. Both go,
        // so nothing burns you and both are on top (before: the second pick was offered the card the first had put back, and its leaving was unknown).
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Fading = 1;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3) } };
        var outcome = SimEngine.Run(state, PutBack(putBack: 1, plays: 2, new SimDrawGroup(Burn, Count: 1), new SimDrawGroup(Ethereal, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMax);
        Assert.All(outcome.Branches, branch => Assert.Equal(new[] { "burn", "ethereal" }, branch.You.Draw!.Top.Take(2).Select(card => card.Key).Order()));
    }

    [Fact]
    public void ACardDrawnBeforeAnAutoPlayInsideThePlayIsStillAWayOfPicking()
    {
        // The play draws an Ethereal card, then plays the top card of your draw pile (a Defend of 1 block: a card play inside it), then puts one card of your hand
        // back on top: the Burn or the Ethereal card. The card play inside it doesn't make the play forget what it drew (before: unknown).
        var defend = new SimPlay
        {
            Name = "DefendIronclad", AutoPlay = true, HandDelta = 0, TargetId = Who.None,
            Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new GainBlockAction(Times: 1, Base: 1, SimProps.Move) },
        };
        var state = Board(handCount: 1 + 1);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Draw = new SimDrawPile
        {
            Top = { Ethereal, new SimDrawCard("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { defend } } } },
            Rest = { new SimDrawGroup(Plain, Count: 3) },
        };
        var play = new SimPlay
        {
            Name = "Glimmer", HandCard = 7, HandDelta = -1 + 1 - 1, Draws = 1,
            Body =
            {
                new CardEventAction(CardEvent.Drawn, Count: 1), new AutoPlayFromDrawAction(1),
                new TakeFromHandAction(HandTakeWay.Pick) { Most = 1, OntoDrawTop = new[] { new SimDrawGroup(Burn, Count: 1) } },
            },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2 - 1, outcome.TakenMax); // the Defend's 1 block takes 1 of the Burn's 2
    }
}
