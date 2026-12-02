using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The affliction loops of Ringing, Tangled and Hex read from their code (decision #478, decompile v0.114.0, both branches): RingingPower.AfterApplied
/// afflicts every card of its owner's with none with Ringing (a loop over PlayerCombatState.AllCards), its ShouldPlay keeps a Ringing card of theirs
/// from auto-playing once they've started a play this turn, and its owner's turn's end takes it off (AfterSideTurnEnd, then AfterRemoved's loop);
/// TangledPower.AfterApplied afflicts their Attacks with Entangled (a Where of their cards; CardCmd.Afflict's CanAfflict refuses a card with an
/// affliction), each costing its amount more (TryModifyEnergyCostInCombat), and AfterRemoved takes Entangled off (a Where of the Entangled ones).
/// </summary>
public class AfflictionLoopTests
{
    private static SimPlay Blocks(int block, SimAffliction affliction = SimAffliction.None) => new()
    {
        Name = "DefendIronclad", AutoPlay = true, HandDelta = 0, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("DefendIronclad", SimCardType.Skill) { Affliction = affliction }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new GainBlockAction(Times: 1, block, SimProps.Move) },
    };

    /// <summary>Your draw pile with a Defend on it, the power on you or not.</summary>
    private static SimState You(SimAffliction affliction, PowerId? power)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "Bell", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = new() { new SimDrawGroup(new SimDrawCard("top") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { Blocks(block: 5, affliction) } } }, 1) } };
        if (power is { } on) state.You.Powers = state.You.Powers.With(on, amount: 1);
        return state;
    }

    /// <summary>Cascade at 1: an Attack of yours from your hand that plays the top card of your draw pile.</summary>
    private static SimPlay Cascade() => new()
    {
        Name = "Cascade", HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Attack), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AutoPlayFromDrawAction(1) },
    };

    private static SimState After(SimState state, params SimPlay[] plays)
    {
        var script = new SimScript { Name = "plays" };
        foreach (var play in plays) script.Actions.AddRange(SimScript.Of(play).Actions);
        SimEngine.RunScriptTo(state, script, out var after, out _);
        return Assert.Single(after);
    }

    [Fact]
    public void RingingIsReadFromItsCode()
    {
        Assert.IsType<ReadModel>(SimModels.Get(PowerId.Ringing.Name));
        Assert.IsType<ReadModel>(SimModels.Get(PowerId.Tangled.Name));
    }

    [Fact]
    public void ARingingCardDoesntPlayItselfOnceYouStartedAPlayThisTurn()
    {
        // Cascade is a play of yours started this turn: the Ringing Defend on top of your draw pile goes to your discard pile unplayed.
        var after = After(You(SimAffliction.Ringing, PowerId.Ringing), Cascade());
        Assert.Equal(0, after.You.Block);
        Assert.Equal(0, after.AutoPlayed);
    }

    [Fact]
    public void ACardWithoutRingingOrWithoutThePowerStillPlays()
    {
        Assert.Equal(5, After(You(SimAffliction.None, PowerId.Ringing), Cascade()).You.Block);
        Assert.Equal(5, After(You(SimAffliction.Ringing, power: null), Cascade()).You.Block);
    }

    [Fact]
    public void RingingAppliedAfflictsEveryCardWithNone()
    {
        // AfterApplied: every card of yours with no affliction is Ringing; one Smog already afflicted keeps Smog. A card of a type the simulator doesn't name
        // (a Quest) is one of them.
        var state = You(SimAffliction.None, power: null);
        SimEngine.AfflictCards(state, Who.You, SimAffliction.Smog, SimCardType.Skill);
        SimEngine.ApplyPower(state, applier: 1, target: Who.You, PowerId.Ringing, amount: 1, debuff: true);
        foreach (var type in new[] { SimCardType.Attack, SimCardType.Power, SimCardType.Status, SimCardType.Curse, SimCardType.None })
            Assert.Equal(SimAffliction.Ringing, SimEngine.AfflictionOf(state, Who.You, new SimCard("Card", type)));
        Assert.Equal(SimAffliction.Smog, SimEngine.AfflictionOf(state, Who.You, new SimCard("Skill", SimCardType.Skill)));
        Assert.Equal(SimAffliction.Tainted, SimEngine.AfflictionOf(state, Who.You, new SimCard("Tainted", SimCardType.Attack) { Affliction = SimAffliction.Tainted }));
    }

    [Fact]
    public void RingingAppliedKeepsYourNextCardFromPlayingItself()
    {
        // Applied as the board stands: the Defend on top is Ringing now, and Cascade's play keeps it from playing.
        var state = You(SimAffliction.None, power: null);
        SimEngine.ApplyPower(state, applier: 1, target: Who.You, PowerId.Ringing, amount: 1, debuff: true);
        Assert.Equal(0, After(state, Cascade()).You.Block);
    }

    [Fact]
    public void YourTurnsEndTakesRingingOff()
    {
        // AfterSideTurnEnd removes Ringing; its AfterRemoved takes Ringing off every card of yours, read with it or given it.
        var state = You(SimAffliction.None, PowerId.Ringing);
        SimEngine.AfflictCards(state, Who.You, SimAffliction.Ringing, type: null);
        var outcome = SimEngine.Run(state);
        var ended = Assert.Single(outcome.Branches);
        Assert.False(ended.You.Powers.Has(PowerId.Ringing));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, new SimCard("Strike", SimCardType.Attack)));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, new SimCard("Strike", SimCardType.Attack) { Affliction = SimAffliction.Ringing }));
    }

    private static SimHandCard Costed(SimCardType type, int cost, SimAffliction affliction = SimAffliction.None) => new()
    {
        Id = 3, Name = "Costed", IsAttack = type == SimCardType.Attack, Cost = cost, LocalCost = cost, Card = new SimCard("Costed", type) { Affliction = affliction },
    };

    [Fact]
    public void TangledAppliedMakesYourAttacksCostItsAmountMore()
    {
        // AfterApplied: your Attacks with no affliction are Entangled (CanAfflict refuses a card with one: a Ringing Attack stays Ringing), and its
        // TryModifyEnergyCostInCombat makes each cost its amount more; a Skill isn't afflicted.
        var state = You(SimAffliction.None, power: null);
        SimEngine.ApplyPower(state, applier: 1, target: Who.You, PowerId.Tangled, amount: 2, debuff: true);
        Assert.Equal(SimAffliction.Entangled, SimEngine.AfflictionOf(state, Who.You, new SimCard("Strike", SimCardType.Attack)));
        Assert.Equal(3, SimEngine.HandCost(state, Who.You, Costed(SimCardType.Attack, cost: 1)));
        Assert.Equal(1, SimEngine.HandCost(state, Who.You, Costed(SimCardType.Attack, cost: 1, SimAffliction.Ringing)));
        Assert.Equal(1, SimEngine.HandCost(state, Who.You, Costed(SimCardType.Skill, cost: 1)));
    }

    [Fact]
    public void YourTurnsEndTakesTangledAndEntangledOff()
    {
        var state = You(SimAffliction.None, PowerId.Tangled);
        SimEngine.AfflictCards(state, Who.You, SimAffliction.Entangled, SimCardType.Attack);
        var outcome = SimEngine.Run(state);
        var ended = Assert.Single(outcome.Branches);
        Assert.False(ended.You.Powers.Has(PowerId.Tangled));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, new SimCard("Strike", SimCardType.Attack)));
        Assert.Equal(SimAffliction.None, SimEngine.AfflictionOf(ended, Who.You, new SimCard("Strike", SimCardType.Attack) { Affliction = SimAffliction.Entangled }));
    }
}
