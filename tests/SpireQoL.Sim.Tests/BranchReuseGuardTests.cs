// The test switch is the Debug build's alone (SimState.GuardBranches): the Release build (tools/SimProfile's) has none of it.
#if DEBUG
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A roll's last option is the state it rolls from (decisions #498, #502, #504: SimState.Branch), right only while nothing reads that state as it was
/// before the roll once its last option has it. The test switch (SimState.GuardBranches: SPIREQOL_GUARD_BRANCHES=1 for a whole run, SimState.Guarding
/// for one test's) gives the last option a copy and spends the state, so such a read fails or changes a result; a teammate's kept key (decision #498:
/// SimPlayer.KeyOf) is worked out again and held to the one kept (decision #513).
/// </summary>
public class BranchReuseGuardTests
{
    [Fact]
    public void ARollsLastOptionIsTheStateItRollsFrom()
    {
        if (SimState.GuardBranches) return; // the whole run under the switch (check.ps1's second pass): the last option is a copy
        var state = new SimState { Weight = 0.5 };
        var copy = state.Branch(last: false);
        Assert.NotSame(state, copy);
        Assert.Same(state, state.Branch(last: true));
        Assert.Same(state, state.AsFarAsItGot());
    }

    [Fact]
    public void UnderTheGuardTheStateBeforeTheRollIsSpent()
    {
        using var guard = SimState.Guarding();
        var state = new SimState { Weight = 0.5, Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 10 } } };
        var first = state.Branch(last: false);
        var last = state.Branch(last: true);
        Assert.NotSame(state, last);
        Assert.Equal(0.5, last.Weight);
        Assert.Equal(10, last.Enemy(id: 1)!.Hp);
        // A read of it as the state before the roll: a copy, a key or a branch of it fails; its weight is no number; it's lost its players and enemies.
        Assert.Throws<InvalidOperationException>(() => state.Clone());
        Assert.Throws<InvalidOperationException>(() => state.Key());
        Assert.Throws<InvalidOperationException>(() => state.Branch(last: false));
        Assert.True(double.IsNaN(state.Weight));
        Assert.Null(state.Enemies);
        // A search stopped part-way through it keeps its last option as far as it got (BranchSet.Each at the work cap).
        Assert.Same(last, state.AsFarAsItGot());
        Assert.NotSame(first, last);
    }

    /// <summary>Four enemies, you and a teammate with Beacon of Hope and Juggernaut: each gain shares block, and each share hits a random enemy.</summary>
    private static SimState Beacon()
    {
        var state = new SimState();
        for (var i = 0; i < 3; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 30, Hits = new() { 20 } });
        state.You.BeaconOfHope = true;
        state.You.Juggernaut = 3;
        state.You.Plating = 4;
        state.Teammates.Add(new SimPlayer { Hp = 80, HandCount = -1, BeaconOfHope = true, Juggernaut = 2, Plating = 3 });
        return state;
    }

    private static string Outcome(SimOutcome outcome) => string.Join(" ", outcome.Branches
        .Select(branch => $"{branch.Weight:0.######}:{string.Join(",", branch.Enemies.Select(enemy => enemy.Hp))}:{branch.You.Block}/{branch.Teammates[0].Block}")
        .Order(StringComparer.Ordinal));

    [Fact]
    public void BeaconOfHopesGivesWithJuggernautsRollsAreTheSameUnderTheGuard()
    {
        // The gives of Beacon of Hope (SimEngine.ShareBlock) asked whether each player takes part of the state it started from after an earlier give's
        // Juggernaut hit had rolled and handed it to its last option; now each branch asks its own as the gives come (the game's query runs as its
        // loop goes). And a block gain's log read the state after its Juggernaut roll (SimEngine.BlockOnce). The guard holds both.
        var plain = Outcome(SimEngine.Run(Beacon()));
        string guarded;
        using (SimState.Guarding()) guarded = Outcome(SimEngine.Run(Beacon()));
        Assert.Equal(plain, guarded);
        Assert.Contains(' ', plain); // the hits roll: more than one outcome
    }

    [Fact]
    public void AKeptTeammateKeyThatIsntItsKeyAnyMoreFails()
    {
        var state = new SimState { Work = new SimWork() };
        state.Teammates.Add(new SimPlayer { Hp = 40 });
        var branch = state.Clone(); // the teammates are shared now: their keys are kept
        var key = branch.Key();
        // A shared copy changed in place, past SimState.MutableTeammate: the kept key is stale.
        branch.Teammates[0].Hp = 10;
        if (!SimState.GuardBranches) Assert.Equal(key, branch.Key()); // without the guard: the stale key, unseen
        using var guard = SimState.Guarding();
        Assert.Throws<InvalidOperationException>(() => branch.Key());
    }
}
#endif
