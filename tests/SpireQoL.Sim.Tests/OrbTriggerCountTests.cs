using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// OrbModel.TriggerPassive (both branches): Hook.ModifyOrbPassiveTriggerCount asks every listener's term in turn and keeps the ones whose term changed the
/// count (num != num2: modifyingModels), then Hook.AfterModifyingOrbPassiveTriggerCount tells only those, then the passive goes off that many times. A
/// listener whose term leaves an orb's count as it was isn't told for that orb. Gold-Plated Cables, the one listener in the game, only flashes there;
/// the tests' own relic (ReadModelsFile.BlocksForFrontOrb) gives 3 block when told, so the telling shows.
/// </summary>
public class OrbTriggerCountTests
{
    private static readonly RelicId BlocksForFrontOrb = new(ReadModelsFile.BlocksForFrontOrb.Name);

    private static SimOrb Frost() => new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 };

    [Fact]
    public void OnlyTheOrbWhoseCountTheTermChangedIsTold()
    {
        // Three Frost orbs: the front one goes off twice (2 + 2), the others once each (2, 2), and the relic is told once, for the front one (3): 11
        // block as the enemy turn comes. Told for every orb, it would be 17; for the two whose count it left, 14; for none, 8.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.OrbCapacity = 3;
        state.You.Orbs = new List<SimOrb> { Frost(), Frost(), Frost() };
        state.You.Relics = state.You.Relics.With(BlocksForFrontOrb, amount: 0);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(11, branch.BlockAtEnemyTurn);
    }
}
