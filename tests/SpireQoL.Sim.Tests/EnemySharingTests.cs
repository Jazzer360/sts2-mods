// What the Debug build checks (SimEnemy's Written and Read, the test switch: SimState.GuardBranches) is the Debug build's alone; the Release build
// (tools/SimProfile's) has none of it.
#if DEBUG
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Copies of a state inside a run share their enemies, each copied for a state only as that state changes it (decision #545: SimState.Copy,
/// SimState.MutableEnemy). A change to a shared enemy, or one through a reference a state's own change has replaced, would reach a sibling branch or
/// read stale numbers: the Debug build fails both as they're made, and the test switch (check.ps1's run of the whole suite under it) shares them.
/// </summary>
public class EnemySharingTests
{
    /// <summary>A state inside a run (Work set: SimState.SharesEnemies), with two enemies.</summary>
    private static SimState InARun() => new()
    {
        Work = new SimWork(),
        Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20, Block = 5 }, new SimEnemy { Id = 1, Name = "E1", Hp = 30 } },
    };

    [Fact]
    public void AChangeToASharedEnemyFails()
    {
        using var guard = SimState.Guarding();
        var state = InARun();
        var copy = state.Clone();
        Assert.Same(state.Enemies[0], copy.Enemies[0]);
        Assert.True(copy.Enemies[0].Shared);
        // Written through a reference read from either state: it's the other's too.
        Assert.Throws<InvalidOperationException>(() => copy.Enemies[0].Hp = 3);
        Assert.Throws<InvalidOperationException>(() => state.Enemy(id: 1)!.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2));
        Assert.Equal(20, state.Enemies[0].Hp);
    }

    [Fact]
    public void AMutableEnemyIsTheStatesOwnAndLeavesItsSiblingAsItWas()
    {
        using var guard = SimState.Guarding();
        var state = InARun();
        var copy = state.Clone();
        var changed = copy.MutableEnemy(id: 0)!;
        changed.Hp = 3;
        changed.Block = 0;
        Assert.Same(changed, copy.Enemies[0]);
        Assert.False(changed.Shared);
        Assert.Equal((20, 5), (state.Enemies[0].Hp, state.Enemies[0].Block));
        Assert.Equal((3, 0), (copy.Enemies[0].Hp, copy.Enemies[0].Block));
        // The enemy neither changed is still the one they share; their keys differ only by the change.
        Assert.Same(state.Enemies[1], copy.Enemies[1]);
        Assert.NotEqual(state.Key(), copy.Key());
        copy.MutableEnemy(id: 0)!.Hp = 20;
        copy.MutableEnemy(id: 0)!.Block = 5;
        Assert.Equal(state.Key(), copy.Key());
    }

    [Fact]
    public void AReferenceReadBeforeAChangeFailsAsItsUsedUnderTheGuard()
    {
        using var guard = SimState.Guarding();
        var state = InARun();
        var before = state.Enemies[0];
        // Under the switch every change inside a run puts a copy in place (as one shared with a branch would be), retiring the state's own one.
        state.MutableEnemy(id: 0)!.Hp = 12;
        Assert.Throws<InvalidOperationException>(() => before.Hp);
        Assert.Throws<InvalidOperationException>(() => before.Block = 1);
        Assert.Equal(0, before.Id); // what never changes during a run reads right from any reference
        Assert.Equal(12, state.Enemies[0].Hp);
    }

    [Fact]
    public void ALoopOverTheEnemiesGoesOnPastAChange()
    {
        using var guard = SimState.Guarding();
        var state = InARun();
        state.Clone();
        var seen = new List<int>();
        // MutableEnemyAt puts the copy in place without changing the list's version: a foreach over Enemies that changes one goes on.
        foreach (var enemy in state.Enemies)
        {
            seen.Add(enemy.Id);
            state.MutableEnemy(enemy.Id)!.Hp -= 1;
        }
        Assert.Equal(new[] { 0, 1 }, seen);
        Assert.Equal(new[] { 19, 29 }, state.Enemies.Select(enemy => enemy.Hp));
    }

    [Fact]
    public void OutsideARunEveryCopyHasEnemiesOfItsOwn()
    {
        // A test's or the adapter's state, and a run's start (SimState.StartOfRun): nothing a run does reaches it, and a caller may change it.
        using var guard = SimState.Guarding();
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        var copy = state.Clone();
        Assert.NotSame(state.Enemies[0], copy.Enemies[0]);
        copy.Enemies[0].Hp = 4;
        Assert.Equal(20, state.Enemies[0].Hp);
        var start = InARun();
        var first = SimState.StartOfRun(start, new SimWork());
        Assert.NotSame(start.Enemies[0], first.Enemies[0]);
        Assert.False(start.Enemies[0].Shared);
        start.Enemies[0].Hp = 1; // the start is its caller's: never shared, so changing it is fine
    }

    [Fact]
    public void ARunIsTheSameWithItsEnemiesShared()
    {
        // A random hit's branches (each copied from its state, the last option the state itself) and the enemy turn's, with and without sharing.
        static SimState Board()
        {
            var state = new SimState();
            for (var i = 0; i < 3; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 9 + i, Block = i, Hits = new() { 4 } });
            state.You.Juggernaut = 5;
            state.You.Plating = 3;
            return state;
        }
        static string Outcome(SimOutcome outcome) => string.Join(" ", outcome.Branches
            .Select(branch => $"{branch.Weight:0.######}:{string.Join(",", branch.Enemies.Select(enemy => $"{enemy.Hp}/{enemy.Block}"))}:{branch.You.Hp}")
            .Order(StringComparer.Ordinal));
        var plain = Outcome(SimEngine.Run(Board()));
        string shared;
        using (SimState.Guarding()) shared = Outcome(SimEngine.Run(Board()));
        Assert.Equal(plain, shared);
        Assert.Contains(' ', plain); // Juggernaut's hit rolls: more than one outcome
    }
}
#endif
