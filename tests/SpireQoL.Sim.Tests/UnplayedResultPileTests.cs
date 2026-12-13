using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Where an auto-played card the game won't play goes (decision #822). CardCmd.AutoPlay (both branches) sends a card that is Unplayable, that a listener's
/// ShouldPlay says no to, or that has no enemy to aim at, to the play pile and then on without playing it (CardCmd.MoveToResultPileWithoutPlaying, then
/// CardModel.MoveToResultPileWithoutPlaying): a replay's copy (IsDupe) leaves the fight (CardPileCmd.RemoveFromCombat: its pile change told to
/// AfterCardChangedPiles, which no simulated listener answers); a card that exhausts itself (ExhaustOnNextPlay, Havoc's, or the Exhaust keyword, a Power's
/// too) is exhausted (CardCmd.Exhaust: into the exhaust pile, the fight's log's CardExhausted, then every AfterCardExhausted, its own among them); any
/// other card goes to the discard pile. Nothing records a card play (CombatHistory.CardPlayStarted is OnPlayWrapper's), so it's no auto-play.
/// </summary>
public class UnplayedResultPileTests
{
    /// <summary>You at 50 with Feel No Pain 3 (3 block for each card exhausted) and Sloth, past its limit (every auto-play refused); an enemy hitting 10.</summary>
    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        state.You.HandCount = 3;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile();
        state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3).With(PowerId.Sloth, amount: 1);
        var sloth = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Sloth.Name));
        SimEngine.SetField(state, Who.You, sloth.FieldKey("_cardsPlayedThisTurn"), 1);
        return state;
    }

    private static SimCard Strike => new("StrikeIronclad", SimCardType.Attack);

    /// <summary>A Strike's play at enemy 1, as the adapter builds it: 6 damage.</summary>
    private static SimPlay StrikeAt(SimCard card, int handCard) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, AutoPlay = true, HandCard = handCard, HandDelta = -1, TargetId = 1,
        PileProfile = new SimDrawCard("strike") { Type = SimCardType.Attack },
        Card = new SimCardPlay(card with { HandId = handCard }, Who.You, 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = 6 }, Fixed = true }) },
    };

    /// <summary>A Strike in the draw pile Hellraiser plays as it's drawn, its play <paramref name="card"/>'s.</summary>
    private static SimDrawCard HellStrike(SimCard card) => new("strike")
    {
        Type = SimCardType.Attack, Tags = new[] { SimCardTag.Strike },
        Auto = new SimHandCard { Id = 31, Name = card.Name, IsAttack = true, Plays = { StrikeAt(card, handCard: 31) } },
    };

    private static SimPlay DrawOne => new() { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } };

    /// <summary>The play of a card drawn with Hellraiser on you, Sloth refusing it.</summary>
    private static SimState HellraiserDraws(SimCard card)
    {
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Hellraiser, amount: 1, data: 0);
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(HellStrike(card), 1) } };
        return Assert.Single(ThePlay.Leaves(state, DrawOne));
    }

    [Fact]
    public void ADrawnStrikeThatExhaustsItselfIsExhaustedUnplayedAndFeelNoPainHearsIt()
    {
        var branch = HellraiserDraws(Strike with { ExhaustsSelf = true });
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(3, branch.You.Block);
        Assert.DoesNotContain(branch.You.Draw!.Discard, group => group.Card.Key == "strike");
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void ADrawnPowerWithTheExhaustKeywordIsExhaustedUnplayed()
    {
        // Played, a Power goes nowhere (SimCard.ExhaustsSelf is false for it); refused, MoveToResultPileWithoutPlaying asks only its keyword (Goopy's).
        var branch = HellraiserDraws(new SimCard("Power", SimCardType.Power) { ExhaustsUnplayedOnly = true });
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(3, branch.You.Block);
    }

    [Fact]
    public void ADrawnCardThatGivesEnergyAsItsExhaustedGivesItUnplayed()
    {
        var before = Board().You.Energy;
        var branch = HellraiserDraws(Strike with { ExhaustsSelf = true, ExhaustEnergy = 2, ExhaustTimes = SimExhaustTimes.Once });
        Assert.Null(branch.Unmodelled);
        Assert.Equal(before + 2, branch.You.Energy);
    }

    [Fact]
    public void AReplaysCopyThatCantPlayLeavesTheFight()
    {
        var branch = HellraiserDraws(Strike with { Dupe = true });
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.You.ExhaustPile);
        Assert.Equal(0, branch.You.Block);
        Assert.DoesNotContain(branch.You.Draw!.Discard, group => group.Card.Key == "strike");
    }

    [Fact]
    public void AnyOtherDrawnCardGoesToYourDiscardPileUnplayed()
    {
        var branch = HellraiserDraws(Strike);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.You.ExhaustPile);
        Assert.Equal(0, branch.You.Block);
        Assert.Contains(branch.You.Draw!.Discard, group => group.Card.Key == "strike");
    }

    /// <summary>A Defend on top of your draw pile (Unplayable: no play built), auto-played from there by a Havoc-like play.</summary>
    private static SimState FromTheDrawPile(SimCard? defend, bool forceExhaust)
    {
        var state = Board();
        var fromPile = new SimHandCard { Name = "DefendIronclad" };
        if (defend != null)
            fromPile.Plays.Add(new SimPlay
            {
                Name = "DefendIronclad", AutoPlay = true, HandDelta = 0, TargetId = Who.None,
                Card = new SimCardPlay(defend, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                Body = { new GainBlockAction(Times: 1, Base: 5, SimProps.Move) },
            });
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(new SimDrawCard("defend") { FromPile = fromPile }, 1) } };
        var havoc = new SimPlay
        {
            Name = "Havoc", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Havoc", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AutoPlayFromDrawAction(1) { ForceExhaust = forceExhaust } },
        };
        return Assert.Single(ThePlay.Leaves(state, havoc));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HavocsCardThatCantPlayIsExhaustedUnplayed(bool unplayable)
    {
        // AutoPlayFromDrawPile sets ExhaustOnNextPlay before CardCmd.AutoPlay; refused, or Unplayable, it's exhausted all the same.
        var branch = FromTheDrawPile(unplayable ? null : new SimCard("DefendIronclad", SimCardType.Skill), forceExhaust: true);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(3, branch.You.Block);
        Assert.DoesNotContain(branch.You.Draw!.Discard, group => group.Card.Key == "defend");
    }

    [Fact]
    public void ACardThatExhaustsItselfAutoPlayedFromTheDrawPileIsExhaustedUnplayed()
    {
        var branch = FromTheDrawPile(new SimCard("DefendIronclad", SimCardType.Skill) { ExhaustsSelf = true }, forceExhaust: false);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(3, branch.You.Block);
        Assert.DoesNotContain(branch.You.Draw!.Discard, group => group.Card.Key == "defend");
    }

    [Fact]
    public void AnyOtherCardAutoPlayedFromTheDrawPileGoesToYourDiscardPileUnplayed()
    {
        var branch = FromTheDrawPile(new SimCard("DefendIronclad", SimCardType.Skill), forceExhaust: false);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.You.ExhaustPile);
        Assert.Equal(0, branch.You.Block);
        Assert.Contains(branch.You.Draw!.Discard, group => group.Card.Key == "defend");
    }

    /// <summary>Stampede's pick as your turn ends, refused: the Strike in your hand as <paramref name="card"/>.</summary>
    private static SimState StampedePicks(SimCard card, bool hittable = true)
    {
        var state = Board();
        state.Enemies[0].Hittable = hittable;
        state.You.Stampede = 1;
        state.You.AutoHand = new() { new SimHandCard { Id = 5, Name = card.Name, IsAttack = true, Plays = { StrikeAt(card, handCard: 5) } } };
        return Assert.Single(SimEngine.Run(state).Branches);
    }

    [Fact]
    public void AStampedePickThatExhaustsItselfIsExhaustedUnplayedBeforeTheEnemyHits()
    {
        // Feel No Pain's 3 block takes 3 of the enemy's 10.
        var branch = StampedePicks(Strike with { ExhaustsSelf = true });
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Empty(branch.AutoPicks);
        Assert.Equal(1, branch.You.ExhaustPile);
        Assert.Equal(50 - 7, branch.You.Hp);
    }

    // ---- No auto-play: the fight's log records a card play only where OnPlayWrapper runs (CombatHistory.CardPlayStarted), and a card that doesn't play never
    // reaches it, so the forecast check's held auto-plays (its CardPlayStartedEntry list) have none for it (decision #823).

    /// <summary>The board with nothing refusing an auto-play, and the enemy not hittable (nothing for an Attack to aim at).</summary>
    private static SimState NothingToAimAt()
    {
        var state = Board();
        state.You.Powers = state.You.Powers.Without(PowerId.Sloth);
        state.Enemies[0].Hittable = false;
        return state;
    }

    [Fact]
    public void AStampedePickWithNoEnemyToAimAtIsNoAutoPlay()
    {
        var state = NothingToAimAt();
        state.You.Stampede = 1;
        state.You.AutoHand = new() { new SimHandCard { Id = 5, Name = Strike.Name, IsAttack = true, Plays = { StrikeAt(Strike, handCard: 5) } } };
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Empty(branch.AutoPicks);
        Assert.Contains(branch.You.Draw!.Discard, group => group.Card.Key == "strike");
        // The game's log as the turn ended: no card play started.
        var held = new AutoPlaysHeld(Played: 0, Picks: Array.Empty<SimPick>());
        Assert.True(held.Holds(branch));
        Assert.True(held.FollowedEvery(branch));
    }

    [Fact]
    public void ADrawnStrikeWithNoEnemyToAimAtIsNoAutoPlay()
    {
        var state = NothingToAimAt();
        state.You.Powers = state.You.Powers.With(PowerId.Hellraiser, amount: 1, data: 0);
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(HellStrike(Strike), 1) } };
        var branch = Assert.Single(ThePlay.Leaves(state, DrawOne));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Contains(branch.You.Draw!.Discard, group => group.Card.Key == "strike");
    }

    [Fact]
    public void ACardFromTheDrawPileThatCantPlayIsNoAutoPlay()
    {
        // Unplayable (no play built), auto-played off the draw pile and sent to the discard pile unplayed.
        var state = NothingToAimAt();
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(new SimDrawCard("unplayable") { FromPile = new SimHandCard { Name = "Unplayable" } }, 1) } };
        var cascade = new SimPlay
        {
            Name = "Cascade", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AutoPlayFromDrawAction(1) },
        };
        var branch = Assert.Single(ThePlay.Leaves(state, cascade));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
    }
}
