using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Rolling Boulder read from its code through the game's test-mode branch (decision #574: TestModeBranches). RollingBoulderPower.AfterPlayerTurnStart,
/// on its owner's turn: in the game's tests, CreatureCmd.Damage(HittableEnemies, Amount, Unpowered, Owner); in a fight, the same damage to each of
/// those enemies one at a time, as the boulder's scene node rolls over them (a callback per creature, made for HittableEnemies). Then
/// SetAmount(Amount + Damage), Damage 5. It's Instanced: each card played is a copy of its own, hitting and growing on its own.
/// </summary>
public class RollingBoulderTests
{
    private static ReadModel Boulder => Assert.IsType<ReadModel>(SimModels.Get(PowerId.RollingBoulder.Name));

    private static SimState Board(params int[] enemyHp)
    {
        var state = new SimState();
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        for (var i = 0; i < enemyHp.Length; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = enemyHp[i], MaxHp = enemyHp[i] });
        return state;
    }

    private static SimState TurnStarts(SimState state, int player) => Assert.Single(Boulder.AfterPlayerTurnStart(state, Who.You, player));

    [Fact]
    public void ItHitsForItsAmountThenGrowsByFive()
    {
        Assert.Equal(PowerCopies.EachApplication, Boulder.Spec.Copies);
        var state = Board(enemyHp: 40);
        state.You.Powers = state.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        var after = TurnStarts(state, Who.You);
        Assert.Null(after.Unmodelled);
        Assert.Equal(40 - 5, after.Enemies[0].Hp);
        Assert.Equal(10, after.You.Powers[PowerId.RollingBoulder]);
        // The next turn's start: 10, then 15.
        var next = TurnStarts(after, Who.You);
        Assert.Equal(40 - 5 - 10, next.Enemies[0].Hp);
        Assert.Equal(15, next.You.Powers[PowerId.RollingBoulder]);
    }

    [Fact]
    public void ItActsOnlyOnItsOwnersTurn()
    {
        // `if (player != base.Owner.Player) return;`: a teammate's turn start leaves it.
        var state = Board(enemyHp: 40);
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60 });
        state.You.Powers = state.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        var after = TurnStarts(state, Who.Teammate(0));
        Assert.Equal(40, after.Enemies[0].Hp);
        Assert.Equal(5, after.You.Powers[PowerId.RollingBoulder]);
    }

    [Fact]
    public void EachCopyHitsAndGrowsOnItsOwn()
    {
        // Two cards played, 5 and an upgraded 10: two copies, each hitting for its own amount and each set to its own amount plus 5 (SetAmount on
        // that copy), the power's entry their total.
        var state = Board(enemyHp: 60);
        Assert.True(SimEngine.ApplyPower(state, Who.You, Who.You, PowerId.RollingBoulder, amount: 5, debuff: false));
        Assert.True(SimEngine.ApplyPower(state, Who.You, Who.You, PowerId.RollingBoulder, amount: 10, debuff: false));
        Assert.Equal(new[] { 1, 2 }, Boulder.CopiesOrOne(state, Who.You));
        var after = TurnStarts(state, Who.You);
        Assert.Equal(60 - 15, after.Enemies[0].Hp);
        Assert.Equal(25, after.You.Powers[PowerId.RollingBoulder]);
        var next = TurnStarts(after, Who.You);
        Assert.Equal(60 - 15 - 25, next.Enemies[0].Hp);
        Assert.Equal(35, next.You.Powers[PowerId.RollingBoulder]);
    }

    [Fact]
    public void ItsHitsInTheScreensOrderAreUnknownWhereOneCouldChangeTheNext()
    {
        // In a fight the boulder hits each enemy as it rolls over it, in the order the screen shows them, which the simulator doesn't know: with two
        // enemies whose HP is followed, a hit's outcome could change the next one's (a death, a reaction), so what comes after is unknown, with why.
        var state = Board(enemyHp: new[] { 40, 30 });
        state.You.Powers = state.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        var after = TurnStarts(state, Who.You);
        Assert.Equal("RollingBoulderPower hits every enemy in the order the screen shows them", after.Unmodelled);
        // One enemy alive: one hit, no order.
        var alone = Board(enemyHp: new[] { 40, 30 });
        alone.Enemies[1].Hp = 0;
        alone.You.Powers = alone.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        Assert.Null(TurnStarts(alone, Who.You).Unmodelled);
        // A projection past its first enemy turn follows no one's HP (decision #308): the order changes nothing it follows.
        var projected = Board(enemyHp: new[] { 40, 30 });
        projected.Forecasting = true;
        projected.You.Powers = projected.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        var grown = TurnStarts(projected, Who.You);
        Assert.Null(grown.Unmodelled);
        Assert.Equal(10, grown.You.Powers[PowerId.RollingBoulder]);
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
        // Unread, its hook left every turn after your next turn's start unknown in the Intent Forecast. Read, both enemies' jabs are followed
        // through it (two enemies: the projection there follows no HP, so the hits' order changes nothing).
        var state = Board(enemyHp: new[] { 40, 30 });
        foreach (var enemy in state.Enemies) { enemy.Hits.Add(5); enemy.Intent = new List<IntentHit> { new(Base: 5) }; enemy.IntendsToAttack = true; }
        state.You.Powers = state.You.Powers.With(PowerId.RollingBoulder, amount: 5);
        var turn = new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 5), 1.0) }), new ProjectedChoice(EnemyId: 1, new[] { (Jab(damage: 6), 1.0) }) };
        var projection = SimEngine.Project(state, new IReadOnlyList<ProjectedChoice>[] { turn, turn });
        foreach (var (enemyId, damage) in new[] { (0, 5), (1, 6) })
            for (var later = 0; later < 2; later++)
            {
                var hits = projection.Of(turn: later, enemyId: enemyId, move: "JAB")!;
                Assert.True(hits.Unknown == null, hits.Unknown);
                Assert.Equal(new[] { damage }, hits.Lands);
            }
    }
}
