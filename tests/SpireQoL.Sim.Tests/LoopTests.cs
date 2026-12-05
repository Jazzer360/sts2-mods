using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Loop read from its code (decision #587). LoopPower.AfterPlayerTurnStart, both branches: `if (player == base.Owner.Player &amp;&amp;
/// player.PlayerCombatState.OrbQueue.Orbs.Count != 0)`, then `OrbCmd.Passive(choiceContext, OrbQueue.Orbs[0], null)` its amount of times (a counter
/// loop): the front orb's own Passive with no target, the trigger-count hooks left out (OrbCmd.Passive's countAffectedByHooks false), each one
/// guarded by OrbCmd.Passive's IsOverOrEnding. The orb's Passive is read from its code, as its turn-end trigger runs it.
/// </summary>
public class LoopTests
{
    private static ReadModel Loop => Assert.IsType<ReadModel>(SimModels.Get(PowerId.Loop.Name));

    private static SimState Board(int amount, int[] enemyHp, params SimOrb[] orbs)
    {
        var state = new SimState();
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.OrbCapacity = 3;
        state.You.Orbs = orbs.ToList();
        for (var i = 0; i < enemyHp.Length; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = enemyHp[i], MaxHp = enemyHp[i] });
        if (amount > 0) state.You.Powers = state.You.Powers.With(PowerId.Loop, amount);
        return state;
    }

    private static SimOrb Frost() => new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 };

    private static SimOrb Lightning() => new() { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 };

    private static IReadOnlyList<SimState> TurnStarts(SimState state, int player) => Loop.AfterPlayerTurnStart(state, Who.You, player).ToList();

    [Fact]
    public void ItSetsOffTheFrontOrbsPassiveItsAmountOfTimes()
    {
        // Loop 2, a Frost in front of a Lightning: the Frost's 2 block twice; the Lightning behind it does nothing.
        var after = Assert.Single(TurnStarts(Board(amount: 2, enemyHp: new[] { 40 }, Frost(), Lightning()), Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2 + 2, after.You.Block);
        Assert.Equal(40, after.Enemies[0].Hp);
        Assert.Equal(2, after.You.Orbs.Count);
    }

    [Fact]
    public void ALightningInFrontHitsARandomEnemyEachTime()
    {
        // No target given: the Lightning's own roll over the hittable enemies (a branch each), each of Loop's two passives on its own.
        var outcomes = TurnStarts(Board(amount: 2, enemyHp: new[] { 40, 30 }, Lightning()), Who.You);
        Assert.All(outcomes, outcome => Assert.Null(outcome.Unmodelled));
        var byHp = outcomes.GroupBy(outcome => (outcome.Enemies[0].Hp, outcome.Enemies[1].Hp)).ToDictionary(group => group.Key, group => group.Sum(outcome => outcome.Weight));
        Assert.Equal(3, byHp.Count);
        Assert.Equal(0.25, byHp[(34, 30)], precision: 6);
        Assert.Equal(0.5, byHp[(37, 27)], precision: 6);
        Assert.Equal(0.25, byHp[(40, 24)], precision: 6);
    }

    [Fact]
    public void NothingWithNoOrbOrOnATeammatesTurn()
    {
        // No orb: its test fails, nothing happens.
        var none = Assert.Single(TurnStarts(Board(amount: 2, enemyHp: new[] { 40 }), Who.You));
        Assert.Null(none.Unmodelled);
        Assert.Equal(0, none.You.Block);
        // A teammate's turn start: `player == base.Owner.Player` fails.
        var state = Board(amount: 2, enemyHp: new[] { 40 }, Frost());
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60 });
        var theirs = Assert.Single(TurnStarts(state, Who.Teammate(0)));
        Assert.Equal(0, theirs.You.Block);
    }

    [Fact]
    public void NothingOnceTheFightIsEnding()
    {
        // OrbCmd.Passive returns at its start once the fight is over or ending (CombatManager.IsOverOrEnding): every enemy dead, no passive.
        var state = Board(amount: 2, enemyHp: new[] { 40 }, Frost());
        state.Enemies[0].Hp = 0;
        var after = Assert.Single(TurnStarts(state, Who.You));
        Assert.Equal(0, after.You.Block);
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    [Fact]
    public void TheEnemiesTurnsAfterYourNextTurnsStartAreFollowed()
    {
        // Unread, its hook left every turn after your next turn's start unknown in the Intent Forecast (the intent check's "LoopPower's
        // AfterPlayerTurnStart isn't read"). Read, the enemy's jab is followed through it.
        var state = Board(amount: 1, enemyHp: new[] { 40 }, Frost());
        var enemy = state.Enemies[0];
        enemy.Hits.Add(5);
        enemy.Intent = new List<IntentHit> { new(Base: 5) };
        enemy.IntendsToAttack = true;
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
