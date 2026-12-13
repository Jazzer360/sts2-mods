using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A read of your hand's size while it may hold cards that aren't there (decision #408: a card offered you may skip taking, SimPlayer.MaybeSkipped;
/// decision #707: a card the turn's end flush may have taken, SimPlayer.MaybeFlushed): unknown only where those cards can be in the hand (never more than
/// the hand holds besides the cards being played) and the read's answer turns on them, with the reason of what may have taken them.
/// </summary>
public class HandUnsureTests
{
    /// <summary>Your hand of <paramref name="cards"/>, <paramref name="playing"/> of them being played, and the cards that may not be there.</summary>
    private static SimState Hand(int cards, int playing = 0, int skipped = 0, int flushed = 0)
    {
        var state = new SimState();
        state.You.HandCount = cards;
        state.You.PlayingFromHand = playing;
        state.You.MaybeSkipped = skipped;
        state.You.MaybeFlushed = flushed;
        return state;
    }

    private static string? ReadSize(SimState state)
    {
        SimEngine.ReadsHandSize(state, state.You);
        return state.Unmodelled;
    }

    [Fact]
    public void ACardYouMaySkipCantBeTheCardBeingPlayed()
    {
        // The hand's one card is being played: no card you may have skipped is in it, so its size is known.
        Assert.Null(ReadSize(Hand(cards: 1, playing: 1, skipped: 1)));
        // One more card beside it: that one may be the card you may have skipped.
        Assert.Equal(SimEngine.SkippedPickUnknown, ReadSize(Hand(cards: 2, playing: 1, skipped: 1)));
    }

    [Fact]
    public void TheReasonIsTheFlushsWhereItMayHaveTakenCards()
    {
        Assert.Equal(SimEngine.RetainedUnknown, ReadSize(Hand(cards: 2, flushed: 1)));
        Assert.Equal(SimEngine.SkippedPickUnknown, ReadSize(Hand(cards: 2, skipped: 1)));
        // Both: the flush's, and the two add up (one of each is a card that may not be there).
        Assert.Equal(SimEngine.RetainedUnknown, ReadSize(Hand(cards: 3, skipped: 1, flushed: 1)));
        Assert.Null(ReadSize(Hand(cards: 3)));
    }

    [Fact]
    public void RoomIsUnknownOnlyWhereItFallsShort()
    {
        // Nine cards, one you may have skipped: room for one. Wanting one, it's there either way; wanting two, skipping it would have left room for both.
        var one = Hand(cards: 9, skipped: 1);
        Assert.Equal(1, SimEngine.RoomFor(one, one.You, wanted: 1));
        Assert.Null(one.Unmodelled);
        var two = Hand(cards: 9, skipped: 1);
        Assert.Equal(1, SimEngine.RoomFor(two, two.You, wanted: 2));
        Assert.Equal(SimEngine.SkippedPickUnknown, two.Unmodelled);
        // A full hand with no card that may not be there: short, and known.
        var full = Hand(cards: 10);
        Assert.Equal(0, SimEngine.RoomFor(full, full.You, wanted: 1));
        Assert.Null(full.Unmodelled);
    }

    [Theory]
    // A take of two out of three: one you may have skipped leaves two, the take the same.
    [InlineData(3, 2, false, false)]
    // Two out of two: without it the take takes one.
    [InlineData(2, 2, false, true)]
    // Every card: one fewer without it.
    [InlineData(3, 1, true, true)]
    // An empty pool takes nothing either way.
    [InlineData(0, 1, true, false)]
    public void ATakeFromTheHandIsUnknownOnlyWhereThePoolWithoutTheCardFallsShort(int pool, int most, bool every, bool unknown)
    {
        var state = Hand(cards: 3, skipped: 1);
        SimEngine.TakeReadsHandSize(state, state.You, pool, most, every);
        Assert.Equal(unknown ? SimEngine.SkippedPickUnknown : null, state.Unmodelled);
    }
}
