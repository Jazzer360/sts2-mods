using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A power's amount as its owner's side's turn started (decision #585): Creature.BeforeTurnStart sets each power's AmountOnTurnStart to its amount on
/// every creature of the side starting its turn, before Hook.BeforeSideTurnStart; a power put on later has 0 until the next. SummonNextTurnPower's
/// AfterPlayerTurnStart (both branches): `if (player == base.Owner.Player &amp;&amp; base.AmountOnTurnStart != 0) { OstyCmd.Summon(..., base.Amount, this);
/// PowerCmd.Remove(this); }`; GodByrdPower's the same with a damage to every hittable enemy. The projection keeps the players' side's powers as their
/// next turn starts (SimState.PowersAsTurnStarted) and reads the test from them; anywhere else the test is unknown.
/// </summary>
public class AmountOnTurnStartTests
{
    private static ReadModel Model(PowerId power) => Assert.IsType<ReadModel>(SimModels.Get(power.Name));

    private static SimState Board(params int[] enemyHp)
    {
        var state = new SimState();
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        for (var i = 0; i < enemyHp.Length; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = enemyHp[i], MaxHp = enemyHp[i] });
        return state;
    }

    private static SimState TurnStarts(SimState state, PowerId power) => Assert.Single(Model(power).AfterPlayerTurnStart(state, Who.You, Who.You));

    [Fact]
    public void SummonNextTurnSummonsOstyAsYourTurnStartsThenGoes()
    {
        var state = Board(enemyHp: 40);
        state.You.Powers = state.You.Powers.With(PowerId.SummonNextTurn, amount: 5);
        state.PowersAsTurnStarted = new[] { (Who.You, state.You.Powers) };
        var after = TurnStarts(state, PowerId.SummonNextTurn);
        Assert.Null(after.Unmodelled);
        Assert.Equal(5, after.You.OstyHp);
        Assert.False(after.You.Powers.Has(PowerId.SummonNextTurn));
    }

    [Fact]
    public void APowerPutOnAfterTheTurnStartedWaitsForTheNext()
    {
        // Not on you as the turn started (its AmountOnTurnStart 0): nothing now, and it stays.
        var state = Board(enemyHp: 40);
        state.PowersAsTurnStarted = new[] { (Who.You, PowerSet.Empty) };
        state.You.Powers = state.You.Powers.With(PowerId.SummonNextTurn, amount: 5);
        var after = TurnStarts(state, PowerId.SummonNextTurn);
        Assert.Null(after.Unmodelled);
        Assert.Equal(0, after.You.OstyHp);
        Assert.Equal(5, after.You.Powers[PowerId.SummonNextTurn]);
    }

    [Fact]
    public void ItsAmountAsTheTurnStartedIsWhatItTests()
    {
        // God Byrd hits for its amount now (base.Amount), on the test of what it had as the turn started: 3 then, 7 now, it hits for 7.
        var state = Board(enemyHp: 40);
        state.You.Powers = state.You.Powers.With(PowerId.GodByrd, amount: 3);
        state.PowersAsTurnStarted = new[] { (Who.You, state.You.Powers) };
        state.You.Powers = state.You.Powers.With(PowerId.GodByrd, amount: 7);
        var after = TurnStarts(state, PowerId.GodByrd);
        Assert.Null(after.Unmodelled);
        Assert.Equal(40 - 7, after.Enemies[0].Hp);
        Assert.False(after.You.Powers.Has(PowerId.GodByrd));
    }

    [Fact]
    public void OutsideTheNextTurnsStartTheTestIsUnknown()
    {
        // No turn start the simulator ran: what the power had as this turn started isn't known, so what follows is unknown, with why.
        var state = Board(enemyHp: 40);
        state.You.Powers = state.You.Powers.With(PowerId.SummonNextTurn, amount: 5);
        var after = TurnStarts(state, PowerId.SummonNextTurn);
        Assert.Equal(ReadModel.AmountOnTurnStartUnread, after.Unmodelled);
    }

    [Fact]
    public void ATeammatesTurnStartLeavesIt()
    {
        // `player == base.Owner.Player` comes first: a teammate's SetupPlayerTurn never asks the amount.
        var state = Board(enemyHp: 40);
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60 });
        state.You.Powers = state.You.Powers.With(PowerId.SummonNextTurn, amount: 5);
        var after = Assert.Single(Model(PowerId.SummonNextTurn).AfterPlayerTurnStart(state, Who.You, Who.Teammate(0)));
        Assert.Null(after.Unmodelled);
        Assert.Equal(5, after.You.Powers[PowerId.SummonNextTurn]);
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    [Theory]
    [InlineData("SummonNextTurnPower")]
    [InlineData("GodByrdPower")]
    public void TheEnemiesTurnsAfterYourNextTurnsStartAreFollowed(string power)
    {
        // Unread, the hook left every turn after your next turn's start unknown in the Intent Forecast (22 projections skipped in the 2026-12-04 dev
        // streams). Read, the jabs are followed through it, turn after turn.
        var state = Board(enemyHp: 40);
        var enemy = state.Enemies[0];
        enemy.Hits.Add(5);
        enemy.Intent = new List<IntentHit> { new(Base: 5) };
        enemy.IntendsToAttack = true;
        state.You.Powers = state.You.Powers.With(new PowerId(power), amount: 4);
        var turn = new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 5), 1.0) }) };
        var projection = SimEngine.Project(state, new IReadOnlyList<ProjectedChoice>[] { turn, turn });
        for (var later = 0; later < 2; later++)
        {
            var hits = projection.Of(turn: later, enemyId: 0, move: "JAB")!;
            Assert.True(hits.Unknown == null, hits.Unknown);
            Assert.Equal(new[] { 5 }, hits.Lands);
        }
    }
}
