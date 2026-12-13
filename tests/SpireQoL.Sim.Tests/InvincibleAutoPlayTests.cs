using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// I Am Invincible plays itself off the top of its owner's draw pile as their turn ends (IAmInvincible.AfterAutoPostPlayPhaseEntered:
/// CardPileCmd.AutoPlayFromDrawPile, then CardCmd.AutoPlay of it, both branches), a card play whose OnPlay is CreatureCmd.GainBlock(Owner.Creature,
/// DynamicVars.Block, cardPlay): its block goes through the block math as it lands (decision #657), with the card as its source and its play as its card
/// play. The adapter took the whole number at the board's read (SimAdapter.CardBlock), so a play that changed a term before the turn's end left it stale.
/// </summary>
public class InvincibleAutoPlayTests
{
    /// <summary>An enemy hitting 20, you with I Am Invincible (10 block) known on top of your draw pile.</summary>
    private static SimState OnTop()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = { 20 } } } };
        state.You.Hp = 60;
        state.You.MaxHp = 80;
        state.You.HandCount = 3;
        state.You.Draw = new SimDrawPile { Top = { Invincible(block: 10) }, Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 4) } };
        return state;
    }

    /// <summary>A Skill of yours that puts a power on you.</summary>
    private static SimScript Gives(PowerId power, int amount) =>
        Play(Card("Gives", SimCardType.Skill), target: Who.None, plays: 1, new ApplyPowerAction(power, amount) { To = ApplyPowerAction.Where.You, Debuff = power == PowerId.Frail });

    [Fact]
    public void ItsBlockIsTheBoardsWithNothingChanged()
    {
        var outcome = SimEngine.Run(OnTop());
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(10, Assert.Single(outcome.Branches).Taken);
        Assert.Equal(1, outcome.Branches[0].AutoPlayed);
    }

    [Theory]
    [InlineData(2, 8)]   // 10 + 2 Dexterity: 12 block against 20
    [InlineData(-3, 13)] // 10 − 3: 7
    public void DexterityGainedInThePlayCountsAsItLands(int dexterity, int taken)
    {
        // The board's read gave 10 (no Dexterity then); the play gives Dexterity before your turn ends (DexterityPower.ModifyBlockAdditive asks the card's owner).
        var outcome = SimEngine.Run(OnTop(), Gives(PowerId.Dexterity, dexterity));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(taken, Assert.Single(outcome.Branches).Taken);
    }

    [Fact]
    public void FrailGainedInThePlayCountsAsItLands()
    {
        // Frail (FrailPower.ModifyBlockMultiplicative, 0.75 on a card's block): 10 → 7, so 13 of the 20 land.
        var outcome = SimEngine.Run(OnTop(), Gives(PowerId.Frail, amount: 1));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(13, Assert.Single(outcome.Branches).Taken);
    }

    [Fact]
    public void UnmovableDoublesItOnlyWhenNoCardGainedBlockThisTurn()
    {
        // UnmovablePower.ModifyBlockMultiplicative: ×2 while fewer card plays of its owner's than its amount gained block this turn, the play in progress not
        // counted. I Am Invincible's own play is one: alone it's doubled (20, nothing lands); after a Defend of 3 this turn it isn't (3 doubled, the
        // turn's first card block, then 10: 16 against 20). The read worked it out once, doubled, before the Defend.
        SimState Board()
        {
            var state = OnTop();
            state.History = SimModels.Get(PowerId.Unmovable.Name) is ReadModel read
                ? read.Spec.Values().OfType<HookHistory>().Select(asked => asked.Query).Distinct().ToArray()
                : Array.Empty<HistoryQuery>();
            state.You.Powers = PowerSet.Empty.With(PowerId.Unmovable, amount: 1);
            return state;
        }

        Assert.Equal(0, Assert.Single(SimEngine.Run(Board()).Branches).Taken);
        var defended = SimEngine.Run(Board(), Play(Card("Defend", SimCardType.Skill), target: Who.None, plays: 1, Block(baseBlock: 3)));
        Assert.Empty(defended.UnmodelledReasons);
        Assert.Equal(4, Assert.Single(defended.Branches).Taken);
    }

    [Fact]
    public void APileNotFollowedByCardPlaysItsCopyTheSameWay()
    {
        // Every card of your draw pile a copy of it, the pile not read card by card (SimPlayer.InvincibleTop): its play from there runs as the turn ends.
        var state = OnTop();
        state.You.Draw = null;
        state.You.InvincibleTop = Invincible(block: 10);
        state.You.InvincibleDrawPile = 2;
        var outcome = SimEngine.Run(state, Gives(PowerId.Dexterity, amount: 2));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(8, Assert.Single(outcome.Branches).Taken);
    }

    [Fact]
    public void ItsPlayGoesToTheDiscardPile()
    {
        // CardCmd.AutoPlay's play leaves it in its result pile: your discard pile (a Skill), off the top of the draw pile.
        var after = Assert.Single(SimEngine.Run(OnTop()).Branches);
        Assert.Empty(after.You.Draw!.Top);
        Assert.Contains(after.You.Draw.Discard, group => group.Card.ActsFromTop);
    }

    /// <summary>A Skill of yours that draws <paramref name="count"/>.</summary>
    private static SimPlay Draws(int count) => new()
    {
        Name = "Draw", HandCard = 1, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Draw", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new CardEventAction(CardEvent.Drawn, count) { JoinsHand = true } },
    };

    [Theory]
    // Your draw pile not read card by card: its draws counted alone, or by the pile's count on screen.
    [InlineData(false)]
    [InlineData(true)]
    public void ItsTopIsKnownUntilTheDrawsTakeEveryCopy(bool counted)
    {
        // Two copies make your draw pile: a draw of one leaves one on top, known; a draw of both leaves the top not known (the discard pile shuffles in).
        static SimState TwoOnTop(bool counted)
        {
            var state = OnTop();
            state.You.Draw = null;
            state.You.InvincibleTop = Invincible(block: 10);
            state.You.InvincibleDrawPile = 2;
            if (counted) { state.You.DrawPileCount = 2; state.You.DiscardPileCount = 0; }
            return state;
        }
        var one = Assert.Single(ThePlay.Leaves(TwoOnTop(counted), Draws(count: 1)));
        Assert.NotNull(one.You.InvincibleTop);
        Assert.Equal(1, one.You.InvincibleDrawPile);
        var both = Assert.Single(ThePlay.Leaves(TwoOnTop(counted), Draws(count: 2)));
        Assert.Null(both.You.InvincibleTop);
    }
}
