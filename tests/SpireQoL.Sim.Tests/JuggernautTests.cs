using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Juggernaut read from its code (decompile v0.114.0, main the same: JuggernautPower.AfterBlockGained, decision #559): on a block gain of its owner of
/// more than 0, a random hittable enemy takes its Amount through CreatureCmd.Damage (Unpowered, its owner dealing), so the hit goes through the damage
/// pipeline; and the block gain is CreatureCmd.GainBlock's, which does nothing once the fight is ending.
/// </summary>
public class JuggernautTests
{
    private static SimState Board(int enemyHp)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = enemyHp, Hits = new() { 6 } } } };
        state.You.Hp = 50;
        state.You.Juggernaut = 5;
        return state;
    }

    [Fact]
    public void ItsHitGoesThroughTheDamagePipeline()
    {
        // IntangiblePower.ModifyDamageCap: 1 for any damage to its owner; the engine's rule dealt Juggernaut's 5 whatever the target had.
        var state = Board(enemyHp: 30);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Intangible, 1);
        var outcome = SimEngine.Run(state, new SimPlay { Name = "Defend", BlockAmount = 5, BlockGains = 1 });
        Assert.All(outcome.Branches, branch => Assert.Equal(29, branch.Enemies[0].Hp));
    }

    [Fact]
    public void AnOrbsBlockSetsItOff()
    {
        // Frost's passive as your turn ends is OrbCmd's CreatureCmd.GainBlock: Juggernaut hits on it.
        var state = Board(enemyHp: 30);
        state.You.OrbCapacity = 1;
        state.You.Orbs = new List<SimOrb> { new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } };
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(25, branch.Enemies[0].Hp));
    }

    [Fact]
    public void NoBlockGainOfNothing()
    {
        // `!(amount <= 0m)`: a gain of 0 (the hook is still told of it) sets nothing off.
        var state = Board(enemyHp: 30);
        var model = SimModels.Get(PowerId.Juggernaut.Name)!;
        var after = model.AfterBlockGained(state.Clone(), owner: Who.You, gainer: Who.You, amount: 0, card: null).Single();
        Assert.Equal(30, after.Enemies[0].Hp);
        after = model.AfterBlockGained(state.Clone(), owner: Who.You, gainer: Who.Teammate(teammateIndex: 0), amount: 4, card: null).Single();
        Assert.Equal(30, after.Enemies[0].Hp); // `creature == base.Owner`: another player's block isn't its owner's
    }

    [Fact]
    public void NoBlockOnceItsHitWonTheFight()
    {
        // A card gaining 4 block twice: the first gain's hit kills the only enemy (3 HP), and CombatManager.IsOverOrEnding stops the second.
        var state = Board(enemyHp: 3);
        var outcome = SimEngine.Run(state, new SimPlay { Name = "Defend", BlockAmount = 4, BlockGains = 2 });
        Assert.All(outcome.Branches, branch =>
        {
            Assert.False(branch.Enemies[0].Alive);
            Assert.Equal(4, branch.You.Block);
        });
    }
}
