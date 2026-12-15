using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a projection's skipped commands set off (decision #867; decompile v0.115.0, main the same), read from the game's code (ReadModels/skip-listeners.json
/// and the read models' Tells): a projection goes past Toasty Mittens' pick and its exhaust (CardSelectCmd.FromHand, CardCmd.Exhaust: decision #866),
/// but CardCmd.Exhaust awaits Hook.AfterCardExhausted. Charon's Ashes hears it (CharonsAshes.AfterCardExhausted: card.Owner == base.Owner → CreatureCmd.Damage
/// to every enemy, which a projection follows: a hit's hooks), so the forecast audit's projection (SimState.ListenersOfSkipsUnknown) is unknown there;
/// Feel No Pain hears it too, and its block (CreatureCmd.GainBlock) tells AfterBlockGained in turn, where Juggernaut deals damage. The Intent
/// Forecast's own projection doesn't ask, so what it shows doesn't change.
/// </summary>
public class SkippedCommandListenerTests
{
    private static SimState Board(bool audit = true)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 60;
        state.You.Relics = state.You.Relics.With(RelicId.ToastyMittens, 0);
        state.Forecasting = true;
        state.ListenersOfSkipsUnknown = audit;
        return state;
    }

    private static SimState ToastyMittensActs(SimState state) =>
        Assert.Single(SimModels.Get(RelicId.ToastyMittens.Name)!.AfterPlayerTurnStart(state, owner: Who.You, player: Who.You));

    [Fact]
    public void NoListenerOfTheExhaustLeavesItKnown()
    {
        var after = ToastyMittensActs(Board());
        Assert.Null(after.Unmodelled);
        Assert.Equal(1, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void CharonsAshesHearingTheExhaustLeavesItUnknown()
    {
        var state = Board();
        state.You.Relics = state.You.Relics.With(RelicId.CharonsAshes, 0);
        var after = ToastyMittensActs(state);
        Assert.NotNull(after.Unmodelled);
        Assert.Contains(RelicId.CharonsAshes.Name, after.Unmodelled, StringComparison.Ordinal);
        Assert.Contains("AfterCardExhausted", after.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIntentForecastsOwnProjectionDoesntAsk()
    {
        var state = Board(audit: false);
        state.You.Relics = state.You.Relics.With(RelicId.CharonsAshes, 0);
        Assert.Null(ToastyMittensActs(state).Unmodelled);
    }

    [Fact]
    public void WhatAListenerSetsOffInTurnIsHeardToo()
    {
        // Feel No Pain's block alone is what a projection doesn't follow; Juggernaut hears the AfterBlockGained it tells.
        var state = Board();
        state.You.Powers = PowerSet.Empty.With(PowerId.FeelNoPain, amount: 3);
        Assert.Null(ToastyMittensActs(state).Unmodelled);
        state.You.Powers = state.You.Powers.With(PowerId.Juggernaut, amount: 5);
        var after = ToastyMittensActs(state);
        Assert.Contains(PowerId.Juggernaut.Name, after.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void AListenerOfItsOwnChangesOnlyDoesntHearAnothersCommand()
    {
        // Hibernate's turn's-start code decrements itself (PowerCmd.Decrement(this)), which tells AfterPowerAmountChanged; Anticipate's (a temporary
        // Dexterity) acts only where the power told is itself (power == this).
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.Hibernate, amount: 1).With(PowerId.Anticipate, amount: 2);
        var after = Assert.Single(SimModels.Get(PowerId.Hibernate.Name)!.AfterPlayerTurnStart(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
    }

    private static readonly ProjectedChoice[][] Jabs =
    {
        new[]
        {
            new ProjectedChoice(EnemyId: 0, new[]
            {
                (new ProjectedMove("JAB") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true }, 1.0),
            }),
        },
    };

    private static SimState Fight()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 60;
        return state;
    }

    [Fact]
    public void AListenerOfItsOwnersEventsDoesntHearTheOtherSide()
    {
        // Hellraiser tests card.Owner.Creature == base.Owner (HellraiserPower.AfterCardDrawnEarly: auto-plays a Strike drawn): on an enemy, your hand's draw isn't its owner's.
        var state = Fight();
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Hellraiser, amount: 2);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        state.Enemies[0].Powers = PowerSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.Hellraiser, amount: 2);
        Assert.NotNull(SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!.Unknown);
    }

    [Fact]
    public void TheHandsDrawAProjectionLeavesOutIsHeard()
    {
        // Cacophony counts every card drawn and deals damage every 33rd (CacophonyPower.AfterCardDrawn): the hand's draw as your next turn starts tells it.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Cacophony, amount: 4);
        var turns = Jabs;
        var audited = SimEngine.Project(state, turns, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.NotNull(audited.Unknown);
        Assert.Contains(PowerId.Cacophony.Name, audited.Unknown, StringComparison.Ordinal);
        var shown = SimEngine.Project(state, turns).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(shown.Unknown == null, shown.Unknown);
        Assert.Equal(new[] { 6 }, shown.Lands);
    }

    [Fact]
    public void AListenerOfOtherDrawsDoesntHearTheHandsDraw()
    {
        // Speedster deals its damage only for a draw that isn't the hand's (SpeedsterPower.AfterCardDrawn's !fromHandDraw, HookFact.HandDraw: decision #871),
        // so the hand's draw a projection leaves out as your next turn starts leaves it known.
        var state = Fight();
        state.You.Powers = PowerSet.Empty.With(PowerId.Speedster, amount: 3);
        var audited = SimEngine.Project(state, Jabs, listenersOfSkipsUnknown: true).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(audited.Unknown == null, audited.Unknown);
        // Another draw a projection leaves out (a proc's, in a later turn: SimEngine.ProcCardEvent with the hand left out) is one it hears.
        var later = Board();
        later.You.Relics = RelicSet.Empty;
        later.You.Powers = PowerSet.Empty.With(PowerId.Speedster, amount: 3);
        later.HandLeftOut = true;
        var drawn = Assert.Single(SimEngine.ProcCardEvent(later, CardEvent.Drawn, count: 1, Who.You));
        Assert.Contains(PowerId.Speedster.Name, drawn.Unmodelled, StringComparison.Ordinal);
    }

    [Fact]
    public void StarsForNextTurnStayGonePastForTheOwnersCall()
    {
        // StarNextTurnPower.AfterEnergyReset reads (PlayerCmd.GainStars for the hook's player its code tested is its owner), but stays gone past (decision #870):
        // followed, Black Hole's damage would be HP a projection doesn't follow, which can add a ? to the Intent Forecast. So the audit's projection is still
        // unknown with Black Hole on the board, and the forecast's own goes past it.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.StarNextTurn, amount: 2).With(PowerId.BlackHole, amount: 3);
        var audited = Assert.Single(SimModels.Get(PowerId.StarNextTurn.Name)!.AfterEnergyReset(state, owner: Who.You, player: Who.You));
        Assert.Contains(PowerId.BlackHole.Name, audited.Unmodelled, StringComparison.Ordinal);
        var shown = Board(audit: false);
        shown.You.Relics = RelicSet.Empty;
        shown.You.Powers = state.You.Powers;
        Assert.False(Assert.Single(SimModels.Get(PowerId.StarNextTurn.Name)!.AfterEnergyReset(shown, owner: Who.You, player: Who.You)).Fired.Has(PowerId.BlackHole.Name));
    }

    [Fact]
    public void ShivsMadeAsTheTurnStartsGiveArsenalsStrength()
    {
        // InfiniteBladesPower.BeforeHandDraw: Shiv.CreateInHand(owner, Amount) makes Amount Shivs into its owner's hand, each told to
        // AfterCardGeneratedForCombat with its owner as creator, where ArsenalPower gives its amount of Strength (decision #870): followed, known.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.InfiniteBlades, amount: 2).With(PowerId.Arsenal, amount: 1);
        var after = Assert.Single(SimModels.Get(PowerId.InfiniteBlades.Name)!.BeforeHandDraw(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void EnergyForNextTurnIsGivenAsTheTurnStarts()
    {
        // EnergyNextTurnPower.AfterEnergyReset: player == base.Owner.Player → PlayerCmd.GainEnergy(Amount, player), then it's removed (decision #870): read now,
        // and nothing on the board answers the energy with what a projection follows.
        var state = Board();
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(PowerId.EnergyNextTurn, amount: 2);
        var after = Assert.Single(SimModels.Get(PowerId.EnergyNextTurn.Name)!.AfterEnergyReset(state, owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
        Assert.False(after.You.Powers.Has(PowerId.EnergyNextTurn));
    }
}
