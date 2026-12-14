using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A creature that joins holds a next move whose MoveState.CanTransitionAway the adapter reads as CreatureCmd.Add leaves it (decision #830): on the
/// players' turn its first move, which CombatManager.AfterCreatureAdded rolls as it joins (SimSpawn.RolledCanTransitionAway); on the enemies' turn
/// the move a new monster holds before its first roll (SimSpawn.UnrolledCanTransitionAway). A stun on it then asks that (decision #829:
/// SimEngine.StunTakes): exact where it's read, unknown where it isn't.
/// </summary>
public class JoiningStunTests
{
    /// <summary>A Phrog Parasite at 8 HP whose Infested adds four Wrigglers as it dies (each an HP of its own: one branch), their first move's flag <paramref name="rolled"/>.</summary>
    private static SimState Board(bool? rolled, bool? unrolled = true)
    {
        var parasite = new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasite", Hp = 8, MaxHp = 66, Hits = { 3 }, IntendsToAttack = true, CanTransitionAway = true,
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 4),
            Spawns = Enumerable.Range(18, 4).Select(hp => new SimSpawn("Wriggler", new[] { hp })
            {
                Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true, RolledCanTransitionAway = rolled, UnrolledCanTransitionAway = unrolled,
            }).ToList(),
        };
        var state = new SimState { TurnNumber = 2, Enemies = { parasite } };
        state.You.Hp = 40;
        state.You.MaxHp = 70;
        return state;
    }

    /// <summary>A play that kills the Parasite (the first Wriggler joins as enemy 1), then stuns the creature it's played at: that Wriggler.</summary>
    private static SimPlay KillThenStun() => new()
    {
        Name = "Strike", IsAttack = true, TargetId = 1,
        Body = { Attack(baseDamage: 8) with { TargetId = 0 }, new StunTargetAction() },
    };

    [Fact]
    public void ACreatureJoiningOnYourTurnHoldsItsFirstMovesFlag()
    {
        var branch = Assert.Single(SimEngine.Run(Board(rolled: true), Play(Card("Strike"), target: 0, plays: 1, Attack(baseDamage: 8))).Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.True(branch.Enemy(id: 1)!.CanTransitionAway);
    }

    [Fact]
    public void AStunOnACreatureThatJoinedTakesWhereItsFirstMoveCanTransitionAway()
    {
        var branch = Assert.Single(SimEngine.Run(Board(rolled: true), KillThenStun()).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.True(branch.Enemy(id: 1)!.Stunned);
    }

    [Fact]
    public void AStunOnACreatureThatJoinedChangesNothingWhereItsFirstMoveMustBeMadeFirst()
    {
        // No monster's first move is one it must make once first today (SpawnTests.EveryMonstersNextMoveAsItJoinsIsRead): the rule as the game has it.
        var branch = Assert.Single(SimEngine.Run(Board(rolled: false), KillThenStun()).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(id: 1)!.Stunned);
    }

    [Fact]
    public void AStunOnACreatureThatJoinedIsUnknownWhereItsFirstMoveIsntRead()
    {
        var branch = Assert.Single(SimEngine.Run(Board(rolled: null), KillThenStun()).Branches);
        Assert.Equal(SimEngine.StunNotKnown("Wriggler"), branch.Unmodelled);
    }

    [Fact]
    public void ACreatureJoiningOnTheEnemiesTurnHoldsTheMoveBeforeItsFirstRoll()
    {
        // CombatManager.AfterCreatureAdded rolls its move only on the players' turn: on the enemies' it keeps a new monster's NextMove until your turn starts.
        var spawn = new SimSpawn("Wriggler", new[] { 20 }) { RolledCanTransitionAway = false, UnrolledCanTransitionAway = true };
        var players = new SimState();
        Assert.False(SimEngine.JoinsCanTransitionAway(players, spawn));
        var enemies = new SimState { EnemyTurnNow = true };
        Assert.True(SimEngine.JoinsCanTransitionAway(enemies, spawn));
    }
}
