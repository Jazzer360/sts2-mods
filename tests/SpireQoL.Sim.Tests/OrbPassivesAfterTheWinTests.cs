using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The orb passives at the players' turn's end once an earlier one has won the fight (decision #514), checked on both branches' code (the same bodies):
/// OrbQueue.BeforeTurnEnd goes through every orb, asking only whether its owner's combat state is gone, and CombatManager.DoTurnEnd runs each player's
/// orb passives before it asks whether the fight is ending. So a later orb's passive, and a later player's, still run after a kill; nothing they do
/// reaches a prediction: every hook reaches no one (Hook.IterateCombatHookListeners: ShouldSkipCombatEffect, so no trigger count changes and no one is
/// told), CreatureCmd.GainBlock returns (Frost), Lightning and Glass find no hittable enemy, and Dark and Glass change only their own values. The simulator
/// runs a player's later orbs (their commands guarded as the game's are) and leaves a later player's out, the same for what it follows.
/// </summary>
public class OrbPassivesAfterTheWinTests
{
    private static SimOrb Lightning() => new() { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 };
    private static SimOrb Frost() => new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 };

    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 3, Hits = new() { 10 } } } };
        state.You.Hp = 40;
        state.You.Orbs = new() { Lightning(), Frost() };
        state.You.OrbCapacity = 3;
        return state;
    }

    [Fact]
    public void AFrostAfterALightningsKillGainsNoBlock()
    {
        var outcome = SimEngine.Run(Board());
        Assert.False(outcome.AnyUnmodelled);
        var branch = Assert.Single(outcome.Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        // CreatureCmd.GainBlock returns once the fight is over or ending: the Frost's passive runs and gains nothing.
        Assert.Equal(0, branch.You.Block);
    }

    [Fact]
    public void ATeammatesOrbsAfterYourKillChangeNothing()
    {
        // Your Lightning wins the fight; your teammate's DoTurnEnd still runs their orb passives (no check before them), whose Frost gains nothing and whose
        // Lightning finds no one to hit: their block and HP are as they were.
        var state = Board();
        state.You.Orbs = new() { Lightning() };
        state.Teammates.Add(new SimPlayer { Hp = 30, MaxHp = 40, HandCount = -1, Orbs = new() { Frost(), Lightning() }, OrbCapacity = 3 });
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.AnyUnmodelled);
        var branch = Assert.Single(outcome.Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.Equal(0, branch.Teammates[0].Block);
        Assert.Equal(30, branch.Teammates[0].Hp);
    }
}
