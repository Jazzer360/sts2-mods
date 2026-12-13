using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The moves of the enemies whose rules a projection reads (decision #309: SimEngine.Rolled), rolled as your turn starts in the fight's order, each one's
/// next move what a later one's rules can ask (decision #411: SimEnemy.NextMoveId), and its moves so far what its rules count.
/// </summary>
public class ProjectionRollTests
{
    private static SimEnemy Enemy(int id, string? nextMove = null) => new() { Id = id, Name = $"E{id}", Monster = $"E{id}", Hp = 50, NextMoveId = nextMove };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static ProjectedMove Quiet(string id) => new(id) { Actions = Array.Empty<SimAction>() };

    /// <summary>Rules that made WAIT last and go on to <paramref name="next"/>, with these nodes and each move doing nothing.</summary>
    private static ProjectedRules Rules(string next, params MoveNode[] nodes)
    {
        var all = nodes.Append(new MoveNodeMove("WAIT", FollowUp: next)).ToDictionary(node => node.Id);
        var moves = all.Values.OfType<MoveNodeMove>().ToDictionary(node => node.Id, node => Quiet(node.Id));
        return new ProjectedRules(new MoveGraph(all, InitialId: "WAIT"), Current: "WAIT", CurrentFollowUp: null, Log: new[] { "WAIT" }, moves);
    }

    /// <summary>Rules that make BIG while another creature on its side is to make BITE next (SimCounted.SideNextMove), else SMALL.</summary>
    private static ProjectedRules WatchingForBites()
    {
        var biting = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "BITE", ExcludingItself = true };
        return Rules("CHECK",
            new MoveNodeConditional("CHECK", new[] { ("BIG", (bool?)null), ("SMALL", (bool?)null) }) { Conditions = new SimCondition?[] { biting, new NotCondition(biting) } },
            new MoveNodeMove("BIG", FollowUp: "CHECK"), new MoveNodeMove("SMALL", FollowUp: "CHECK"));
    }

    private static string Moves(Projection projection, int enemyId) =>
        string.Join(" | ", projection.ForecastOf(enemyId)!.Select(turn => string.Join(", ", turn.Moves.Select(move => move.Chance < 1 ? $"{move.Move} {move.Chance:0.##}" : move.Move))));

    [Fact]
    public void TheEnemiesRollInTheFightsOrderEachReadingTheMovesRolledBeforeIt()
    {
        // The first enemy rolls BITE (its next move was REST); the second, after it, reads BITE: BIG. The rules given in the other order change nothing.
        var biter = Rules("BITE", new MoveNodeMove("BITE", FollowUp: "BITE"));
        var rules = new Dictionary<int, ProjectedRules> { [1] = WatchingForBites(), [0] = biter };
        var projection = SimEngine.Project(Fight(Enemy(id: 0, nextMove: "REST"), Enemy(id: 1)), Array.Empty<IReadOnlyList<ProjectedChoice>>(), rules);
        Assert.StartsWith("BIG", Moves(projection, enemyId: 1));
    }

    [Fact]
    public void AForecastMoveOfAnEnemyWhoseRulesArentReadIsItsNextMove()
    {
        // The first enemy's rules aren't read: its forecast BITE is its next move as the second rolls after it.
        var bite = new ProjectedChoice(EnemyId: 0, new[] { (Quiet("BITE"), 1.0) });
        var projection = SimEngine.Project(Fight(Enemy(id: 0, nextMove: "REST"), Enemy(id: 1)), new IReadOnlyList<ProjectedChoice>[] { new[] { bite } },
            new Dictionary<int, ProjectedRules> { [1] = WatchingForBites() });
        Assert.StartsWith("BIG", Moves(projection, enemyId: 1));
    }

    [Fact]
    public void ARollTheRulesCantMakeLeavesNoNextMoveAndIsntAskedAbout()
    {
        // The first enemy's rules lead to a state they don't have: no roll, its next move none (not the BITE it had), so the second's roll, asking it,
        // isn't known. The first's isn't a roll the board or an earlier roll left unknown (Projection.UnknownRolls): its rules can't say.
        var lost = Rules("GONE");
        var projection = SimEngine.Project(Fight(Enemy(id: 0, nextMove: "BITE"), Enemy(id: 1)), Array.Empty<IReadOnlyList<ProjectedChoice>>(),
            new Dictionary<int, ProjectedRules> { [0] = lost, [1] = WatchingForBites() });
        Assert.Equal("", Moves(projection, enemyId: 1));
        Assert.False(projection.FirstRollUnknown(enemyId: 0));
    }

    [Fact]
    public void ARolledMoveCountsAmongItsMovesSoFar()
    {
        // BITE, then a pick of BITE (which can't repeat) or REST: after BITE the pick can only be REST, certain, then open again.
        var rules = Rules("BITE",
            new MoveNodeMove("BITE", FollowUp: "PICK"),
            new MoveNodeRandom("PICK", new[] { new RandomBranch("BITE", MoveRepeat.CannotRepeat, MaxTimes: 0, Cooldown: 0, Weight: 1), new RandomBranch("REST", MoveRepeat.CanRepeatForever, MaxTimes: 0, Cooldown: 0, Weight: 1) }),
            new MoveNodeMove("REST", FollowUp: "PICK"));
        var projection = SimEngine.Project(Fight(Enemy(id: 0)), Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = rules });
        Assert.Equal("BITE | REST | BITE 0.5, REST 0.5", Moves(projection, enemyId: 0));
    }
}
