using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Countdown read from its code (decision #646). CountdownPower.AfterSideTurnStart, for its owner taking part (`participants.Contains(base.Owner)`):
/// Flash, then `Rng.CombatTargets.NextItem(base.CombatState.HittableEnemies)` and, where one is found, PowerCmd.Apply&lt;DoomPower&gt; of its amount on it,
/// applied by its owner. The same on both branches. The roll is never read: a branch per hittable enemy, each its share (random targets are branches).
/// </summary>
public class CountdownDoomTests
{
    private static ReadModel Countdown => Assert.IsType<ReadModel>(SimModels.Get(PowerId.Countdown.Name));

    private static SimState Board(params int[] enemyHp)
    {
        var state = new SimState { EnemyTurnNow = false, SideStarting = TurnSide.Players };
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        state.You.Powers = state.You.Powers.With(PowerId.Countdown, amount: 4);
        for (var i = 0; i < enemyHp.Length; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = enemyHp[i], MaxHp = enemyHp[i] });
        return state;
    }

    [Fact]
    public void WithOneEnemyItsDoomLandsThere()
    {
        var after = Assert.Single(Countdown.AfterSideTurnStart(Board(enemyHp: 40), Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(4, after.Enemies[0].Powers[PowerId.Doom]);
        Assert.Equal(1.0, after.Weight, precision: 9);
    }

    [Fact]
    public void WithSeveralEnemiesEachIsABranchWithItsShare()
    {
        // Three enemies, one dead and one that can't be hit: the two hittable ones are a branch each, half the chance each; the others get none.
        var state = Board(enemyHp: new[] { 40, 30, 20, 10 });
        state.Enemies[2].Hp = 0;
        state.Enemies[3].Hittable = false;
        var branches = Countdown.AfterSideTurnStart(state, Who.You).ToList();
        Assert.Equal(2, branches.Count);
        Assert.All(branches, branch => Assert.Equal(0.5, branch.Weight, precision: 9));
        Assert.Equal(new[] { 0, 1 }, branches.Select(branch => branch.Enemies.Single(enemy => enemy.Powers.Has(PowerId.Doom)).Id).OrderBy(id => id));
        Assert.All(branches, branch => Assert.Equal(4, branch.Enemies.Single(enemy => enemy.Powers.Has(PowerId.Doom)).Powers[PowerId.Doom]));
    }

    [Fact]
    public void ItActsOnlyAsItsOwnersSideStartsAndNotWithNoEnemyToHit()
    {
        // As the enemies' side starts, its owner isn't taking part: nothing. No enemy to hit: NextItem gives null, and nothing lands.
        var theirs = Board(enemyHp: 40);
        theirs.SideStarting = TurnSide.Enemies;
        theirs.EnemyTurnNow = true;
        Assert.False(Assert.Single(Countdown.AfterSideTurnStart(theirs, Who.You)).Enemies[0].Powers.Has(PowerId.Doom));
        var none = Board(enemyHp: 40);
        none.Enemies[0].Hittable = false;
        var after = Assert.Single(Countdown.AfterSideTurnStart(none, Who.You));
        Assert.False(after.Enemies[0].Powers.Has(PowerId.Doom));
        Assert.Null(after.Unmodelled);
    }
}
