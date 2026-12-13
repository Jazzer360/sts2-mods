using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards a play makes into your discard or draw pile (decision #814: CardPileCmd.AddGeneratedCardToCombat with a pile other than the hand, at its position:
/// Anger's copy of itself into your discard pile, Overclock's Burn, Dirge's Souls at random spots in your draw pile) are in that pile from then, so a draw
/// later in the same play that shuffles, or that reaches them, finds them: as their profile where it's known, else as a card of unknown kind there.
/// </summary>
public class MadeIntoPileTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard AngerCopy = new("anger") { Type = SimCardType.Attack };
    private static readonly SimDrawCard Burn = new("burn") { Status = true };

    private static SimState OneCardInTheDrawPile()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 1) } };
        state.You.MadeCards = new Dictionary<string, SimDrawCard> { ["Burn"] = Burn };
        return state;
    }

    /// <summary>A card played from your hand doing <paramref name="body"/>, exhausting itself (none of its own in your discard pile).</summary>
    private static SimPlay Plays(params SimAction[] body)
    {
        var play = new SimPlay
        {
            Name = "Anger", HandCard = 4, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Anger", SimCardType.Attack) { ExhaustsSelf = true }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        play.Body.AddRange(body);
        return play;
    }

    private static CardEventAction Made(SimMadeInto into, string? card = null, SimDrawCard? pileCard = null, int count = 1) =>
        new(CardEvent.Generated, count) { Indirect = true, IntoPile = into, MadeCard = card, PileCard = pileCard };

    [Fact]
    public void ACopyMadeIntoYourDiscardPileIsThereAsItself()
    {
        var branch = Assert.Single(ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.Discard, pileCard: AngerCopy))));
        Assert.Equal(1, branch.You.Draw!.Discard.Single(group => group.Card == AngerCopy).Count);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ADrawThatShufflesFindsTheCopyMadeIntoYourDiscardPile()
    {
        // Two draws from a draw pile of one: the second shuffles your discard pile in, whose one card is the copy made. Not followed there, it found
        // an empty discard pile and drew one card.
        var branch = Assert.Single(ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.Discard, pileCard: AngerCopy), new CardEventAction(CardEvent.Drawn, Count: 2))));
        Assert.Equal(6, branch.You.HandCount);
        Assert.Equal(0, branch.You.Draw!.DiscardCount);
        Assert.Equal(0, branch.You.Draw!.Count);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ACardOfANamedClassGoesToYourDiscardPileAsItsProfile()
    {
        var branch = Assert.Single(ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.Discard, card: "Burn", count: 2))));
        Assert.Equal(2, branch.You.Draw!.Discard.Single(group => group.Card == Burn).Count);
    }

    [Fact]
    public void DrawingACardOfAKindNotKnownMadeIntoYourDiscardPileIsUnknown()
    {
        // A card rolled from a pool (its class not known) is in your discard pile: the shuffle draws it, unknown.
        var leaves = ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.Discard), new CardEventAction(CardEvent.Drawn, Count: 2)));
        Assert.All(leaves, branch => Assert.NotNull(branch.Unmodelled));
    }

    [Fact]
    public void ACardMadeOnTopOfYourDrawPileIsTheNextCardDrawn()
    {
        var branch = Assert.Single(ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.DrawTop, card: "Burn"), new CardEventAction(CardEvent.Drawn, Count: 1))));
        Assert.Equal(1, branch.You.Draw!.Rest.Single(group => group.Card == Plain).Count);
        Assert.Empty(branch.You.Draw!.Top);
    }

    [Fact]
    public void ACardMadeAtARandomSpotInYourDrawPileGrowsItAndADrawMayFindIt()
    {
        // Into a draw pile of one card not on top: one more card in it, then a draw of two takes both, so every branch's draw pile is empty after.
        var made = ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.DrawAtRandom, card: "Burn")));
        Assert.All(made, branch => Assert.Equal(2, branch.You.Draw!.Count));
        var drawn = ThePlay.Leaves(OneCardInTheDrawPile(), Plays(Made(SimMadeInto.DrawAtRandom, card: "Burn"), new CardEventAction(CardEvent.Drawn, Count: 2)));
        Assert.All(drawn, branch => Assert.Equal(6, branch.You.HandCount));
        Assert.All(drawn, branch => Assert.Equal(0, branch.You.Draw!.Count));
    }

    [Fact]
    public void ACardMadeAtARandomSpotAmongTheKnownTopCardsIsABranchForEachSpot()
    {
        // A known top card and one in the rest: the card made goes above it, below it among the rest (2 of 3 spots), each with its chance.
        var state = OneCardInTheDrawPile();
        state.You.Draw = new SimDrawPile { Top = { Plain }, Rest = { new SimDrawGroup(Plain, Count: 1) } };
        var leaves = ThePlay.Leaves(state, Plays(Made(SimMadeInto.DrawAtRandom, card: "Burn")));
        Assert.Equal(2, leaves.Count);
        Assert.Contains(leaves, branch => branch.You.Draw!.Top.FirstOrDefault() == Burn && branch.Weight == state.Weight / 3);
        Assert.Contains(leaves, branch => branch.You.Draw!.Rest.Any(group => group.Card == Burn) && branch.Weight == state.Weight * 2 / 3);
    }

    [Fact]
    public void ACardMadeIntoATeammatesPilesFollowedByCountGrowsThatCount()
    {
        // Outrage's copy for a teammate whose piles are followed by count alone (decision #730).
        var state = OneCardInTheDrawPile();
        state.Teammates.Add(new SimPlayer { Hp = 40, DrawPileCount = 3, DiscardPileCount = 2 });
        var branch = Assert.Single(ThePlay.Leaves(state, Plays(new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, IntoPile = SimMadeInto.Discard, IntoPileOf = Who.Teammate(teammateIndex: 0) })));
        Assert.Equal(3, branch.Teammates[0].DiscardPileCount);
        Assert.Equal(3, branch.Teammates[0].DrawPileCount);
        Assert.Equal(0, branch.You.Draw!.DiscardCount);
    }
}
