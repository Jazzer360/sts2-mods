using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The Intent Forecast's later turns follow the enemies' HP through the enemy turn ending yours now (decision #571), on a dev review's board (2026-12-04,
/// report 549760: "projected THRASH_MOVE, the game rolled TERROR_MOVE (turn 4)"): the Terror Eel at 77 of 150 after Pinpoint, with Shriek 75, Poison 13,
/// Weak 3 and Vigor 6, its Crash on screen. Its poison tick at its own turn's start took it to 64, and ShriekPower.AfterDamageReceived stunned it
/// (CreatureCmd.Stun(Owner, ((TerrorEel)Owner.Monster).TerrorState.StateId)): its Crash became the stunned move, and its next roll starts at Terror
/// (TerrorEel's TerrorState), not the Thrash its Crash leads to. The projection followed no HP, so the tick left it at 77 and it rolled Thrash.
/// </summary>
public class ProjectedStunTests
{
    private const int Eel = 1;

    /// <summary>TerrorEel.GenerateMoveStateMachine: Crash and Thrash in turn, the stun's move leading to Terror, Terror to Crash.</summary>
    private static readonly MoveGraph Graph = new(new Dictionary<string, MoveNode>
    {
        ["CRASH_MOVE"] = new MoveNodeMove("CRASH_MOVE", FollowUp: "THRASH_MOVE"),
        ["THRASH_MOVE"] = new MoveNodeMove("THRASH_MOVE", FollowUp: "CRASH_MOVE"),
        ["STUN_MOVE"] = new MoveNodeMove("STUN_MOVE", FollowUp: "TERROR_MOVE"),
        ["TERROR_MOVE"] = new MoveNodeMove("TERROR_MOVE", FollowUp: "CRASH_MOVE"),
    }, InitialId: "CRASH_MOVE");

    private static readonly string[] MovesSoFar = { "THRASH_MOVE", "THRASH_MOVE", "CRASH_MOVE" };

    private static ProjectedMove Attack(string id, int damage, int hits) => new(id)
    {
        Intent = Enumerable.Repeat(new IntentHit(Base: damage), hits).ToList(),
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: hits) },
        OnlyAttacks = true,
    };

    private static ProjectedRules Rules() => new(Graph, "CRASH_MOVE", "THRASH_MOVE", MovesSoFar, new Dictionary<string, ProjectedMove>
    {
        ["CRASH_MOVE"] = Attack("CRASH_MOVE", damage: 18, hits: 1),
        ["THRASH_MOVE"] = Attack("THRASH_MOVE", damage: 4, hits: 3),
        ["TERROR_MOVE"] = new ProjectedMove("TERROR_MOVE") { Actions = Array.Empty<SimAction>() },
    });

    /// <summary>The report's board as your turn ended: the eel at <paramref name="hp"/> with <paramref name="poison"/> Poison.</summary>
    private static SimState Board(int hp, int poison)
    {
        var eel = new SimEnemy
        {
            Id = Eel, Name = "TerrorEel", Monster = "TerrorEel", Hp = hp, MaxHp = 150, Hits = { 18 }, Intent = new List<IntentHit> { new(Base: 18) }, IntendsToAttack = true,
            Rules = new SimMoveRules(Graph, "CRASH_MOVE", MovesSoFar, new HashSet<string> { "CRASH_MOVE", "THRASH_MOVE" })
            {
                States = new Dictionary<string, string> { ["TerrorState"] = "TERROR_MOVE" },
            },
        };
        eel.Powers = eel.Powers.With(PowerId.Shriek, amount: 75).With(PowerId.Weak, amount: 3).With(PowerId.Poison, amount: poison).With(PowerId.Vigor, amount: 6);
        var state = new SimState { TurnNumber = 3, RoundNumber = 3, Enemies = { eel } };
        state.You.Hp = 34;
        state.You.MaxHp = 70;
        state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 1);
        return state;
    }

    private static Projection Project(SimState state) =>
        SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [Eel] = Rules() });

    private static string[] Moves(Projection projection) => projection.ForecastOf(Eel)!.Select(turn => string.Join(" or ", turn.Moves.Select(option => option.Move))).ToArray();

    [Fact]
    public void ThePoisonTickAtItsTurnsStartStunsItAndItsNextMoveIsTerror()
    {
        // 77 less its 13 tick is 64, at or below Shriek's 75: stunned for its turn, its next move Terror's, then Crash and Thrash in turn.
        var projection = Project(Board(hp: 77, poison: 13));
        Assert.Equal(new[] { "TERROR_MOVE", "CRASH_MOVE", "THRASH_MOVE" }, Moves(projection).Take(3));
    }

    [Fact]
    public void ATickThatLeavesItAboveShriekLeavesItsMovesAsTheyGo()
    {
        // 77 less 1 is 76, above 75: its Crash, then Thrash.
        var projection = Project(Board(hp: 77, poison: 1));
        Assert.Equal("THRASH_MOVE", Moves(projection)[0]);
    }

    [Fact]
    public void ATickThatWouldKillItIsntFollowed()
    {
        // A projection works out no death (decision #308): a tick that takes it to 0 leaves its HP as it was (80, above Shriek's 75), and its moves
        // go on as before.
        var projection = Project(Board(hp: 80, poison: 90));
        Assert.Equal("THRASH_MOVE", Moves(projection)[0]);
    }

    [Fact]
    public void LaterTurnsFollowNoOnesHp()
    {
        // Past the coming enemy turn: the tick of its next turn (12 from 76) doesn't count, as what you'd play then isn't known.
        var projection = Project(Board(hp: 77, poison: 1));
        Assert.Equal(new[] { "THRASH_MOVE", "CRASH_MOVE" }, Moves(projection).Take(2));
        var later = Project(Board(hp: 88, poison: 12)); // 76 after this tick, 65 after the next (not followed): no stun
        Assert.Equal(new[] { "THRASH_MOVE", "CRASH_MOVE" }, Moves(later).Take(2));
    }
}
