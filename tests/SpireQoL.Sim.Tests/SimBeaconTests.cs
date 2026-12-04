using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Beacon of Hope (decompile v0.114.0, main the same: BeaconOfHopePower.AfterBlockGained, read from its code: decision #559): half of each block its
/// owner gains on the players' side goes to every other living player, through their own block gain (CreatureCmd.GainBlock, Unpowered). A teammate's
/// end-of-turn block (Plating, Orichalcum, Frost) shares too.
/// </summary>
public class SimBeaconTests
{
    [Fact]
    public void ATeammatesEndOfTurnBlockSharesHalfWithYou()
    {
        // Their Plating 6 at end of turn: 3 to you, before the enemy's 10.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        state.Teammates.Add(new SimPlayer { Hp = 40, Plating = 6 }.WithBeaconOfHope());
        Assert.Equal(7, SimEngine.Run(state).TakenMax);
    }

    [Fact]
    public void ATeammatesFrostSharesToo()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        var player = new SimPlayer { Hp = 40, OrbCapacity = 3 }.WithBeaconOfHope();
        player.Orbs.Add(new SimOrb { Kind = OrbKind.Frost, Passive = 4, Evoke = 5 });
        state.Teammates.Add(player);
        Assert.Equal(8, SimEngine.Run(state).TakenMax); // 4 Frost for them, 2 for you
    }

    [Fact]
    public void BlockGainedOnTheEnemiesSideIsntShared()
    {
        // `CombatState.CurrentSide != Owner.Side`: its owner's block on the enemies' turn (an enemy's hit sets nothing off here, so a block the
        // enemies' turn start gives: none in the simulator) stays theirs. As the players' turn ends it's still their side: Plating shares.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        state.Teammates.Add(new SimPlayer { Hp = 40 }.WithBeaconOfHope());
        var model = SimModels.Get(PowerId.BeaconOfHope.Name)!;
        state.EnemyTurnNow = true;
        var shared = model.AfterBlockGained(state.Clone(), owner: Who.Teammate(teammateIndex: 0), gainer: Who.Teammate(teammateIndex: 0), amount: 8, card: null).Single();
        Assert.Equal(0, shared.You.Block);
        state.EnemyTurnNow = false;
        shared = model.AfterBlockGained(state.Clone(), owner: Who.Teammate(teammateIndex: 0), gainer: Who.Teammate(teammateIndex: 0), amount: 8, card: null).Single();
        Assert.Equal(4, shared.You.Block);
    }

    [Fact]
    public void ItsShareIsABlockGainThatSetsOffTheReceiversHooks()
    {
        // The share goes through CreatureCmd.GainBlock for you: your Juggernaut hits on it. Their Plating 6: 3 to you, your Juggernaut 4 on the
        // only enemy.
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        state.You.Juggernaut = 4;
        state.Teammates.Add(new SimPlayer { Hp = 40, Plating = 6 }.WithBeaconOfHope());
        var outcome = SimEngine.Run(state);
        Assert.All(outcome.Branches, branch => Assert.Equal(46, branch.Enemies[0].Hp));
    }
}

/// <summary>Beacon of Hope on a player, after the powers set so far (the game's listener order is the order its powers came).</summary>
internal static class BeaconOfHopeBoards
{
    public static SimPlayer WithBeaconOfHope(this SimPlayer player)
    {
        player.Powers = player.Powers.With(PowerId.BeaconOfHope, 1);
        return player;
    }
}
