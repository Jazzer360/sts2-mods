using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your turn's end in a projection's later turns (decision #51's hooks, run by SimEngine.Project's EndOfTurn for each forecast turn, as
/// CombatManager ends the players' side): what your orbs, relics and powers do there reaches the enemies' turn that follows and the rolls after it.
/// A Lightning orb's passive (LightningOrb.BeforeTurnEndOrbTrigger) and Parrying Shield's hit (ParryingShield.AfterSideTurnEnd, your block at least its
/// Block, Plating's block gained before it: PlatingPower.BeforeSideTurnEndEarly) on a lone enemy, whose own code answers the damage: a Slumbering
/// Beetle's stack taken (SlumberPower.AfterDamageReceived), a burrowed Tunneler's block broken and its stun (BurrowedPower.AfterBlockBroken,
/// CreatureCmd.Stun(Owner, StillDizzyMove, "BITE_MOVE")). The same on both branches.
/// </summary>
public class ProjectionTurnEndTests
{
    private static ProjectedMove Attack(string id, int damage) => new(id)
    {
        Intent = new[] { new IntentHit(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    private static string Moves(Projection projection) =>
        string.Join(" | ", projection.ForecastOf(enemyId: 0)!.Select(turn => string.Join(", ", turn.Moves.Select(move => move.Move))));

    private static void WithLightning(SimState state, int passive)
    {
        state.You.Orbs = new List<SimOrb> { new() { Kind = OrbKind.Lightning, Passive = passive, Evoke = 8 } };
        state.You.OrbCapacity = 1;
    }

    /// <summary>Tunneler.GenerateMoveStateMachine: Bite, Burrow, then From Below on and on; its stun's Dizzy leads to Bite. From Below on screen.</summary>
    private static ProjectedRules TunnelerRules()
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["BITE_MOVE"] = new MoveNodeMove("BITE_MOVE", FollowUp: "BURROW_MOVE"),
            ["BURROW_MOVE"] = new MoveNodeMove("BURROW_MOVE", FollowUp: "FROM_BELOW_MOVE"),
            ["FROM_BELOW_MOVE"] = new MoveNodeMove("FROM_BELOW_MOVE", FollowUp: "FROM_BELOW_MOVE"),
            ["DIZZY_MOVE"] = new MoveNodeMove("DIZZY_MOVE", FollowUp: "BITE_MOVE"),
        }, InitialId: "BITE_MOVE");
        var moves = new Dictionary<string, ProjectedMove>
        {
            ["BITE_MOVE"] = Attack("BITE_MOVE", damage: 13),
            ["BURROW_MOVE"] = new("BURROW_MOVE") { Actions = new SimAction[] { new MovePowerAction(PowerId.Burrowed, Amount: 1, To: new[] { 0 }, Debuff: false), new MoveBlockAction(Amount: 32, To: new[] { 0 }) } },
            ["FROM_BELOW_MOVE"] = Attack("FROM_BELOW_MOVE", damage: 24),
        };
        return new ProjectedRules(graph, Current: "FROM_BELOW_MOVE", CurrentFollowUp: null, Log: new[] { "BITE_MOVE", "BURROW_MOVE", "FROM_BELOW_MOVE" }, moves);
    }

    /// <summary>A Tunneler burrowed with <paramref name="block"/> block (Burrowed keeps it as its turn starts), its From Below on screen; you with a Lightning orb of 3.</summary>
    private static SimState Burrowed(int block)
    {
        var rules = TunnelerRules();
        var tunneler = new SimEnemy
        {
            Id = 0, Name = "Tunneler", Monster = "Tunneler", Hp = 87, Block = block, Hits = { 24 }, Intent = new List<IntentHit> { new(Base: 24) }, IntendsToAttack = true,
            Powers = PowerSet.Empty.With(PowerId.Burrowed, amount: 1),
            Rules = new SimMoveRules(rules.Graph, rules.Current, rules.Log, new HashSet<string> { "BITE_MOVE", "FROM_BELOW_MOVE" }),
        };
        var state = new SimState { TurnNumber = 3, RoundNumber = 3, Enemies = { tunneler } };
        state.You.Hp = 80;
        WithLightning(state, passive: 3);
        return state;
    }

    private static Projection Project(SimState state, ProjectedRules rules) =>
        SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = rules });

    [Fact]
    public void ALightningOrbBreakingABurrowedBlockAsALaterTurnEndsStunsItThere()
    {
        // 5 block: this turn's Lightning leaves 2, and the next turn's end breaks it, after its From Below was rolled: it's stunned (Dizzy, then Bite), so
        // that From Below doesn't land (unknown, its intent as your turn starts 24), and it bites and burrows after.
        var projection = Project(Burrowed(block: 5), TunnelerRules());
        Assert.Equal("FROM_BELOW_MOVE | BITE_MOVE | BURROW_MOVE", Moves(projection));
        var below = projection.Of(turn: 0, enemyId: 0, move: "FROM_BELOW_MOVE")!;
        Assert.Equal("it doesn't make its move", below.Unknown);
        Assert.Equal(new[] { 24 }, below.AtYourTurnStart);
        Assert.Equal(new[] { 13 }, projection.Of(turn: 1, enemyId: 0, move: "BITE_MOVE")!.Lands);
        // 8 block: each turn's end takes 3, so it holds through the next turn's end and breaks at the one after.
        projection = Project(Burrowed(block: 8), TunnelerRules());
        Assert.Equal("FROM_BELOW_MOVE | FROM_BELOW_MOVE | BITE_MOVE", Moves(projection));
        Assert.Equal(new[] { 24 }, projection.Of(turn: 0, enemyId: 0, move: "FROM_BELOW_MOVE")!.Lands);
        Assert.Equal("it doesn't make its move", projection.Of(turn: 1, enemyId: 0, move: "FROM_BELOW_MOVE")!.Unknown);
    }

    /// <summary>A Slumbering Beetle with <paramref name="slumber"/> Slumber, snoring on screen: its move rules as the game builds them, Roll Out hitting for 16.</summary>
    private static (SimState State, ProjectedRules Rules) Beetle(int slumber)
    {
        var beetle = new SimEnemy { Id = 0, Name = "Slumbering Beetle", Monster = "SlumberingBeetle", Hp = 86, Powers = PowerSet.Empty.With(PowerId.Slumber, slumber) };
        WakeTabParityTests.WithSleeperRules(beetle);
        var rules = beetle.Rules!;
        var moves = new Dictionary<string, ProjectedMove> { ["SNORE_MOVE"] = new("SNORE_MOVE") { Actions = Array.Empty<SimAction>() }, ["ROLL_OUT_MOVE"] = Attack("ROLL_OUT_MOVE", damage: 16) };
        var state = new SimState { TurnNumber = 2, RoundNumber = 2, Enemies = { beetle } };
        state.You.Hp = 80;
        return (state, new ProjectedRules(rules.Graph, rules.Current, "SNORE_NEXT", rules.Log, moves));
    }

    [Theory]
    [InlineData(4, "SNORE_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE")]
    [InlineData(5, "SNORE_MOVE | SNORE_MOVE | ROLL_OUT_MOVE")]
    public void ALightningOrbTakesASleepersStackAsEachLaterTurnEnds(int slumber, string moves)
    {
        // Each of your turns' ends takes a stack and each of the enemies' another: 4 is gone as the next enemy turn ends (it rolls Roll Out after one
        // more snore), 5 as the next turn's end after that (its stun's Roll Out); without the orb's later hits it would snore a turn longer.
        var (state, rules) = Beetle(slumber);
        WithLightning(state, passive: 3);
        var projection = Project(state, rules);
        Assert.Equal(moves, Moves(projection));
        Assert.Empty(projection.UnknownRolls);
    }

    [Theory]
    [InlineData(11, "SNORE_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE")]
    [InlineData(10, "SNORE_MOVE | SNORE_MOVE | ROLL_OUT_MOVE")]
    public void ParryingShieldHitsAsALaterTurnEndsOnlyWhilePlatingsBlockReachesIt(int plating, string moves)
    {
        // Plating's block as each of your turns ends (cleared as the next starts, Plating one less: PlatingPower.AfterSideTurnStart), then Parrying Shield's
        // 6 where it's at least 10: 11 Plating hits this turn and the next (10 left), taking two stacks of 4 before the enemies' turn ends twice; 10
        // Plating hits this turn only (9 left: 9 block), so the beetle snores a turn longer.
        var (state, rules) = Beetle(slumber: 4);
        state.You.Powers = state.You.Powers.With(PowerId.Plating, amount: plating);
        state.WithRelic(Who.You, RelicId.ParryingShield, "Block", value: 10);
        state.WithRelic(Who.You, RelicId.ParryingShield, "Damage", value: 6);
        var projection = Project(state, rules);
        Assert.Equal(moves, Moves(projection));
        Assert.Empty(projection.UnknownRolls);
    }

    [Fact]
    public void ASleeperWokenAsALaterTurnEndsHasNoHitsToLoseInItsSnore()
    {
        // 3 Slumber: this turn's end takes one, the enemies' one, and the next turn's end the last: it wakes stunned after its Snore was rolled, then
        // rolls Roll Out. A Snore hits nothing, so the stun takes no hits from it: its row is known (nothing lands), never "it doesn't make its move".
        var (state, rules) = Beetle(slumber: 3);
        WithLightning(state, passive: 3);
        var projection = Project(state, rules);
        Assert.Equal("SNORE_MOVE | ROLL_OUT_MOVE | ROLL_OUT_MOVE", Moves(projection));
        var snore = projection.Of(turn: 0, enemyId: 0, move: "SNORE_MOVE")!;
        Assert.Null(snore.Unknown);
        Assert.Empty(snore.Lands!);
    }
}
