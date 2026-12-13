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
    public void AStunGainedAfterItsMoveTakesItsNextTurn()
    {
        // Your Thorns hits it back during its Crash: 77 less 3 is 74, at or below Shriek's 75, so it's stunned after its move. The game's STUNNED move
        // then can't transition away before it's made (MonsterMoveStateMachine.FindNextMoveState, MoveState.MustPerformOnceBeforeTransitioning): your
        // next turn's intent is the stun, and Terror comes the turn after. The stun was spent with the turn, so the forecast showed Terror, Crash and
        // Thrash, a turn early. The stunned turn is none of its rules' moves, which the forecast doesn't draw: it ends before it (decision #647).
        var state = Board(hp: 77, poison: 0);
        state.Enemies[0].Powers = state.Enemies[0].Powers.Without(PowerId.Poison);
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 3);
        Assert.Empty(Moves(Project(state)));
        // Thorns that leave it above Shriek: its moves as they go.
        state.You.Powers = state.You.Powers.With(PowerId.Thorns, amount: 1);
        Assert.Equal(new[] { "THRASH_MOVE", "CRASH_MOVE", "THRASH_MOVE" }, Moves(Project(state)).Take(3));
    }

    private const int Bug = 2;

    /// <summary>
    /// A monster whose Slam stuns itself (CreatureCmd.Stun(base.Creature, DizzyMove), as Bowlbug Rock's Headbutt does when off balance), Slam
    /// following itself: its Dizzy (DizzyMove, a stun's intent, going on to Slam) is the move of its own the stun is (decision #586).
    /// </summary>
    private static readonly MoveGraph SlamGraph = new(new Dictionary<string, MoveNode>
    {
        ["SLAM_MOVE"] = new MoveNodeMove("SLAM_MOVE", FollowUp: "SLAM_MOVE"),
        ["DIZZY_MOVE"] = new MoveNodeMove("DIZZY_MOVE", FollowUp: "SLAM_MOVE"),
    }, InitialId: "SLAM_MOVE");

    private static Projection SlamProjection(string? stunnedAs)
    {
        var slam = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveStunAction(stunnedAs) };
        var bug = new SimEnemy
        {
            Id = Bug, Name = "Slammer", Monster = "Slammer", Hp = 40, MaxHp = 40, Hits = { 6 }, Intent = new List<IntentHit> { new(Base: 6) }, IntendsToAttack = true, Move = slam,
            Rules = new SimMoveRules(SlamGraph, "SLAM_MOVE", new[] { "SLAM_MOVE" }, new HashSet<string> { "SLAM_MOVE" }),
        };
        var state = new SimState { TurnNumber = 1, RoundNumber = 1, Enemies = { bug } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        var rules = new ProjectedRules(SlamGraph, "SLAM_MOVE", "SLAM_MOVE", new[] { "SLAM_MOVE" }, new Dictionary<string, ProjectedMove>
        {
            ["SLAM_MOVE"] = new("SLAM_MOVE") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = slam },
            ["DIZZY_MOVE"] = new("DIZZY_MOVE") { Actions = Array.Empty<SimAction>() },
        });
        return SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [Bug] = rules });
    }

    [Fact]
    public void AStunAnEnemyGivesItselfInItsMoveIsItsNextTurn()
    {
        // The game: Slam stuns it during the enemy turn, so its next move is the STUNNED one (its Dizzy's code), then the Slam the stun goes on to.
        // Read as its own Dizzy, the forecast shows Dizzy, then Slam; with the stun spent at the turn's end it showed Slam three times.
        var moves = SlamProjection(stunnedAs: "DIZZY_MOVE").ForecastOf(Bug)!.Select(turn => string.Join(" or ", turn.Moves.Select(option => option.Move))).ToArray();
        Assert.Equal(new[] { "DIZZY_MOVE", "SLAM_MOVE", "DIZZY_MOVE" }, moves);
        // A stun none of its own moves is: the forecast ends before the stunned turn.
        Assert.Empty(SlamProjection(stunnedAs: null).ForecastOf(Bug)!);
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

    private const string OffBalance = "Monster.Slammer.IsOffBalance";

    [Fact]
    public void AStunnedMoveOfItsOwnRolledIsMadeWithItsCode()
    {
        // Bowlbug Rock's way (decisions #586, #647): Slam stuns itself while it's off balance, into its own Dizzy, whose code puts it back on balance. The
        // Dizzy rolled in the stun's place is made as that move, its stun spent with it, so its code runs: on balance, the Slams after it don't stun it
        // (Dizzy, Slam, Slam). Were the stun left on it, its Dizzy turn would make the stun's own code (nothing), still off balance: Dizzy again.
        var offBalance = new CountCondition(SimCounted.MonsterState, SimCompare.Greater, Than: 0) { Field = OffBalance };
        var slam = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new WhenAction(offBalance, new SimAction[] { new MoveStunAction("DIZZY_MOVE") }) };
        var dizzy = new SimAction[] { new MoveStoreAction(OffBalance, Amount: 0) };
        var bug = new SimEnemy
        {
            Id = Bug, Name = "Slammer", Monster = "Slammer", Hp = 40, MaxHp = 40, Hits = { 6 }, Intent = new List<IntentHit> { new(Base: 6) }, IntendsToAttack = true, Move = slam,
            Fields = NamedCounts.Empty.With(OffBalance, 1),
            Rules = new SimMoveRules(SlamGraph, "SLAM_MOVE", new[] { "SLAM_MOVE" }, new HashSet<string> { "SLAM_MOVE" }),
        };
        var state = new SimState { TurnNumber = 1, RoundNumber = 1, Enemies = { bug } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        var rules = new ProjectedRules(SlamGraph, "SLAM_MOVE", "SLAM_MOVE", new[] { "SLAM_MOVE" }, new Dictionary<string, ProjectedMove>
        {
            ["SLAM_MOVE"] = new("SLAM_MOVE") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = slam },
            ["DIZZY_MOVE"] = new("DIZZY_MOVE") { Actions = dizzy },
        });
        var projection = SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [Bug] = rules });
        Assert.Equal(new[] { "DIZZY_MOVE", "SLAM_MOVE", "SLAM_MOVE" }, projection.ForecastOf(Bug)!.Select(turn => string.Join(" or ", turn.Moves.Select(option => option.Move))));
        Assert.Equal(new[] { 6 }, projection.Of(turn: 1, Bug, move: "SLAM_MOVE")!.Lands);
    }
}
