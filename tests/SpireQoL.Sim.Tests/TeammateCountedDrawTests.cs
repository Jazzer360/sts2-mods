using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A teammate's draws from their piles' counts (decision #730: SimPlayer.DrawPileCount, SimEngine.DrawCounted), as CardPileCmd.Draw draws for them: their
/// draw pile isn't followed card by card, but its count and their discard pile's are on screen, so a draw is bounded by their hand's room and their piles as
/// the simulation stands, shuffles their discard pile in as their draw pile runs out, and joins their hand. Huddle Up replayed was the board's count on each
/// play (TRACKER "Replay: a teammate's draws (Huddle Up)").
/// </summary>
public class TeammateCountedDrawTests
{
    private static readonly int Mate = Who.Teammate(teammateIndex: 0);

    /// <summary>One enemy at 100 HP; a teammate with Speedster 2 (each card they draw hits every enemy for 2) and the hand and piles given.</summary>
    private static SimState State(int hand, int drawPile, int discardPile)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100) } };
        var mate = new SimPlayer { Hp = 50, HandCount = hand, DrawPileCount = drawPile, DiscardPileCount = discardPile };
        mate.Powers = mate.Powers.With(PowerId.Speedster, amount: 2);
        state.Teammates.Add(mate);
        return state;
    }

    /// <summary>Huddle Up's draws for the teammate (each player of your side draws 2: the adapter's CardEventAction for them), played so many times.</summary>
    private static SimScript HuddleUp(int plays) =>
        Play(Card(CardId.HuddleUp.Name, SimCardType.Skill), target: Who.None, plays, new CardEventAction(CardEvent.Drawn, Count: 2) { Player = Mate, Indirect = true });

    [Fact]
    public void HuddleUpReplayedDrawsOnlyWhatTheTeammatesHandHasRoomForAfterItsFirstPlay()
    {
        // Hand of 9: the first play draws one (to 10), the second none. It was the board's room on both plays: two draws, Speedster twice.
        var after = Assert.Single(After(State(hand: 9, drawPile: 5, discardPile: 0), HuddleUp(plays: 2)));
        Assert.Equal(10, after.Teammates[0].HandCount);
        Assert.Equal(4, after.Teammates[0].DrawPileCount);
        Assert.Equal(100 - 2, after.Enemy(id: 0)!.Hp);
        Assert.Equal(1, after.Fired[$"SpeedsterPower@{Mate}"]);
    }

    [Fact]
    public void ATeammatesDrawPileRunningOutShufflesTheirDiscardPileInBetweenDraws()
    {
        // One card in their draw pile, three in their discard pile: the first draw empties it, the second shuffles the three in and takes one of them.
        var after = Assert.Single(After(State(hand: 2, drawPile: 1, discardPile: 3), HuddleUp(plays: 1)));
        Assert.Equal(4, after.Teammates[0].HandCount);
        Assert.Equal(2, after.Teammates[0].DrawPileCount);
        Assert.Equal(0, after.Teammates[0].DiscardPileCount);
        Assert.Equal(100 - 2 * 2, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ATeammateWithEmptyPilesDrawsNothing()
    {
        var after = Assert.Single(After(State(hand: 2, drawPile: 0, discardPile: 0), HuddleUp(plays: 1)));
        Assert.Equal(2, after.Teammates[0].HandCount);
        Assert.Equal(100, after.Enemy(id: 0)!.Hp);
        Assert.False(after.Fired.Has($"SpeedsterPower@{Mate}"));
    }

    [Fact]
    public void ATeammatesPilesNotReadLeaveTheirDrawsCountedAlone()
    {
        // No counts read (a pile the adapter couldn't read): their draws are counted as before, neither bounded nor joining their hand.
        var state = State(hand: 9, drawPile: 0, discardPile: 0);
        state.Teammates[0].DrawPileCount = state.Teammates[0].DiscardPileCount = null;
        var after = Assert.Single(After(state, HuddleUp(plays: 2)));
        Assert.Equal(9, after.Teammates[0].HandCount);
        Assert.Equal(4, after.Fired[$"SpeedsterPower@{Mate}"]);
    }

    [Fact]
    public void ACardATeammateDrawsLeavesTheirStampedesPickUnknown()
    {
        // With their hand (the checks' state): a Defend alone, so their Stampede plays nothing. A card they draw isn't read, so their pick is unknown after it.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100) } };
        state.Teammates.Add(new SimPlayer { Hp = 50, HandCount = 1, DrawPileCount = 3, DiscardPileCount = 0, Stampede = 1, AutoHand = new() { new SimHandCard { Id = 21, Name = "Defend", Cost = 1 } } });
        Assert.False(SimEngine.Run(state).AnyUnmodelled);
        var play = new SimPlay
        {
            Name = CardId.HuddleUp.Name, HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard(CardId.HuddleUp.Name, SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new CardEventAction(CardEvent.Drawn, Count: 2) { Player = Mate, Indirect = true } },
        };
        Assert.Equal(new[] { SimEngine.TeammatesPickUnknown }, SimEngine.Run(state, play).UnmodelledReasons);
    }

    [Fact]
    public void ATeammatesHandFlushedAsTheTurnEndsJoinsTheirDiscardPile()
    {
        // Their three cards go to their discard pile as the turn ends (decision #707), which a draw of theirs after it would shuffle in.
        var state = State(hand: 3, drawPile: 0, discardPile: 1);
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(4, branch.Teammates[0].DiscardPileCount));
    }
}
