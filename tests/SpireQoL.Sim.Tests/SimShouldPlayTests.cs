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

    /// <summary>Howl from Beyond in your exhaust pile: an Attack on every enemy, played as your turn ends.</summary>
    private static SimPlay Howl(int damage) => new()
    {
        Name = "HowlFromBeyond", IsAttack = true, AutoPlay = true, HitTarget = SimPlay.Target.All, Hits = 1, HitDamage = { [1] = damage }, HandDelta = 0,
        Card = new SimCardPlay(new SimCard("HowlFromBeyond", SimCardType.Attack), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
    };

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
        state.You.ExhaustAutoPlays.Add(Howl(damage: 18));
        var outcome = SimEngine.Run(state, SimScript.Of(Cascade()));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        // The auto-plays counted: the Defend alone in the first; the Unplayable card (to the discard pile) and Howl from Beyond in the second.
        Assert.Contains(outcome.Branches, branch => branch.You.Block == 5 && branch.Enemy(id: 1)!.Hp == 50 && branch.AutoPlayed == 1);
        Assert.Contains(outcome.Branches, branch => branch.You.Block == 0 && branch.Enemy(id: 1)!.Hp == 32 && branch.AutoPlayed == 2);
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
}
