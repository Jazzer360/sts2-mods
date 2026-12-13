using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Hook.ShouldPlay run for the classes read from their code (decision #475): an auto-played card a listener says no to goes to its result pile
/// unplayed (CardCmd.AutoPlay). Sloth (its own count of its owner's cards played this turn against its amount) and Velvet Choker (beta: the fight's
/// log of its owner's card plays started this turn against its Cards) keep an auto-play past their limit from playing; the player's own plays are
/// read live (the game greys them out).
/// </summary>
public class SimShouldPlayTests
{
    private static SimPlay Blocks(int block) => new()
    {
        Name = "DefendIronclad", AutoPlay = true, HandDelta = 0, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new GainBlockAction(Times: 1, block, SimProps.Move) },
    };

    /// <summary>A board with a Defend on top of your draw pile.</summary>
    private static SimState You()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 8;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(new SimDrawCard("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } } }, 1) } };
        return state;
    }

    private static SimPlay Skill() => new()
    {
        Name = "Skill", HandCard = 6, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Skill", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
    };

    /// <summary>Cascade at 1: plays the top card of your draw pile.</summary>
    private static SimPlay Cascade() => new()
    {
        Name = "Cascade", HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Attack), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AutoPlayFromDrawAction(1) },
    };

    private static int BlockAfter(SimState state, params SimPlay[] plays)
    {
        var script = new SimScript { Name = "plays" };
        foreach (var play in plays) script.Actions.AddRange(SimScript.Of(play).Actions);
        SimEngine.RunScriptTo(state, script, out var after, out _);
        return Assert.Single(after).You.Block;
    }

    /// <summary>Sloth on you at an amount, its owner's cards played this turn so far its own field.</summary>
    private static SimState WithSloth(int amount, int played)
    {
        var state = You();
        state.You.Powers = state.You.Powers.With(PowerId.Sloth, amount);
        var sloth = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Sloth.Name));
        SimEngine.SetField(state, Who.You, sloth.FieldKey("_cardsPlayedThisTurn"), played);
        return state;
    }

    [Fact]
    public void SlothKeepsAnAutoPlayPastItsAmountFromPlaying()
    {
        // SlothPower.ShouldPlay: _cardsPlayedThisTurn < base.Amount. Cascade is your second card of two: the Defend it plays is past it.
        Assert.Equal(0, BlockAfter(WithSloth(amount: 2, played: 1), Cascade()));
        Assert.Equal(5, BlockAfter(WithSloth(amount: 3, played: 1), Cascade()));
    }

    /// <summary>
    /// Stampede's pick as your turn ends (StampedePower.AfterAutoPostPlayPhaseEntered, before BeforeSideTurnEnd) refused by Sloth past its limit: CardCmd.AutoPlay
    /// sends the Strike to your discard pile unplayed (MoveToResultPileWithoutPlaying, decision #820), out of your hand before Regret counts it (BeforeSideTurnEnd):
    /// Regret deals 1 (itself), not 2. Played (under the limit), the Strike leaves the same way and hits.
    /// </summary>
    [Fact]
    public void AStampedePickSlothRefusesLeavesYourHandBeforeRegretCountsIt()
    {
        foreach (var refused in new[] { true, false })
        {
            var state = WithSloth(amount: 1, played: refused ? 1 : 0);
            state.You.Draw = new SimDrawPile();
            state.You.HandCount = 2;
            state.You.Stampede = 1;
            var strike = new SimPlay
            {
                Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandCard = 5, HandDelta = -1, TargetId = 1,
                PileProfile = new SimDrawCard("strike") { Type = SimCardType.Attack },
                Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack) { HandId = 5 }, Who.You, 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = 6 }, Fixed = true }) },
            };
            state.You.AutoHand = new() { new SimHandCard { Id = 5, Name = "StrikeIronclad", IsAttack = true, Plays = { strike } } };
            state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
            state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1);
            var branch = Assert.Single(SimEngine.Run(state).Branches);
            Assert.Null(branch.Unmodelled);
            Assert.Equal(refused ? 0 : 1, branch.AutoPlayed);
            Assert.Equal(refused ? 50 : 44, branch.Enemy(id: 1)!.Hp);
            Assert.Equal(50 - 1, branch.You.Hp);
        }
    }

    [Fact]
    public void HowlFromBeyondPlaysInTheOutcomesItsListenerLetsItAndNotTheOthers()
    {
        // Sloth at 3, one card played before: Cascade is your second, and it plays the top of your draw pile, a Defend (your third: Sloth's limit then)
        // or an Unplayable card (not played: still two). Howl from Beyond, as your turn ends, is past Sloth's limit in the first outcome only
        // (decision #476): it hits in the second and not the first, where the whole turn was unknown.
        var state = WithSloth(amount: 3, played: 1);
        state.You.Draw = new SimDrawPile
        {
            Rest = new()
            {
                new SimDrawGroup(new SimDrawCard("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5) } } }, Count: 1),
                new SimDrawGroup(new SimDrawCard("unplayable") { FromPile = new SimHandCard { Name = "Unplayable" } }, Count: 1),
            },
        };
        ScriptBuilder.GiveHowl(state, Who.You, damage: 18);
        var outcome = SimEngine.Run(state, SimScript.Of(Cascade()));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        // Refused, it went to your discard pile unplayed (CardCmd.AutoPlay's MoveToResultPileWithoutPlaying): out of your exhaust pile either way.
        Assert.All(outcome.Branches, branch => Assert.Equal(0, branch.You.ExhaustPile));
        Assert.All(outcome.Branches, branch => Assert.Null(branch.You.Copies));
        // The auto-plays counted: the Defend alone in the first; Howl from Beyond alone in the second, the Unplayable card going to the discard pile unplayed
        // (no card play logged: decision #823).
        Assert.Contains(outcome.Branches, branch => branch.You.Block == 5 && branch.Enemy(id: 1)!.Hp == 50 && branch.AutoPlayed == 1);
        Assert.Contains(outcome.Branches, branch => branch.You.Block == 0 && branch.Enemy(id: 1)!.Hp == 32 && branch.AutoPlayed == 1);
    }

    [Fact]
    public void VelvetChokerKeepsAnAutoPlayPastItsCardsFromPlaying()
    {
        // VelvetChoker.ShouldPlay (beta): the fight's log's card plays its owner started this turn, at least its Cards (6), says no. Cascade is your sixth.
        var state = You();
        state.You.Relics = state.You.Relics.With(RelicId.VelvetChoker, amount: 0);
        state.History = new[] { new HistoryQuery(HistoryKind.CardPlayStarted, HistoryScope.ThisTurn, HistoryWhose.Owner) };
        Assert.Equal(0, BlockAfter(state, Skill(), Skill(), Skill(), Skill(), Skill(), Cascade()));
        Assert.Equal(5, BlockAfter(state, Skill(), Skill(), Skill(), Skill(), Cascade()));
    }

    /// <summary>Encore on you at an amount, the cards its owner played since it was applied its own field.</summary>
    private static SimState WithEncore(int amount, int played)
    {
        var state = You();
        state.You.Powers = state.You.Powers.With(PowerId.Encore, amount);
        var encore = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Encore.Name));
        SimEngine.SetField(state, Who.You, encore.FieldKey("Data.numberOfCardsPlayedSinceApplied"), played);
        return state;
    }

    [Fact]
    public void EncoreCountsThePlayInProgressAgainstItsAmount()
    {
        // EncorePower.ShouldPlay (decision #713): numberOfCardsPlayedSinceApplied + cardsBeingPlayed.Count < Amount. Cascade is in progress as the Defend
        // it plays is asked (its BeforeCardPlayed added it to cardsBeingPlayed): with one card played before at 2, the Defend is past the limit.
        Assert.Equal(5, BlockAfter(WithEncore(amount: 2, played: 0), Cascade()));
        Assert.Equal(0, BlockAfter(WithEncore(amount: 2, played: 1), Cascade()));
        Assert.Equal(5, BlockAfter(WithEncore(amount: 3, played: 1), Cascade()));
    }

    [Fact]
    public void EncoreCountsEachPlayOnceItsOver()
    {
        // Its AfterCardPlayed counts a play it saw start (cardsBeingPlayed.Remove(card) true): a Skill played first is one more, so Cascade's Defend is
        // past 2 and within 3.
        Assert.Equal(0, BlockAfter(WithEncore(amount: 2, played: 0), Skill(), Cascade()));
        Assert.Equal(5, BlockAfter(WithEncore(amount: 3, played: 0), Skill(), Cascade()));
    }

    [Fact]
    public void EncoreLetsAnotherPlayersAutoPlayThrough()
    {
        // Its ShouldPlay answers only for its owner's cards (card.Owner.Creature != base.Owner: true). On a teammate, your Cascade's Defend plays.
        var state = You();
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        state.MutableTeammate(teammateIndex: 0).Powers = PowerSet.Empty.With(PowerId.Encore, amount: 1);
        var encore = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Encore.Name));
        SimEngine.SetField(state, Who.Teammate(teammateIndex: 0), encore.FieldKey("Data.numberOfCardsPlayedSinceApplied"), 1);
        Assert.Equal(5, BlockAfter(state, Cascade()));
    }
}
