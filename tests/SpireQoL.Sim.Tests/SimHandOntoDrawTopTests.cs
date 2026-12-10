using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards you pick from your hand put on top of your draw pile (TakeFromHandAction.OntoDrawTop; decompile v0.114.0: Glimmer's, Thinking Ahead's and
/// Photon Cut's CardSelectCmd.FromHand, then CardPileCmd.Add to PileType.Draw at CardPilePosition.Top). They leave your hand and join the draw pile's
/// top, so a draw later in the same simulation (a replay of the card, a draw a listener makes) draws them, not a shuffle. Which card is your later
/// decision (decisions #415, #437, #440): each way of picking, every card the simulation follows there and a plain one where your hand holds one.
/// </summary>
public class SimHandOntoDrawTopTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    private static SimState You(int hand, int drawPile, int discardPile)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = hand;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile
        {
            Rest = drawPile > 0 ? new List<SimDrawGroup> { new(Plain, drawPile) } : new List<SimDrawGroup>(),
            Discard = discardPile > 0 ? new List<SimDrawGroup> { new(Plain, discardPile) } : new List<SimDrawGroup>(),
        };
        return state;
    }

    /// <summary>A card that puts a card from your hand on top of your draw pile, then draws (as a listener's draw after it, or a later play's, would).</summary>
    private static SimPlay PutBackThenDraw(int drawsAfter, IReadOnlyList<SimDrawGroup> hand) => new()
    {
        Name = "PutBack", HandCard = 7, HandDelta = -1,
        Body = { new TakeFromHandAction(HandTakeWay.Pick) { OntoDrawTop = hand }, new CardEventAction(CardEvent.Drawn, drawsAfter) },
    };

    [Fact]
    public void TheDrawAfterThePickDrawsThePickedCardWithoutAShuffle()
    {
        // An empty draw pile, three cards in the discard pile, two in your hand besides the card played: the card put back is drawn, nothing shuffles
        // (the discard pile keeps its three, and the card played joins them).
        var played = ThePlay.Leaves(You(hand: 3, drawPile: 0, discardPile: 3), PutBackThenDraw(drawsAfter: 1, hand: new[] { new SimDrawGroup(Plain, Count: 2) }));
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.You.Draw!.Count);
        Assert.Equal(3 + 1, branch.You.Draw.DiscardCount);
        Assert.Equal(2, branch.You.HandCount);
    }

    [Fact]
    public void WithoutADrawThePickedCardStaysOnTop()
    {
        // A Burn and a plain card in your hand: either is yours to put back (decision #440), each on top in its own branch.
        var state = You(hand: 3, drawPile: 2, discardPile: 0);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var outcome = SimEngine.Run(state, PutBackThenDraw(drawsAfter: 0, hand: new[] { new SimDrawGroup(Burn, Count: 1), new SimDrawGroup(Plain, Count: 1) }));
        Assert.Equal(new[] { "burn", "plain" }, outcome.Branches.Select(branch => Assert.Single(branch.You.Draw!.Top).Key).Order());
        Assert.All(outcome.Branches, branch => Assert.Equal(3, branch.You.Draw!.Count));
        // The card left in your hand leaves it as the turn ends: the Burn to the play pile as it acts, the plain card flushed into the discard pile (decision
        // #707). Both join the discard pile (the Burn once it has acted), with the card played.
        Assert.Equal(new[] { (Top: "burn", Hand: 0, Discarded: 2), (Top: "plain", Hand: 0, Discarded: 2) },
            outcome.Branches.Select(branch => (Top: branch.You.Draw!.Top[0].Key, Hand: branch.You.HandCount, Discarded: branch.You.Draw.DiscardCount)).Order());
    }

    [Fact]
    public void AReplayedPutBackDrawsTheCardItsFirstPlayPutBack()
    {
        // Thinking Ahead played twice with two cards in your draw pile and none in your discard pile: the first play draws both and puts one back;
        // the second draws that one, then finds both piles empty, and puts one back.
        var thinkingAhead = new SimPlay
        {
            Name = "ThinkingAhead", HandCard = 7, HandDelta = -1, Plays = 2,
            Body = { new CardEventAction(CardEvent.Drawn, Count: 2), new TakeFromHandAction(HandTakeWay.Pick) { OntoDrawTop = new[] { new SimDrawGroup(Plain, Count: 1) } } },
        };
        var branch = Assert.Single(ThePlay.Leaves(You(hand: 2, drawPile: 2, discardPile: 0), thinkingAhead));
        Assert.Equal(3, branch.You.Drawn);
        Assert.Equal(1, branch.You.Draw!.Count);
        Assert.Equal(2, branch.You.HandCount);
    }

    [Fact]
    public void AmongCardsTheSimulationFollowsThePickIsYoursABranchPerCard()
    {
        // Your hand held only cards the simulation follows, of two kinds: which goes on top is yours, each followed (decision #437), drawn or not.
        var ethereal = new SimDrawCard("ethereal") { Fading = true };
        var hand = new[] { new SimDrawGroup(Burn, Count: 1), new SimDrawGroup(ethereal, Count: 1) };
        SimState Board()
        {
            var state = You(hand: 3, drawPile: 0, discardPile: 2);
            state.You.TurnEndCards.Add(Burn.TurnEnd!);
            state.You.Fading = 1;
            return state;
        }
        Assert.All(SimEngine.Run(Board(), PutBackThenDraw(drawsAfter: 1, hand)).Branches, branch => Assert.Null(branch.Unmodelled));
        var kept = SimEngine.Run(Board(), PutBackThenDraw(drawsAfter: 0, hand)).Branches;
        Assert.Equal(2, kept.Count);
        Assert.All(kept, branch => Assert.Equal(1, branch.You.Draw!.Count));
        // A card the hand's lists don't hold (a profile acting as the turn ends with no such card followed there): unknown.
        Assert.All(SimEngine.Run(You(hand: 3, drawPile: 0, discardPile: 2), PutBackThenDraw(drawsAfter: 0, hand)).Branches, branch => Assert.NotNull(branch.Unmodelled));
    }

    [Fact]
    public void WithNoPileReadOnlyTheHandsCountMoves()
    {
        var state = You(hand: 3, drawPile: 0, discardPile: 0);
        state.You.Draw = null;
        var branch = Assert.Single(ThePlay.Leaves(state, PutBackThenDraw(drawsAfter: 0, hand: new[] { new SimDrawGroup(Plain, Count: 2) })));
        Assert.Equal(1, branch.You.HandCount);
    }
}
