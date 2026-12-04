// What the Debug build checks (SimEnemy's Written and Read, the test switch: SimState.GuardBranches) is the Debug build's alone; the Release build
// (tools/SimProfile's) has none of it.
#if DEBUG
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Copies of a state inside a run share their enemies, each copied for a state only as that state changes it (decision #545: SimState.Copy,
/// SimState.MutableEnemy). A change to a shared enemy, or one through a reference a state's own change has replaced, would reach a sibling branch or
/// read stale numbers: the Debug build fails the first as it's made, and the test switch (check.ps1's run of the whole suite under it) the second.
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
    public void ACopyInsideARunSharesItsEnemiesWithoutTheSwitch()
    {
        var state = InARun();
        var copy = state.Clone();
        Assert.Same(state.Enemies[1], copy.Enemies[1]);
        Assert.NotSame(state.Enemies, copy.Enemies); // the list is each state's: a spawn or a removal changes it
        copy.MutableEnemy(id: 0)!.Hp = 3;
        Assert.Equal(20, state.Enemies[0].Hp);
        Assert.Same(state.Enemies[1], copy.Enemies[1]);
    }

    [Fact]
    public void TheLastStateHoldingAnEnemyChangesItInPlace()
    {
        // Decision #546: each copy holding it counts, each state that puts a copy of its own in its place counts off.
        var state = InARun();
        var first = state.Clone();
        var second = state.Clone();
        var held = state.Enemies[0];
        first.MutableEnemy(id: 0)!.Hp = 1;
        Assert.True(held.Shared); // the state and the second copy still hold it
        second.MutableEnemy(id: 0)!.Hp = 2;
        Assert.False(held.Shared);
        // Under the test switch every change puts a copy in place (the state's own one retired), so only without it is the last holder's change in place.
        if (!SimState.GuardBranches) Assert.Same(held, state.MutableEnemy(id: 0));
        state.MutableEnemy(id: 0)!.Hp = 3;
        Assert.Equal(new[] { 3, 1, 2 }, new[] { state, first, second }.Select(each => each.Enemies[0].Hp));
    }

    [Fact]
    public void AnEnemysKeptKeyIsItsKeyUntilItChanges()
    {
        // Decision #547: inside a run an enemy's key is kept on it until a setter changes it; the state's key is the same kept or worked out again.
        var state = InARun();
        var kept = state.Key();
        Assert.Equal(kept, state.Key());
        var outside = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20, Block = 5 }, new SimEnemy { Id = 1, Name = "E1", Hp = 30 } } };
        Assert.Equal(kept, outside.Key());
        state.MutableEnemy(id: 0)!.Hp = 19;
        Assert.NotEqual(kept, state.Key());
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1);
        outside.Enemies[0].Hp = 19;
        outside.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1);
        Assert.Equal(outside.Key(), state.Key());
        // A copy holds the same numbers, so it keeps the key.
        Assert.Equal(state.Key(), state.Clone().Key());
    }

    [Fact]
    public void AChangeAroundTheSettersFailsAtTheNextKeyUnderTheSwitch()
    {
        using var guard = SimState.Guarding();
        var state = InARun();
        state.Key();
        // What no change in Sim/ does (each goes through a setter, which forgets the kept key): the switch works the key out again and finds it.
        typeof(SimEnemy).GetField("_hp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(state.Enemies[0], 4);
        Assert.Throws<InvalidOperationException>(() => state.Key());
    }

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
    public void ARunIsTheSameWithItsEnemiesCopiedAtEveryChange()
    {
        // A random hit's branches (each copied from its state, the last option the state itself) and the enemy turn's: copied only when shared, and under
        // the test switch copied at every change (and every roll's last option a copy).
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
        string guarded;
        using (SimState.Guarding()) guarded = Outcome(SimEngine.Run(Board()));
        Assert.Equal(plain, guarded);
        Assert.Contains(' ', plain); // Juggernaut's hit rolls: more than one outcome
    }
}
#endif
