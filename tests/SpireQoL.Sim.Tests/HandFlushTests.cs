using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The hand's flush as the players' turn ends (decision #707; decompile: CombatManager.EndPlayerTurnPhaseTwoInternal runs FlushPlayerHand for each player
/// before Hook.AfterSideTurnEnd): every listener's ShouldFlush asked (Runic Pyramid's, Well-Laid Plans', Retain Hand's no for their owner's hand, read from
/// their code); else every card without Retain goes to the discard pile, which the simulation keeps as cards not read there. The cards a card acting in hand
/// leaves (ResolveTurnEndCardEffects: CardPileCmd.Add to the discard pile once it has acted, unless it's Ethereal) join it the same way. Which cards keep
/// Retain isn't followed card by card: the hand after it is a range up to SimPlayer.MayRetain, and a read of its size or room that the range changes is
/// unknown.
/// </summary>
public class HandFlushTests
{
    private static readonly SimDrawCard Plain = new("plain");

    private static SimState You(int hand, int plainInPile = 10, int hit = 0)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = hit > 0 ? new List<int> { hit } : new List<int>() } } };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.HandCount = hand;
        state.You.Draw = plainInPile > 0 ? new SimDrawPile { Rest = { new SimDrawGroup(Plain, plainInPile) } } : new SimDrawPile();
        return state;
    }

    private static bool UnreadFlush(SimState branch) => branch.Unmodelled?.Contains("went to your discard pile as your turn ended", StringComparison.Ordinal) == true;

    [Fact]
    public void TheHandGoesToTheDiscardPile()
    {
        var branch = Assert.Single(SimEngine.Run(You(hand: 5)).Branches);
        Assert.Equal(0, branch.You.HandCount);
        Assert.Equal(5, branch.You.Draw!.DiscardCount);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ACardActingInHandGoesToTheDiscardPileAndAnEtherealOneIsExhausted()
    {
        // Five cards: a Burn that acts and then joins the discard pile, an Ethereal card exhausted, three flushed.
        var state = You(hand: 5);
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) });
        state.You.Fading = 1;
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(2, branch.Taken);
        Assert.Equal(0, branch.You.HandCount);
        Assert.Equal(1 + 3, branch.You.Draw!.DiscardCount);
    }

    [Fact]
    public void AfterSideTurnEndsDrawFindsTheHandFlushed()
    {
        // Dark Embrace draws for the Ethereal card's exhaust at AfterSideTurnEnd, after the flush: one card into an empty hand.
        var state = You(hand: 3, plainInPile: 2);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(1, branch.You.HandCount);
        Assert.Equal(2, branch.You.Draw!.DiscardCount);
        Assert.Null(branch.Unmodelled);
    }

    [Fact]
    public void ADrawThatShufflesTheFlushedHandInIsUnknown()
    {
        // The draw pile empty: Dark Embrace's draw shuffles the discard pile, which holds the two flushed cards, not read there. Before the flush was
        // modelled it drew from a pile missing them.
        var state = You(hand: 3, plainInPile: 0);
        state.You.Fading = 1;
        state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1);
        var outcome = SimEngine.Run(state);
        Assert.True(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.True(UnreadFlush(branch), branch.Unmodelled));
    }

    [Fact]
    public void RunicPyramidKeepsItsOwnersHand()
    {
        var state = You(hand: 5);
        state.You.Relics = state.You.Relics.With(RelicId.RunicPyramid, amount: 0);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(5, branch.You.HandCount);
        Assert.Equal(0, branch.You.Draw!.DiscardCount);
    }

    [Fact]
    public void ATeammatesRunicPyramidKeepsOnlyTheirs()
    {
        // RunicPyramid.ShouldFlush: if (player != base.Owner) return true.
        var state = You(hand: 5);
        var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4 };
        mate.Relics = mate.Relics.With(RelicId.RunicPyramid, amount: 0);
        state.Teammates.Add(mate);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(0, branch.You.HandCount);
        Assert.Equal(4, branch.Teammates[0].HandCount);
    }

    [Fact]
    public void CardsThatMayKeepRetainLeaveARange()
    {
        // Two of five may keep Retain: the hand after the flush holds none of them up to both (HandCount the most), every card counted as gone.
        var state = You(hand: 5);
        state.You.MayRetain = 2;
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(2, branch.You.HandCount);
        Assert.Equal(2, branch.You.MaybeFlushed);
        Assert.Equal(5, branch.You.Draw!.DiscardCount);
    }

    [Fact]
    public void ADrawTheRangeDecidesIsUnknown()
    {
        // Centennial Puzzle draws 3 on the enemy's hit. Nine cards that may all keep Retain: room for 1 to 3 of them, unknown; none that may, all 3 drawn.
        // Before the flush was modelled it drew 1 into the hand as the play left it.
        SimState Puzzle(int mayRetain)
        {
            var state = You(hand: 9, hit: 5);
            state.You.Relics = state.You.Relics.With(RelicId.CentennialPuzzle, amount: 0);
            state.Vars[$"{Who.You}:{RelicId.CentennialPuzzle.Name}:Cards"] = 3;
            state.You.MayRetain = mayRetain;
            return state;
        }
        var kept = SimEngine.Run(Puzzle(mayRetain: 9));
        Assert.Contains(kept.Branches, branch => branch.Unmodelled == SimEngine.RetainedUnknown);
        var flushed = Assert.Single(SimEngine.Run(Puzzle(mayRetain: 0)).Branches);
        Assert.Null(flushed.Unmodelled);
        Assert.Equal(3, flushed.You.HandCount);
    }

    [Fact]
    public void AnyCardJoiningTheHandMayKeepRetain()
    {
        // A card drawn may be one with Retain: one more that may stay.
        var state = You(hand: 5);
        var play = new SimPlay { Name = "Acrobatics", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, 1) } };
        Assert.Equal(1, Assert.Single(ThePlay.Leaves(state, play)).You.MayRetain);
    }

    [Fact]
    public void RetainGivenToACardInHandRaisesTheRange()
    {
        // Snap: CardCmd.ApplyKeyword(Retain) on a card of your hand you pick (RetainInHandAction): one more card that may keep Retain.
        SimPlay Snap() => new() { Name = "Snap", HandCard = 7, HandDelta = -1, Body = { new RetainInHandAction() } };
        var given = Assert.Single(ThePlay.Leaves(You(hand: 5), Snap()));
        Assert.Equal(1, given.You.MayRetain);
        var after = Assert.Single(SimEngine.Run(You(hand: 5), Snap()).Branches);
        Assert.Equal(1, after.You.HandCount);
        Assert.Equal(1, after.You.MaybeFlushed);
        // Snap alone in your hand: no card to give it to.
        Assert.Equal(0, Assert.Single(ThePlay.Leaves(You(hand: 1), Snap())).You.MayRetain);
    }
}
