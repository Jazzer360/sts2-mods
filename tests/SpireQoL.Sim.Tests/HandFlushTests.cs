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

    private static SimPlay DrawOne() => new() { Name = "Acrobatics", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, 1) } };

    private static SimState Drawing(SimDrawCard card)
    {
        var state = You(hand: 5);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(card, 3) } };
        return state;
    }

    [Fact]
    public void ACardJoiningTheHandMayKeepRetainOnlyAsItsProfileSays()
    {
        // Decision #709: a card drawn whose profile is read keeps Retain only if it has it (CardModel.ShouldRetainThisTurn, read as the profile is made);
        // one with Retain, or one whose profile isn't read, may.
        Assert.Equal(0, Assert.Single(ThePlay.Leaves(Drawing(Plain), DrawOne())).You.MayRetain);
        Assert.Equal(1, Assert.Single(ThePlay.Leaves(Drawing(new SimDrawCard("retains") { Retains = true }), DrawOne())).You.MayRetain);
        Assert.Equal(1, Assert.Single(ThePlay.Leaves(Drawing(new SimDrawCard("unread") { Unread = "not read" }), DrawOne())).You.MayRetain);
    }

    [Fact]
    public void ACardThatRetainsOnceUpgradedMayKeepItWhenTheHandIsUpgraded()
    {
        // Dredge, Scrawl (their OnUpgrade adds Retain): drawn plain, they keep none, unless your hand is upgraded after (Armaments+'s, or Apotheosis's
        // CardCmd.Upgrade): then each may. Drawn while your piles are upgraded (Apotheosis before), it has it as it joins.
        var dredge = new SimDrawCard("dredge") { RetainsUpgraded = true };
        var drawn = Assert.Single(ThePlay.Leaves(Drawing(dredge), DrawOne()));
        Assert.Equal(0, drawn.You.MayRetain);
        Assert.Equal(1, drawn.You.RetainIfUpgraded);
        var upgrade = new SimPlay { Name = "Upgrader", HandCard = 7, HandDelta = 0, Body = { DrawOne().Body[0], new UpgradeCardsAction(UpgradedPiles.Hand, "Apotheosis") } };
        var upgraded = Assert.Single(ThePlay.Leaves(Drawing(dredge), upgrade));
        Assert.Equal(1, upgraded.You.MayRetain);
        Assert.Equal(0, upgraded.You.RetainIfUpgraded);
        var pilesUpgraded = Drawing(dredge);
        pilesUpgraded.You.PilesUpgraded = true;
        Assert.Equal(1, Assert.Single(ThePlay.Leaves(pilesUpgraded, DrawOne())).You.MayRetain);
        // The draw pile's own upgrade turns the profile into one with Retain.
        var pile = new SimDrawPile { Rest = { new SimDrawGroup(dredge, 1) } }.WithUpgraded(draw: true, discard: false);
        Assert.True(pile!.Rest[0].Card.Retains);
    }

    [Fact]
    public void PhantomBladesGivesItsOwnersHandRetainAsItLandsAndEachCardAsItJoins()
    {
        // Phantom Blades (beta: TryModifyKeywordsInCombat adds Retain to its owner's Shivs; main: ApplyKeyword on them as it's applied and as one enters
        // the fight): which cards in hand are Shivs isn't followed, so as it lands every card may keep Retain, and every card joining while it's on.
        var state = You(hand: 4);
        var blades = new SimPlay { Name = "PhantomBlades", HandCard = 7, HandDelta = -1, Body = { new ApplyPowerAction(PowerId.PhantomBlades, Amount: 9) { To = ApplyPowerAction.Where.You } } };
        Assert.Equal(3, Assert.Single(ThePlay.Leaves(state, blades)).You.MayRetain);
        var on = You(hand: 5);
        on.You.Powers = on.You.Powers.With(PowerId.PhantomBlades, amount: 9);
        Assert.Equal(1, Assert.Single(ThePlay.Leaves(on, DrawOne())).You.MayRetain);
        // On a teammate it gives yours nothing.
        var onTeammate = You(hand: 5);
        onTeammate.Teammates.Add(new SimPlayer { Hp = 30, MaxHp = 30, Powers = PowerSet.Empty.With(PowerId.PhantomBlades, amount: 9) });
        Assert.Equal(0, Assert.Single(ThePlay.Leaves(onTeammate, DrawOne())).You.MayRetain);
    }

    [Fact]
    public void RetainGivenToTheCardsAPlayDrewCountsEach()
    {
        // Main's Expertise: CardCmd.ApplySingleTurnRetain on each card its CardPileCmd.Draw returned (RetainInHandAction.Drawn): each may keep it.
        var expertise = new SimPlay { Name = "Expertise", HandCard = 7, HandDelta = 0, Draws = 2, Body = { new CardEventAction(CardEvent.Drawn, 2), new RetainInHandAction { Drawn = true } } };
        Assert.Equal(2, Assert.Single(ThePlay.Leaves(Drawing(Plain), expertise)).You.MayRetain);
    }

    [Fact]
    public void AFullHandWhoseDrawnCardsKeepNoRetainLeavesTheTurnEndsDrawKnown()
    {
        // Centennial Puzzle draws 3 on the enemy's hit. Ten in hand, 7 that may keep Retain (read from the board), and the play drew the tenth: plain, it
        // keeps none (decision #709), so at most 7 stay and all 3 are drawn. Counted as one that may (before), 8 might have stayed: the draw was unknown.
        SimState Puzzle(SimDrawCard drawn)
        {
            var state = You(hand: 10, hit: 5);
            state.You.Relics = state.You.Relics.With(RelicId.CentennialPuzzle, amount: 0);
            state.Vars[$"{Who.You}:{RelicId.CentennialPuzzle.Name}:Cards"] = 3;
            state.You.MayRetain = 7;
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(drawn, 6) } };
            return state;
        }
        var play = new SimPlay { Name = "Acrobatics", HandCard = 7, HandDelta = -1 + 1, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, 1) } };
        var settled = SimEngine.Run(Puzzle(Plain), play);
        Assert.All(settled.Branches, branch =>
        {
            Assert.Null(branch.Unmodelled);
            Assert.Equal(7 + 3, branch.You.HandCount); // the most: up to 7 kept, and the 3 drawn
        });
        var kept = SimEngine.Run(Puzzle(new SimDrawCard("retains") { Retains = true }), play);
        Assert.Contains(kept.Branches, branch => branch.Unmodelled == SimEngine.RetainedUnknown);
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
