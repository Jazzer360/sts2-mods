using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Creature.ClearBlock as a side's turn starts (decision #706; decompile v0.114.0, main the same): `Hook.ShouldClearBlock(CombatState, this, out preventer)`
/// asks the listeners in order (CombatState.IterateHookListeners: a creature's powers, then its player's relics) until one says no, and that one alone is
/// told `Hook.AfterPreventingBlockClear(preventer, creature)`. Read from their code: Blur (`ShouldClearBlock`: no for its owner; `AfterPreventingBlockClear`:
/// `this != preventer` returns, else Flash), Sturdy Clamp (no for its owner's creature; then `this != preventer || creature != Owner.Creature` returns,
/// else a block over 10 loses `block - 10` by CreatureCmd.LoseBlock, and any block flashes). SimEngine.KeepsBlock asks and tells them.
/// </summary>
public class BlockClearPreventerTests
{
    private static SimState Fight(int block)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40, Hits = new() { 6 } } } };
        state.You.Block = block;
        state.Teammates.Add(new SimPlayer { Hp = 70, Block = block });
        return state;
    }

    [Fact]
    public void SturdyClampKeepsTenOfYourBlock()
    {
        var state = Fight(block: 25);
        state.You.Relics = state.You.Relics.With(RelicId.SturdyClamp, amount: 0);
        Assert.True(SimEngine.KeepsBlock(state, Who.You));
        Assert.Equal(10, state.You.Block);
        Assert.Null(state.Unmodelled);
    }

    [Fact]
    public void SturdyClampKeepsABlockOfTenOrLessWhole()
    {
        foreach (var block in new[] { 0, 7, 10 })
        {
            var state = Fight(block);
            state.You.Relics = state.You.Relics.With(RelicId.SturdyClamp, amount: 0);
            Assert.True(SimEngine.KeepsBlock(state, Who.You));
            Assert.Equal(block, state.You.Block);
        }
    }

    [Fact]
    public void SturdyClampKeepsNoTeammatesBlock()
    {
        // ShouldClearBlock says yes for any creature but its owner's: a teammate's block is cleared (the caller clears it), theirs as it was here.
        var state = Fight(block: 25);
        state.You.Relics = state.You.Relics.With(RelicId.SturdyClamp, amount: 0);
        Assert.False(SimEngine.KeepsBlock(state, Who.Teammate(teammateIndex: 0)));
        Assert.Equal(25, state.Teammates[0].Block);
        Assert.Equal(25, state.You.Block);
    }

    [Fact]
    public void BlurKeepsAllYourBlock()
    {
        var state = Fight(block: 25);
        state.You.Powers = PowerSet.Empty.With(PowerId.Blur, amount: 1);
        Assert.True(SimEngine.KeepsBlock(state, Who.You));
        Assert.Equal(25, state.You.Block);
        Assert.False(SimEngine.KeepsBlock(state, Who.Teammate(teammateIndex: 0)));
    }

    [Fact]
    public void OnlyTheFirstThatKeepsItIsTold()
    {
        // Blur, a power, is asked before Sturdy Clamp, a relic: Blur keeps the block and alone hears AfterPreventingBlockClear, so all 25 stay.
        var state = Fight(block: 25);
        state.You.Powers = PowerSet.Empty.With(PowerId.Blur, amount: 1);
        state.You.Relics = state.You.Relics.With(RelicId.SturdyClamp, amount: 0);
        Assert.True(SimEngine.KeepsBlock(state, Who.You));
        Assert.Equal(25, state.You.Block);
    }

    [Fact]
    public void NoneKeepsItWithNoListener()
    {
        var state = Fight(block: 25);
        Assert.False(SimEngine.KeepsBlock(state, Who.You));
        Assert.False(SimEngine.KeepsBlock(state, creature: 0));
    }
}
