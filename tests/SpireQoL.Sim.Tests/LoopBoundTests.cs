using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A read counter loop's bound (decision #756): for (int i = 0; i &lt; base.Amount; i++) compares i with base.Amount each time round, so a round that
/// changes the amount changes how many rounds there are (a Simpleton card Simpleton's pick plays gives it one more); a bound kept in a local before the
/// loop (Poison's num2) is the local's. RepeatStep.BoundEachRound says which, read from the code (the catalog's LoopBoundScanTests holds every read
/// loop whose body can change its bound to it).
/// </summary>
public class LoopBoundTests
{
    private static readonly PowerId SpendsWhileLooping = new(ReadModelsFile.SpendsWhileLooping.Name);
    private static readonly PowerId SpendsAsKept = new(ReadModelsFile.SpendsAsKept.Name);
    private static readonly PowerId GrowsWhileLooping = new(ReadModelsFile.GrowsWhileLooping.Name);

    private static SimState Board(PowerId power, int amount)
    {
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 30 });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(power, amount);
        return state;
    }

    private static SimState Phase(SimState state, PowerId power) =>
        Assert.Single(SimModels.Get(power.Name)!.AfterAutoPostPlayPhaseEntered(state, owner: Who.You, player: Who.You));

    [Fact]
    public void ABoundReadLiveIsReadBeforeEachRound()
    {
        // At 3: round 0 (0 < 3) gains 1 and spends one, round 1 (1 < 2) the same, round 2 (2 < 1) doesn't run: 2 block, 1 left.
        var after = Phase(Board(SpendsWhileLooping, amount: 3), SpendsWhileLooping);
        Assert.Equal(2, after.You.Block);
        Assert.Equal(1, after.You.Powers[SpendsWhileLooping]);
    }

    [Fact]
    public void ABoundKeptInALocalIsWorkedOutAsTheLoopStarts()
    {
        // At 3: three rounds whatever they spend: 3 block, the power spent.
        var after = Phase(Board(SpendsAsKept, amount: 3), SpendsAsKept);
        Assert.Equal(3, after.You.Block);
        Assert.False(after.You.Powers.Has(SpendsAsKept));
    }

    [Fact]
    public void ALoopThatKeepsRaisingItsBoundIsUnknownPastTheRoundsFollowed()
    {
        // Each round adds one to its own bound: the game's loop never ends; the simulator follows its rounds up to its limit, then says it can't.
        var after = Phase(Board(GrowsWhileLooping, amount: 1), GrowsWhileLooping);
        Assert.Equal(ReadModel.LoopPastItsRounds, after.Unmodelled);
        Assert.True(after.You.Powers[GrowsWhileLooping] > 50);
    }
}
