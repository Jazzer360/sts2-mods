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

    /// <summary>
    /// A draw pile's part of the branch key is its own key, kept with its lists' counts (decision #519): the same profiles give the same key in another
    /// pile, the discard pile's in any order, and a pile still being built when it's first keyed (a test's, the adapter's) is keyed again once it grows.
    /// </summary>
    [Fact]
    public void ADrawPilesKeyIsItsProfilesWorkedOutAgainOnceItGrows()
    {
        var plain = new SimDrawCard("plain");
        var other = new SimDrawCard("other");
        static SimState With(SimDrawPile pile)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
            state.You.Draw = pile;
            return state;
        }
        var state = With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2) } });
        var first = state.Key();
        Assert.Equal(first, state.Key());
        Assert.Equal(first, With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2) } }).Key());
        Assert.NotEqual(first, With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 3) } }).Key());
        state.You.Draw!.Rest.Add(new SimDrawGroup(other, Count: 1));
        Assert.NotEqual(first, state.Key());
        Assert.Equal(With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2), new SimDrawGroup(other, Count: 1) } }).Key(), state.Key());
        Assert.Equal(
            With(new SimDrawPile { Discard = { new SimDrawGroup(plain, Count: 1), new SimDrawGroup(other, Count: 2) } }).Key(),
            With(new SimDrawPile { Discard = { new SimDrawGroup(other, Count: 2), new SimDrawGroup(plain, Count: 1) } }).Key());
    }

    /// <summary>
    /// A hook told to listeners that leave its one branch one makes nothing for each listener (decision #541): only the list of the one branch it
    /// returns, the same with one listener as with four. A closure over the hook's own locals was made as it started and for every listener.
    /// </summary>
    [Fact]
    public void AHookOnOneBranchMakesNothingForEachListener()
    {
        static SimState With(int listeners)
        {
            var state = new SimState();
            for (var id = 0; id < listeners; id++)
            {
                var enemy = new SimEnemy { Id = id, Name = $"E{id}", Hp = 20 };
                enemy.Powers = enemy.Powers.With(PowerId.Sandpit, 4);
                state.Enemies.Add(enemy);
            }
            return state;
        }
        var kept = new SimState[1];
        Func<SimModel, int, SimState, IEnumerable<SimState>> unchanged = (_, _, branch) =>
        {
            kept[0] = branch;
            return kept;
        };
        long BytesFor(SimState state) => BytesOf(() => SimEngine.Hook(state, nameof(SimModel.AfterSideTurnStartLate), unchanged));
        var one = BytesFor(With(listeners: 1));
        Assert.Equal(one, BytesFor(With(listeners: 4)));
        Assert.True(one <= 32, $"{one} bytes for a hook on one branch: only the list of that branch it returns (32)");
    }

    /// <summary>
    /// A step of a search makes only the list of the branches it leaves (decision #542): its merge table is taken only once a second branch comes and
    /// kept for the set's next step, a list a step returns is merged as it stands, and the list for a step that returns something else is kept too.
    /// The branches still merge as before.
    /// </summary>
    [Fact]
    public void AStepMakesOnlyTheListOfItsBranches()
    {
        static SimState Branch(int hp)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
            state.You.Hp = hp;
            return state;
        }
        var kept = new SimState[1];
        Func<SimState, IEnumerable<SimState>> same = branch =>
        {
            kept[0] = branch;
            return kept;
        };
        static IEnumerable<SimState> Walked(SimState branch)
        {
            yield return branch;
        }
        Func<SimState, IEnumerable<SimState>> walked = Walked;
        var single = new SimEngine.BranchSet(Branch(hp: 30));
        Assert.Equal(BytesOf(() => GC.KeepAlive(new List<SimState>(1))), BytesOf(() => single.Each(same)));
        var three = new SimEngine.BranchSet(Branch(hp: 30)) { States = { Branch(hp: 31), Branch(hp: 32) } };
        var listOfThree = BytesOf(() => GC.KeepAlive(new List<SimState>(3)));
        Assert.Equal(listOfThree, BytesOf(() => three.Each(same)));
        // A walked step makes its iterator (the step's own) and nothing else of Each's.
        Assert.Equal(listOfThree + BytesOf(() => GC.KeepAlive(Walked(three.States[0]))) * 3, BytesOf(() => three.Each(walked)));
        // Identical branches still merge, both shares of the rolls kept.
        var twins = new SimEngine.BranchSet(Branch(hp: 30)) { States = { Branch(hp: 30), Branch(hp: 31) } };
        foreach (var state in twins.States) state.Weight = 1.0 / 3;
        twins.Each(same);
        Assert.Equal(2, twins.States.Count);
        Assert.Equal(2.0 / 3, twins.States[0].Weight, precision: 12);
    }
}
