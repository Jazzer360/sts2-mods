using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The forecast check's hold of a turn's end that an extra turn follows (decision #912): what the players had lost before it (SimState.TakenBeforeExtraTurn),
/// your block and the enemies, in one branch that had the extra turn. The enemy turn the simulator runs after it is no part of it.
/// </summary>
public class ExtraTurnCheckTests
{
    /// <summary>An attacker for 10 against you with Extra Turn, Constrict 3 on you (ConstrictPower.AfterSideTurnEnd).</summary>
    private static SimState Board(int extraTurns = 1)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 40, Hits = { 10 }, IntendsToAttack = true } } };
        state.You.Hp = state.You.MaxHp = 50;
        state.You.Powers = PowerSet.Empty.With(PowerId.ExtraTurn, amount: extraTurns).With(PowerId.Constrict, amount: 3);
        return state;
    }

    private static TurnEndCame Came(int taken, int block = 0, int hp = 40, int through = 0, (int Taken, int OstyTaken)? teammate = null) =>
        new(teammate == null ? new (int Taken, int OstyTaken)?[] { (taken, 0) } : new[] { (taken, 0), teammate }, block, new[] { (1, "E1", hp, through) });

    [Fact]
    public void WhatYouLostBeforeTheExtraTurnIsKeptApartFromTheEnemyTurnAfterIt()
    {
        var branch = Assert.Single(SimEngine.Run(Board()).Branches);
        Assert.Equal((3, 0), Assert.Single(branch.TakenBeforeExtraTurn!));
        Assert.Equal(13, branch.Taken); // Constrict's 3, then the attack simulated after it
        Assert.Null(Assert.Single(SimEngine.Run(Board(extraTurns: 0)).Branches).TakenBeforeExtraTurn);
    }

    [Fact]
    public void TheTurnsEndIsHeldToTheBranchThatHadTheExtraTurn()
    {
        var branches = SimEngine.Run(Board()).Branches;
        Assert.Null(ExtraTurnCheck.Differs(branches, Came(taken: 3)));
        Assert.Equal("HP lost before the extra turn: forecast 3, actual 13", ExtraTurnCheck.Differs(branches, Came(taken: 13)));
        Assert.StartsWith("end-of-turn block before the extra turn", ExtraTurnCheck.Differs(branches, Came(taken: 3, block: 4)), StringComparison.Ordinal);
        Assert.StartsWith("enemy HP before the extra turn", ExtraTurnCheck.Differs(branches, Came(taken: 3, hp: 35)), StringComparison.Ordinal);
        Assert.StartsWith("hits through block before the extra turn", ExtraTurnCheck.Differs(branches, Came(taken: 3, through: 1)), StringComparison.Ordinal);
    }

    [Fact]
    public void ATeammatesLossIsHeldAndADeadPlayersIsNot()
    {
        var state = Board();
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.Constrict, amount: 5) });
        var branches = SimEngine.Run(state).Branches;
        Assert.Null(ExtraTurnCheck.Differs(branches, Came(taken: 3, teammate: (5, 0))));
        Assert.Equal("teammate HP lost before the extra turn: forecast 5, actual 0", ExtraTurnCheck.Differs(branches, Came(taken: 3, teammate: (0, 0))));
        Assert.Null(ExtraTurnCheck.Differs(branches, new TurnEndCame(new (int Taken, int OstyTaken)?[] { (3, 0), null }, BlockGained: 0, new[] { (1, "E1", 40, 0) })));
    }

    [Fact]
    public void WhatHappenedIsOneBranchWhole()
    {
        // Two enemies, a random one hit as the turn ends: each branch hits one of them, never neither and never both.
        SimState Hit(int id)
        {
            var state = Board();
            state.Enemies.Add(new SimEnemy { Id = 2, Name = "E2", Hp = 40 });
            state.TakenBeforeExtraTurn = new[] { (0, 0) };
            foreach (var enemy in state.Enemies) enemy.HpAtTurnEnd = enemy.Id == id ? 34 : 40;
            foreach (var enemy in state.Enemies) enemy.UnblockedAtTurnEnd = enemy.Id == id ? 1 : 0;
            return state;
        }
        var branches = new[] { Hit(id: 1), Hit(id: 2) };
        static TurnEndCame Ends(int first, int second) => new(new (int Taken, int OstyTaken)?[] { (0, 0) }, BlockGained: 0,
            new[] { (1, "E1", first, first < 40 ? 1 : 0), (2, "E2", second, second < 40 ? 1 : 0) });
        Assert.Null(ExtraTurnCheck.Differs(branches, Ends(first: 40, second: 34)));
        Assert.Null(ExtraTurnCheck.Differs(branches, Ends(first: 34, second: 40)));
        Assert.EndsWith("(nor is it any of the 1 other branches)", ExtraTurnCheck.Differs(branches, Ends(first: 34, second: 34)), StringComparison.Ordinal);
        // A branch with no extra turn isn't what came.
        branches[1].TakenBeforeExtraTurn = null;
        Assert.NotNull(ExtraTurnCheck.Differs(branches, Ends(first: 40, second: 34)));
    }
}
