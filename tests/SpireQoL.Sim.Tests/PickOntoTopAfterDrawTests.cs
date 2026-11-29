using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A pick from your hand onto your draw pile's top after the play drew (decision #439: Glimmer, Thinking Ahead and Photon Cut all draw first): the cards
/// the play drew are among the cards it could take (SimState.PlayHandChanges), each followed as a way of picking (decision #437) where the cards differ in
/// what's followed; and a pick of more than one card takes each in turn, the cards picked left out of the next pick's options.
/// </summary>
public class PickOntoTopAfterDrawTests
{
    private static SimEnemy Foe() => new() { Id = 1, Name = "E1", Hp = 50, Hits = new() { 5 } };

    /// <summary>A card that draws, then puts cards from your hand on top of your draw pile (Glimmer's, Photon Cut's, Thinking Ahead's body).</summary>
    private static SimPlay DrawThenPutBack(int draws, int putBack, params SimDrawGroup[] hand) => new()
    {
        Name = "Glimmer", HandCard = 7, HandDelta = -1 + draws - putBack, Draws = draws,
        Body = { new CardEventAction(CardEvent.Drawn, draws), new TakeFromHandAction(HandTakeWay.Pick) { Most = putBack, OntoDrawTop = hand } },
    };

    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
    private static readonly SimDrawCard Ethereal = new("ethereal") { Fading = true };

    [Fact]
    public void ACardTheDrawGaveIsAWayOfPicking()
    {
        // A Burn in your hand, an Ethereal card drawn: either goes back on top. The Burn back, nothing burns you; the Ethereal card back, the Burn burns
        // you for 2. Each a way of picking (unknown before: the drawn card's profile wasn't among the pick's).
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 2;
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Ethereal, Count: 3) } };
        var outcome = SimEngine.Run(state, DrawThenPutBack(draws: 1, putBack: 1, new SimDrawGroup(Burn, Count: 1)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void IAmInvincibleDrawnIsAWayOfPickingBesideAPlainCard()
    {
        // A plain card in your hand, I Am Invincible drawn: the plain card back changes nothing (the enemy's 5 lands); I Am Invincible back plays itself
        // from the top as your turn ends, 10 block.
        var invincible = new SimDrawCard("invincible") { InvincibleBlock = 10 };
        var state = new SimState { Enemies = { Foe() } };
        state.You.Hp = 50;
        state.You.HandCount = 2;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(invincible, Count: 2) } };
        var outcome = SimEngine.Run(state, DrawThenPutBack(draws: 1, putBack: 1, new SimDrawGroup(new SimDrawCard("plain"), Count: 1)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(5, outcome.TakenMax);
    }

    [Fact]
    public void MoreThanOneCardBackIsEachInTurn()
    {
        // Two cards back from a hand of a Burn and an Ethereal card: both go, so nothing burns you, and both are on top (the last one put there first).
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 3;
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Fading = 1;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        var outcome = SimEngine.Run(state, DrawThenPutBack(draws: 0, putBack: 2, new SimDrawGroup(Burn, Count: 1), new SimDrawGroup(Ethereal, Count: 1)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMax);
        Assert.All(outcome.Branches, branch => Assert.Equal(new[] { "burn", "ethereal" }, branch.You.Draw!.Top.Take(2).Select(card => card.Key).Order()));
    }
}
