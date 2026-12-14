using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The queue of what a hit or a death raised (decision #835: SimState.Pending, SimEngine.Raise, SimEngine.DrainPending), held where the mutation run
/// of round 235 found its rules unheld: which card events raised in a row are one entry, and the pass of enemies' deaths going on once the creatures
/// a death in it adds have joined.
/// </summary>
public class PendingQueueTests
{
    private static PendingEvent[] Events(SimState state) => state.Pending.OfType<PendingEvent>().ToArray();

    [Fact]
    public void TheSameEventRaisedAgainFromTheSameSourceIsOneEntry()
    {
        var state = new SimState();
        SimEngine.Raise(state, CardEvent.Drawn, Who.You, count: 1, source: RelicId.GremlinHorn.Name);
        SimEngine.Raise(state, CardEvent.Drawn, Who.You, count: 2, source: RelicId.GremlinHorn.Name);
        var drawn = Assert.Single(Events(state));
        Assert.Equal(3, drawn.Count);
    }

    [Fact]
    public void TheSameEventFromAnotherSourceOrWithAnotherAmountIsAnEntryOfItsOwn()
    {
        // Each source keeps its own entry, so its tab counts what it gave (decision #132); an amount the game's log carries (a stars gain's) stays apart.
        var sources = new SimState();
        SimEngine.Raise(sources, CardEvent.Drawn, Who.You, source: RelicId.GremlinHorn.Name);
        SimEngine.Raise(sources, CardEvent.Drawn, Who.You, source: PowerId.Speedster.Name);
        Assert.Equal(new[] { RelicId.GremlinHorn.Name, PowerId.Speedster.Name }, Events(sources).Select(raised => raised.Source));
        var amounts = new SimState();
        SimEngine.Raise(amounts, CardEvent.StarsGained, Who.You, amount: 2);
        SimEngine.Raise(amounts, CardEvent.StarsGained, Who.You, amount: 3);
        SimEngine.Raise(amounts, CardEvent.StarsGained, Who.You, amount: 3);
        Assert.Equal(new int?[] { 2, 3 }, Events(amounts).Select(raised => raised.Amount));
        Assert.Equal(new[] { 1, 2 }, Events(amounts).Select(raised => raised.Count));
    }

    [Fact]
    public void ThePassOfDeathsGoesOnOnceTheCreaturesADeathInItAddsHaveJoined()
    {
        // The Phrog Parasite and another enemy dead in one hit, you with Gremlin Horn: the Parasite's death is told, Infested raising its four Wrigglers,
        // and the pass waits for them (PendingDeaths after them); once they've joined, the other enemy's death is told in the same drain, its horn's energy
        // given there, and nothing is left waiting.
        var parasite = new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 0, MaxHp = 66, StartedAlive = true,
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 4),
            Spawns = Enumerable.Range(18, 4).Select(hp => new SimSpawn("Wriggler", new[] { hp }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true }).ToList(),
        };
        var other = Enemy(id: 1, hp: 0);
        other.StartedAlive = true;
        var state = new SimState { TurnNumber = 4, Enemies = { parasite, other } };
        state.You.Hp = 32;
        state.You.MaxHp = 70;
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, 0);
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Energy"] = 1;
        state.Vars[$"{Who.You}:{RelicId.GremlinHorn}:Cards"] = 0;
        SimEngine.AllyDeaths(state, mainDiedBefore: false);
        Assert.True(state.Enemy(id: 0)!.DeathHandled);
        Assert.False(state.Enemy(id: 1)!.DeathHandled);
        Assert.IsType<PendingDeaths>(state.Pending[^1]);
        var after = Assert.Single(SimEngine.DrainPending(state));
        Assert.True(after.Enemy(id: 1)!.DeathHandled);
        Assert.Equal(4, after.Enemies.Count(enemy => enemy.Alive));
        Assert.Equal(2, after.You.Energy);
        Assert.Equal(0, after.DamagesRunning);
        Assert.False(after.HasPending);
    }
}
