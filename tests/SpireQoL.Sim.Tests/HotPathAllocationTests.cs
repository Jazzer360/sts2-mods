using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What runs on every hit, for every listener, makes nothing it doesn't use (decision #516): the performance scenarios count a search's bytes as a whole,
/// and these hold the paths that showed up most in the traces one by one.
/// </summary>
public class HotPathAllocationTests
{
    private static long BytesOf(Action action)
    {
        action(); // warm up: the first call's JIT and statics
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// A read model is told every hook inside a hit and a death, answering it or not (SimEngine.Damage tells every listener): one whose code doesn't
    /// answer it makes nothing (it made a list of the one state and an enumerator over it each time: a third of the golden fights' bytes).
    /// </summary>
    [Fact]
    public void AHookAReadModelsCodeDoesntAnswerMakesNothingInsideAHit()
    {
        var model = new ReadModel(ReadModelsFile.StopsBurns); // its code answers ModifyHpLostAfterOstyLate alone
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        var hit = new DamageEvent(Who.You, Target: 0, SimProps.None, Card: null, Total: 5, Blocked: 0, Unblocked: 5, Killed: false);
        var damage = new DamageCtx(Who.You, Target: 0, SimProps.None, Card: null, Play: null);
        var bytes = BytesOf(() =>
        {
            model.BeforeDamageReceived(state, Who.You, damage, amount: 5);
            model.AfterDamageGiven(state, Who.You, hit);
            model.AfterDamageReceived(state, Who.You, hit);
            model.AfterBlockBroken(state, Who.You, target: 0, breaker: Who.You);
            model.AfterCurrentHpChanged(state, Who.You, creature: 0, delta: -5);
            model.AfterDeath(state, Who.You, dead: 0, removalPrevented: false);
        });
        Assert.Equal(0, bytes);
    }

    /// <summary>
    /// A set's part of the branch key is its own key, worked out once (decision #518): the same entries in the same order give the same number, and a
    /// difference in any entry's amount, data or place gives another, as the entries hashed one by one into the state's key did. A state's key tells
    /// two branches apart by a set the same way.
    /// </summary>
    [Fact]
    public void ASetsKeyIsItsEntriesInOrder()
    {
        var set = PowerSet.Empty.With(PowerId.Strength, amount: 2).With(PowerId.Vulnerable, amount: 1, data: 3);
        Assert.Equal(set.Digest, PowerSet.Empty.With(PowerId.Strength, amount: 2).With(PowerId.Vulnerable, amount: 1, data: 3).Digest);
        Assert.NotEqual(set.Digest, set.With(PowerId.Strength, amount: 3).Digest);
        Assert.NotEqual(set.Digest, set.With(PowerId.Vulnerable, amount: 1, data: 4).Digest);
        Assert.NotEqual(set.Digest, PowerSet.Empty.With(PowerId.Vulnerable, amount: 1, data: 3).With(PowerId.Strength, amount: 2).Digest);
        Assert.NotEqual(0, PowerSet.Empty.Digest);
        Assert.Equal(set.Digest, set.Digest);

        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        state.You.Powers = set;
        var other = state.Clone();
        Assert.Equal(state.Key(), other.Key());
        other.You.Powers = set.With(PowerId.Strength, amount: 3);
        Assert.NotEqual(state.Key(), other.Key());
    }
}
