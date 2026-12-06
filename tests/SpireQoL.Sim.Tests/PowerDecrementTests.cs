using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// PowerCmd.Decrement as the game runs it (decision #633): PowerCmd.ModifyAmount of the power by -1 with no applier. Hook.BeforePowerAmountChanged, the
/// offset through Hook.ModifyPowerAmountReceived (Artifact takes one that lands as a debuff), the amount set (below 0 for a power whose AllowNegative is
/// set), Hook.AfterPowerAmountChanged's listeners told of the -1, then PowerCmd.Remove once ShouldRemoveDueToAmount says so (at exactly 0 for a power
/// that can go below 0, at 0 or less for any other). Before, the simulator took any power at 1 or less off and told no listener.
/// </summary>
public class PowerDecrementTests
{
    private static readonly PowerId HearsPowerChanges = new(ReadModelsFile.HearsPowerChanges.Name);

    private static SimState Board()
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        return state;
    }

    [Fact]
    public void APowerThatCanGoBelowZeroKeepsGoingDown()
    {
        // FocusPower.AllowNegative: ModifyAmount sets -3, and ShouldRemoveDueToAmount keeps it (only exactly 0 takes it off). The orbs read it live:
        // a Lightning's 3 and 8 at -3 Focus are 0 (Math.Max(value + Amount, 0)) and 5.
        var state = Board();
        state.You.OrbCapacity = 3;
        state.You.Focus = -2;
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 1, Evoke = 6 } };
        var after = Assert.Single(SimEngine.DecrementPower(state, Who.You, PowerId.Focus));
        Assert.Equal(-3, after.You.Focus);
        Assert.True(after.You.Powers.Has(PowerId.Focus));
        Assert.Equal((0, 5), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
    }

    [Fact]
    public void APositivePowerDecrementedToZeroGoes()
    {
        // Weak (no AllowNegative) at 1 and Strength (AllowNegative) at 1 both reach 0 and go; Weak at 2 stays at 1.
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Weak, 1).With(PowerId.Strength, 1).With(PowerId.Vulnerable, 2);
        foreach (var power in new[] { PowerId.Weak, PowerId.Strength, PowerId.Vulnerable }) Assert.Single(SimEngine.DecrementPower(state, Who.You, power));
        Assert.False(state.You.Powers.Has(PowerId.Weak));
        Assert.False(state.You.Powers.Has(PowerId.Strength));
        Assert.Equal(1, state.You.Powers[PowerId.Vulnerable]);
    }

    [Fact]
    public void AListenerHearsADecrement()
    {
        // Hook.AfterPowerAmountChanged(power, -1, applier: null): a listener on any change hears it (3 block), as it would an application.
        var state = Board();
        state.You.Powers = state.You.Powers.With(PowerId.Weak, 2).With(HearsPowerChanges, 1);
        var after = Assert.Single(SimEngine.DecrementPower(state, Who.You, PowerId.Weak));
        Assert.Equal(1, after.You.Powers[PowerId.Weak]);
        Assert.Equal(3, after.You.Block);
        // Where hooks can't branch (a card play's count: Burst's), it's heard on the state given; inside a hit, once the hit is over.
        var here = Board();
        here.You.Powers = here.You.Powers.With(PowerId.Weak, 1).With(HearsPowerChanges, 1);
        SimEngine.DecrementPowerHere(here, Who.You, PowerId.Weak);
        Assert.False(here.You.Powers.Has(PowerId.Weak));
        Assert.Equal(3, here.You.Block);
        var inHit = Board();
        inHit.You.Powers = inHit.You.Powers.With(PowerId.Weak, 2).With(HearsPowerChanges, 1);
        SimEngine.DecrementPowerInHit(inHit, Who.You, PowerId.Weak);
        Assert.Equal(0, inHit.You.Block);
        var drained = Assert.Single(SimEngine.DrainPending(inHit));
        Assert.Equal(3, drained.You.Block);
    }

    [Fact]
    public void ArtifactTakesAShrinksDecrement()
    {
        // ShrinkPower.AllowNegative with a Debuff type: -1 of it is a debuff (GetTypeForAmount), so ArtifactPower.TryModifyPowerAmountReceived on the
        // same creature takes it to 0 and its AfterModifyingPowerAmountReceived decrements Artifact. The Shrink stays at 2, the Artifact goes, and no
        // listener hears a change of 0.
        var state = Board();
        state.MutableEnemy(0)!.Powers = state.Enemy(0)!.Powers.With(PowerId.Shrink, 2).With(PowerId.Artifact, 1).With(HearsPowerChanges, 1);
        var after = Assert.Single(SimEngine.DecrementPower(state, id: 0, PowerId.Shrink));
        Assert.Equal(2, after.Enemy(0)!.Powers[PowerId.Shrink]);
        Assert.False(after.Enemy(0)!.Powers.Has(PowerId.Artifact));
        // Artifact's own decrement (1 to 0) was heard: 3 block for the Artifact, none for the Shrink.
        Assert.Equal(3, after.Enemy(0)!.Block);
    }
}
