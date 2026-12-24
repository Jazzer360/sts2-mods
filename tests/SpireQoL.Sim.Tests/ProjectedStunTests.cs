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
            CanTransitionAway = true,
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

    [Theory]
    [InlineData(77, false)] // 74 after Mercury Hourglass: at or below Shriek's 75
    [InlineData(80, true)]
    public void DamageAsYourNextTurnStartsStunsItInPlaceOfTheMoveItRolled(int hp, bool movesOn)
    {
        // Decision #937: it rolls its Thrash as your turn starts, then the relic's 3 (MercuryHourglass.AfterPlayerTurnStart) sets Shriek off: its intent is the
        // stun's, which the forecast doesn't draw, and never the Thrash.
        var state = Board(hp: hp, poison: 0);
        state.You.Relics = state.You.Relics.With(RelicId.MercuryHourglass, amount: 0);
        state.Vars[$"{Who.You}:{RelicId.MercuryHourglass}:Damage"] = 3;
        var projection = Project(state);
        Assert.Equal(movesOn ? "THRASH_MOVE" : null, projection.Shown(Eel).Count > 0 ? projection.Shown(Eel)[0].Moves.Single().Move : null);
    }

    [Fact]
    public void ARolledHpDamagedAsYourNextTurnStartsLeavesTheMoveItRolled()
    {
        // An HP a roll set isn't followed through your turn's start (decision #937): the relic's 3 leaves its intent known, no `?`.
        var state = Board(hp: 77, poison: 0);
        state.Enemies[0].HpRolled = true;
        state.You.Relics = state.You.Relics.With(RelicId.MercuryHourglass, amount: 0);
        state.Vars[$"{Who.You}:{RelicId.MercuryHourglass}:Damage"] = 3;
        var projection = Project(state);
        Assert.Equal("THRASH_MOVE", projection.Shown(Eel)[0].Moves.Single().Move);
    }

    [Theory]
    [InlineData(nameof(PowerId.Flutter), 1, null)] // Last().GetNextState: the rolls go on from its last move (decision #930)
    [InlineData(nameof(PowerId.Shriek), 200, "TERROR_MOVE")]
    public void AStunsNextMoveIsTheOneItsCodeNames(string power, int amount, string? next)
    {
        var state = Board(hp: 100, poison: 0);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Shriek, amount: 0).With(power == nameof(PowerId.Flutter) ? PowerId.Flutter : PowerId.Shriek, amount);
        var play = new SimPlay
        {
            Name = "Strike", IsAttack = true, HandCard = 7, HandDelta = -1, TargetId = Eel,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack), Who.You, Eel, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [Eel] = 6 }, Fixed = true }) },
        };
        var stunned = Assert.Single(ThePlay.Leaves(state, play)).Enemies[0];
        Assert.True(stunned.Stunned);
        Assert.Equal(next, stunned.NextAfterStun);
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

    private const int Bug = 2, Jabber = 6;

    /// <summary>
    /// A monster whose Slam stuns itself (CreatureCmd.Stun(base.Creature, DizzyMove), as Bowlbug Rock's Headbutt does when off balance), Slam
    /// following itself: its Dizzy (DizzyMove, a stun's intent, going on to Slam) is the move of its own the stun is (decision #586).
    /// </summary>
    private static readonly MoveGraph SlamGraph = new(new Dictionary<string, MoveNode>
    {
        ["SLAM_MOVE"] = new MoveNodeMove("SLAM_MOVE", FollowUp: "SLAM_MOVE"),
        ["DIZZY_MOVE"] = new MoveNodeMove("DIZZY_MOVE", FollowUp: "SLAM_MOVE"),
    }, InitialId: "SLAM_MOVE");

    /// <summary>
    /// The Slammer's projection; <paramref name="withAJabber"/>: a Jabber after it, whose Jab follows itself, so the projection goes on past a turn the
    /// Slammer has no roll for; <paramref name="withAPicker"/>: a Picker after it whose rules ask the Slammer's next move (PickerOnDizzy).
    /// </summary>
    private static Projection SlamProjection(string? stunnedAs, bool withAJabber = false, bool withAPicker = false)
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
        var rolling = new Dictionary<int, ProjectedRules>();
        if (withAJabber)
        {
            var jabGraph = new MoveGraph(new Dictionary<string, MoveNode> { ["JAB_MOVE"] = new MoveNodeMove("JAB_MOVE", FollowUp: "JAB_MOVE") }, InitialId: "JAB_MOVE");
            var jab = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) };
            state.Enemies.Add(new SimEnemy
            {
                Id = Jabber, Name = "Jabber", Monster = "Jabber", Hp = 30, MaxHp = 30, Hits = { 4 }, Intent = new List<IntentHit> { new(Base: 4) }, IntendsToAttack = true, Move = jab,
                Rules = new SimMoveRules(jabGraph, "JAB_MOVE", new[] { "JAB_MOVE" }, new HashSet<string> { "JAB_MOVE" }),
            });
            rolling[Jabber] = new ProjectedRules(jabGraph, "JAB_MOVE", "JAB_MOVE", new[] { "JAB_MOVE" }, new Dictionary<string, ProjectedMove>
            {
                ["JAB_MOVE"] = new("JAB_MOVE") { Intent = new List<IntentHit> { new(Base: 4) }, Actions = jab },
            });
        }
        if (withAPicker)
        {
            state.Enemies.Add(new SimEnemy { Id = Picker, Name = "Picker", Monster = "Picker", Hp = 20, MaxHp = 20, NextMoveId = "A", CanTransitionAway = true });
            rolling[Picker] = PickerOnDizzy();
        }
        rolling[Bug] = new ProjectedRules(SlamGraph, "SLAM_MOVE", "SLAM_MOVE", new[] { "SLAM_MOVE" }, new Dictionary<string, ProjectedMove>
        {
            ["SLAM_MOVE"] = new("SLAM_MOVE") { Intent = new List<IntentHit> { new(Base: 6) }, Actions = slam },
            ["DIZZY_MOVE"] = new("DIZZY_MOVE") { Actions = Array.Empty<SimAction>() },
        });
        return SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), rolling);
    }

    /// <summary>A Picker's rules: after A, B while no teammate's next move is DIZZY_MOVE, else A; B goes on to A. Its next roll is the pick.</summary>
    private static ProjectedRules PickerOnDizzy()
    {
        var onDizzy = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "DIZZY_MOVE", ExcludingItself = true };
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["A"] = new MoveNodeMove("A", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeConditional("PICK", new List<(string, bool?)> { ("B", null), ("A", null) }) { Conditions = new SimCondition?[] { new NotCondition(onDizzy), new KnownCondition(Holds: true) } },
            ["B"] = new MoveNodeMove("B", FollowUp: "A"),
        }, InitialId: "A");
        var moves = new[] { "A", "B" }.ToDictionary(move => move, move => new ProjectedMove(move) { Actions = Array.Empty<SimAction>() });
        return new ProjectedRules(graph, "A", "PICK", new[] { "A" }, moves);
    }

    [Fact]
    public void AStunnedEnemysNextMoveAsTheTurnRollsIsTheStunnedOne()
    {
        // Decision #832: a stun not yet made is the enemy's next move as its turn rolls (the STUNNED move can't transition away before it's made), and
        // its id is Creature.StunInternal's, whatever code it runs. Read as its own Dizzy (decision #647), the Slammer's turns are Dizzy, Slam, Dizzy, but
        // its next move as the Picker rolls after it is STUNNED each time it's stunned, never DIZZY_MOVE: the Picker takes B, A, then B again, where it
        // took A after Dizzy (its rules answered on the move of its own the forecast draws).
        string[] Picks(Projection projection) => projection.ForecastOf(Picker)!.Select(turn => Assert.Single(turn.Moves).Move).ToArray();
        Assert.Equal(new[] { "B", "A", "B" }, Picks(SlamProjection(stunnedAs: "DIZZY_MOVE", withAPicker: true)));
        // A stun none of its own moves is: its rolls end before the stunned turn, which is its next move all the same (B, where it wasn't known); past
        // it, its next move isn't known, and the Picker's pick after that isn't either.
        Assert.Equal(new[] { "B", "A" }, Picks(SlamProjection(stunnedAs: null, withAPicker: true)));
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
        // It stays over when another enemy's turns go on: the roll after the stunned turn isn't made from where the forecast stopped.
        var withAJabber = SlamProjection(stunnedAs: null, withAJabber: true);
        Assert.Equal(3, withAJabber.ForecastOf(Jabber)!.Count);
        Assert.Empty(withAJabber.ForecastOf(Bug)!);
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

    // An enemy whose move rules aren't read takes the forecast's moves (decision #309: given, each turn's read from the board, the game's lambdas as
    // they answer now), which walk on from the move on screen. A stun gained in the projection breaks that walk: Creature.StunInternal (both branches)
    // makes its next move STUNNED, whose follow-up is the move the stun names or the last it rolled (MonsterMoveStateMachine.StateLog.Last()), so the
    // moves after its stunned one aren't the forecast's. Past its stunned turn they can't be followed without its rules: unknown, with why.
    private const int Roarer = 3, Biter = 4, Picker = 5;

    private static readonly ProjectedMove Roar = new("ROAR_MOVE") { Actions = new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 4, To: new[] { Biter }, Debuff: false) } };

    private static readonly ProjectedMove Bite = Attack("BITE_MOVE", damage: 10, hits: 1);

    /// <summary>
    /// The roarer, whose moves are given, then the biter, given a Bite of 10 each turn: three turns of the roarer's Roar (4 Strength to the biter), or of
    /// <paramref name="roars"/> where given (each turn's choice of the roarer's).
    /// </summary>
    private static Projection GivenProjection(SimEnemy roarer, IReadOnlyDictionary<int, ProjectedRules>? rules = null, SimEnemy? more = null, ProjectedChoice[]? roars = null)
    {
        var biter = new SimEnemy
        {
            Id = Biter, Name = "Biter", Monster = "Biter", Hp = 40, MaxHp = 40, Hits = { 10 }, Intent = new List<IntentHit> { new(Base: 10) }, IntendsToAttack = true,
            Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        };
        var state = new SimState { TurnNumber = 1, RoundNumber = 1, Enemies = { roarer, biter } };
        if (more != null) state.Enemies.Add(more);
        state.You.Hp = 200;
        state.You.MaxHp = 200;
        roars ??= Enumerable.Repeat(new ProjectedChoice(Roarer, new[] { (Roar, 1.0) }), 3).ToArray();
        var turns = roars.Select(roar => (IReadOnlyList<ProjectedChoice>)new[] { roar, new ProjectedChoice(Biter, new[] { (Bite, 1.0) }) }).ToList();
        return SimEngine.Project(state, turns, rules);
    }

    private static SimEnemy RoarerWith(IReadOnlyList<SimAction> move) =>
        new() { Id = Roarer, Name = "Roarer", Monster = "Roarer", Hp = 40, MaxHp = 40, Move = move, CanTransitionAway = true };

    [Fact]
    public void AGivenEnemyStunnedAfterItsMoveMakesNoGivenMoveAfterItsStunnedTurn()
    {
        // Its move on screen stuns itself: its next turn is the STUNNED move (the biter's Bite 10 after it), and the move after that is the one on
        // screen again, not the Roar the forecast gave: the biter's Bite after it isn't known, where it counted the Roar's Strength (14).
        var projection = GivenProjection(RoarerWith(new SimAction[] { new MoveStunAction() }));
        Assert.Equal(new[] { 10 }, projection.Of(turn: 0, Biter, move: "BITE_MOVE")!.Lands);
        var after = projection.Of(turn: 1, Biter, move: "BITE_MOVE")!;
        Assert.Null(after.Lands);
        Assert.NotNull(after.Unknown);
        Assert.Equal(SimEngine.OffItsGivenMoves("Roarer"), projection.Of(turn: 2, Biter, move: "BITE_MOVE")!.Unknown);
    }

    [Fact]
    public void AGivenRandomPickAfterItsStunnedTurnIsntMade()
    {
        // The forecast gave it a random pick after its stunned turn (Roar or Rest, half each): neither is its move, so neither branch is made, and its
        // own moves that turn are unknown with why. Made, the biter's Bite would land 14 or 10, only what's certain counting.
        var rest = new ProjectedMove("REST_MOVE") { Actions = Array.Empty<SimAction>() };
        var roars = new[]
        {
            new ProjectedChoice(Roarer, new[] { (Roar, 1.0) }), new ProjectedChoice(Roarer, new[] { (Roar, 0.5), (rest, 0.5) }),
        };
        var projection = GivenProjection(RoarerWith(new SimAction[] { new MoveStunAction() }), roars: roars);
        Assert.Equal(SimEngine.OffItsGivenMoves("Roarer"), projection.Of(turn: 1, Roarer, move: "ROAR_MOVE")!.Unknown);
        Assert.Equal(SimEngine.OffItsGivenMoves("Roarer"), projection.Of(turn: 1, Roarer, move: "REST_MOVE")!.Unknown);
        Assert.Null(projection.Of(turn: 1, Biter, move: "BITE_MOVE")!.Lands);
    }

    [Fact]
    public void AGivenEnemyStunnedBeforeItsMoveMakesNoGivenMoveAfterIt()
    {
        // Shriek at its poison tick as its turn starts (decision #571): the stun takes its move on screen, and the Roar given for the turn after is the
        // forecast's walk past a move it didn't make.
        var roarer = RoarerWith(Array.Empty<SimAction>());
        roarer.Hp = 77;
        roarer.MaxHp = 150;
        roarer.Powers = roarer.Powers.With(PowerId.Shriek, amount: 75).With(PowerId.Poison, amount: 13);
        var bite = GivenProjection(roarer).Of(turn: 0, Biter, move: "BITE_MOVE")!;
        Assert.Null(bite.Lands);
        Assert.Equal(SimEngine.OffItsGivenMoves("Roarer"), GivenProjection(roarer).Of(turn: 1, Biter, move: "BITE_MOVE")!.Unknown);
        // A tick that leaves it above Shriek: its moves as given, the Roar before the Bite.
        roarer.Powers = roarer.Powers.With(PowerId.Poison, amount: 1);
        Assert.Equal(new[] { 14 }, GivenProjection(roarer).Of(turn: 0, Biter, move: "BITE_MOVE")!.Lands);
    }

    [Fact]
    public void AGivenEnemyStunnedOnTheBoardMakesItsGivenMoves()
    {
        // Stunned as the projection starts: its move on screen is the STUNNED one, which the forecast's walk starts from, so the Roars after it are its.
        var roarer = RoarerWith(Array.Empty<SimAction>());
        (roarer.Stunned, roarer.MoveIsStunned) = (true, true);
        var projection = GivenProjection(roarer);
        Assert.Equal(new[] { 14 }, projection.Of(turn: 0, Biter, move: "BITE_MOVE")!.Lands);
        Assert.Equal(new[] { 18 }, projection.Of(turn: 1, Biter, move: "BITE_MOVE")!.Lands);
    }

    [Fact]
    public void AStunnedGivenEnemysNextMoveIsntItsGivenOne()
    {
        // A rolled enemy after it takes B only while no teammate's next move is Roar, else A (neither answered as its rules were read). The roarer, given
        // Roar, is stunned by its own move on screen: its next move as the turn rolls is the STUNNED one (decision #832: Creature.StunInternal's id,
        // SimEngine.StunnedMoveId), never the Roar the forecast gave it, so the picker takes B, then A (B's follow-up); the roll after that asks the
        // roarer's next move past its stunned turn, off the moves the forecast gave it (decision #827): not known, so its forecast ends there.
        var onRoar = new CountCondition(SimCounted.SideNextMove, SimCompare.Greater, Than: 0) { Move = "ROAR_MOVE", ExcludingItself = true };
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["A"] = new MoveNodeMove("A", FollowUp: "PICK"),
            ["PICK"] = new MoveNodeConditional("PICK", new List<(string, bool?)> { ("B", null), ("A", null) }) { Conditions = new SimCondition?[] { new NotCondition(onRoar), new KnownCondition(Holds: true) } },
            ["B"] = new MoveNodeMove("B", FollowUp: "A"),
        }, InitialId: "A");
        var moves = new[] { "A", "B" }.ToDictionary(move => move, move => new ProjectedMove(move) { Actions = Array.Empty<SimAction>() });
        var rules = new Dictionary<int, ProjectedRules> { [Picker] = new(graph, "A", "PICK", new[] { "A" }, moves) };
        SimEnemy NewPicker() => new() { Id = Picker, Name = "Picker", Monster = "Picker", Hp = 20, NextMoveId = "A" };
        var stunned = GivenProjection(RoarerWith(new SimAction[] { new MoveStunAction() }), rules, NewPicker()).ForecastOf(Picker)!;
        Assert.Equal(new[] { "B", "A" }, stunned.Select(turn => Assert.Single(turn.Moves).Move));
        // Stunned by Shriek at its poison tick before its move on screen, its stunned move made by the turn's roll: its next move is the stun's
        // follow-up, not the Roar the forecast gave it either.
        var shrieking = RoarerWith(Array.Empty<SimAction>());
        (shrieking.Hp, shrieking.MaxHp) = (77, 150);
        shrieking.Powers = shrieking.Powers.With(PowerId.Shriek, amount: 75).With(PowerId.Poison, amount: 13);
        Assert.Empty(GivenProjection(shrieking, rules, NewPicker()).ForecastOf(Picker)!);
        // Not stunned, its next move is its Roar: the picker takes A.
        var given = GivenProjection(RoarerWith(Array.Empty<SimAction>()), rules, NewPicker());
        Assert.Equal("A", Assert.Single(given.ForecastOf(Picker)![0].Moves).Move);
    }
}
