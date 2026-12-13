using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The engine's rules on creatures that the cards and powers reading them lean on: a power summed over a creature's living opponents, a pet's death
/// with no listener keeping it, what a creature lacks of its max HP, an HP that's a roll, and a number a power on a pet keeps.
/// </summary>
public class CreatureRuleTests
{
    [Fact]
    public void AnEnemysOpponentsAreTheLivingPlayersAndTheirLivingPets()
    {
        // Sum(Where(GetOpponentsOf(enemy), c => c.IsAlive), GetPowerAmount): you 1, your Osty 2, your Wuppy 4; a teammate at 0 HP (8) and their
        // dead Osty kept in the fight (16) aren't alive.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 30) } };
        state.You.Hp = 20;
        state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 1);
        state.You.WithOsty(hp: 5).OstyPowers = state.You.OstyPowers.With(PowerId.Strength, amount: 2);
        state.You.WithWuppy(hp: 3).WuppyPowers = state.You.WuppyPowers.With(PowerId.Strength, amount: 4);
        var teammate = new SimPlayer { Hp = 0, MaxHp = 40 };
        teammate.Powers = teammate.Powers.With(PowerId.Strength, amount: 8);
        teammate.WithOsty(hp: 0).OstyPowers = teammate.OstyPowers.With(PowerId.Strength, amount: 16);
        state.Teammates.Add(teammate);
        Assert.Equal(7, SimEngine.OpponentsPowerAmount(state, creature: 0, PowerId.Strength));
    }

    [Fact]
    public void AnOstyNoListenerKeepsLeavesTheFight()
    {
        // Osty without Die For You killed while your Wuppy's Loyalty listens: its ShouldCreatureBeRemovedFromCombatAfterDeath keeps its own Wuppy
        // only, so Osty leaves (a summon adds a new one).
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 30) } };
        state.You.Hp = 20;
        state.You.WithOsty(hp: 4).OstyPowers = NamedSet<PowerId>.Empty;
        state.You.WithWuppy(hp: 3);
        SimEngine.KillPet(state, Who.YourOsty);
        Assert.Equal(0, state.You.OstyHp);
        Assert.False(state.You.OstyShields);
    }

    [Theory]
    [InlineData(30, 10)]
    [InlineData(-5, 40)]
    public void WhatAnEnemyLacksOfItsMaxHpCountsADeadOnesHpAsZero(int hp, int lacks)
    {
        // MoveHealAction.ToMax: MaxHp less CurrentHp, which the game keeps at 0 for a dead one (the simulator keeps the overkill).
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = hp, MaxHp = 40 } } };
        Assert.Equal(lacks, SimEngine.LacksOfMax(state, creature: 0));
    }

    [Fact]
    public void WhatAPlayerLacksOfTheirMaxHpCountsTheirHpAsAtLeastZero()
    {
        var state = new SimState();
        state.You.MaxHp = 40;
        state.You.Hp = -3;
        Assert.Equal(40, SimEngine.LacksOfMax(state, Who.You));
    }

    [Fact]
    public void ADeadEnemysHpIsntARollAnyMore()
    {
        // A creature whose HP was a roll is known once it's dead (its HP 0), and the first reason the simulation is unknown stays its reason.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 0, HpRolled = true } } };
        Assert.False(SimEngine.HpRollRead(state, state.Enemies[0], "a heal changes it"));
        Assert.Null(state.Unmodelled);
        state.Enemies[0].Hp = 12;
        state.Unmodelled = "an earlier reason";
        Assert.True(SimEngine.HpRollRead(state, state.Enemies[0], "a heal changes it"));
        Assert.Equal("an earlier reason", state.Unmodelled);
    }

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(2, null, true)]
    [InlineData(0, 3, true)]
    public void ANumberAPowerOnAPetKeepsMakesTheSimulationUnknown(int amount, int? data, bool unknown)
    {
        // A pet keeps no fields (FieldsOf: none): one set to anything but none is a number the simulator would drop, so the simulation is unknown.
        var state = new SimState();
        state.You.WithOsty(hp: 5);
        SimEngine.SetFields(state, Who.YourOsty, NamedCounts.Empty.With("Count", amount, data));
        Assert.Equal(unknown, state.Unmodelled != null);
    }
}
