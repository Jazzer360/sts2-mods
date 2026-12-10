using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards a play makes into a full hand go to your discard pile (CardPileCmd.Add's full-hand add, decision #727): each make's own card as its profile
/// (CardEventAction.MadeCard: Brighten Up's Sadness, then its Joy, each a make of its own), and a card whose class isn't known (a roll from a pool) as a card
/// of unknown kind there, so a shuffle that draws it later is unknown rather than one card short.
/// </summary>
public class MadeIntoFullHandTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Sadness = new("sadness") { Status = true };
    private static readonly SimDrawCard Joy = new("joy") { Type = SimCardType.Skill };

    private static SimState FullHand()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 10;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 1) } };
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Sadness"] = Sadness, ["Joy"] = Joy };
        return state;
    }

    /// <summary>A card played from your hand doing <paramref name="body"/>, exhausting itself as Brighten Up does (none of its own in your discard pile).</summary>
    private static SimPlay Plays(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "BrightenUp", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("BrightenUp", SimCardType.Skill) { ExhaustsSelf = true }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    private static CardEventAction Made(int count, string? card) =>
        new(CardEvent.Generated, count) { Indirect = true, JoinsHand = true, MadeCard = card };

    [Fact]
    public void EachKindAPlayMakesGoesToYourDiscardPileAsItself()
    {
        // Three Sadness and two Joy made from a hand of ten (the card played out of it): one Sadness fills it, the rest go to your discard pile, each
        // as its own card.
        var branch = Assert.Single(ThePlay.Leaves(FullHand(), Plays(Made(count: 3, card: "Sadness"), Made(count: 2, card: "Joy"))));
        Assert.Equal(10, branch.You.HandCount);
        Assert.Equal(2, branch.You.Draw!.Discard.Single(group => group.Card == Sadness).Count);
        Assert.Equal(2, branch.You.Draw!.Discard.Single(group => group.Card == Joy).Count);
    }

    [Fact]
    public void ACardOfAKindNotKnownGoesToYourDiscardPileAsACardNotKnown()
    {
        // A second card rolled from a pool (its class not known) made into a hand the first filled still goes to your discard pile: the pile holds it.
        var branch = Assert.Single(ThePlay.Leaves(FullHand(), Plays(Made(count: 2, card: null))));
        Assert.Equal(1, branch.You.Draw!.DiscardCount);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void DrawingACardOfAKindNotKnownAfterAShuffleIsUnknown()
    {
        // It makes two cards, the second into a full hand, then two cards leave your hand and it draws two: the first is the draw pile's one card, the second
        // shuffles your discard pile in, whose one card is the one made, whose kind isn't known.
        var leaves = ThePlay.Leaves(FullHand(), Plays(Made(count: 2, card: null), new LeaveHandAction(Count: 2), new CardEventAction(CardEvent.Drawn, Count: 2)));
        Assert.All(leaves, branch => Assert.NotNull(branch.Unmodelled));
    }
}
