using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card discarded from your hand (CardCmd.Discard, CardCmd.DiscardAndDraw: Survivor's pick, Calculated Gamble's whole hand) goes to your discard pile
/// (decision #442), so a draw later in the play that shuffles your discard pile in finds it there: the card itself where its profile is followed (your
/// pick's way, decision #441), else a card of unknown kind (drawn, the branch is unknown). A Sly card discarded is put there by its own play from the
/// pile (SimEngine.PlayFromPile's result move), not twice.
/// </summary>
public class HandDiscardPileTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    private static SimState Board(int handCount)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3) } };
        return state;
    }

    private static int DiscardedOf(SimState branch, string key) => branch.You.Draw!.Discard.Where(group => group.Card.Key == key).Sum(group => group.Count);

    [Fact]
    public void ACardYouPickToDiscardJoinsYourDiscardPile()
    {
        // Survivor with a plain card and a Burn in your hand: the card discarded is in your discard pile in its own way of picking (before: neither was).
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var play = new SimPlay
        {
            Name = "Survivor", HandCard = 7, HandDelta = -1,
            Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Discarded, Most = 1, PickedFrom = new[] { new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1) } } },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "plain") == 1 && DiscardedOf(branch, "burn") == 0);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "burn") == 1 && DiscardedOf(branch, "plain") == 0);
    }

    [Fact]
    public void YourWholeHandDiscardedJoinsYourDiscardPileAsCardsNotRead()
    {
        // Calculated Gamble's discard of your hand: its two other cards are in your discard pile, of a kind not read here, beside the card played (its own
        // profile not given here, so not read either).
        var state = Board(handCount: 1 + 2);
        var play = new SimPlay
        {
            Name = "Calculated Gamble", HandCard = 7, HandDelta = -1,
            Body = { new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Discarded } },
        };
        var branch = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Equal(1 + 2, branch.You.Draw!.Discard.Where(group => group.Card.Unread != null).Sum(group => group.Count));
    }
}
