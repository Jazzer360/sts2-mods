using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a roll left apart in a projection that a later roll's rules ask (decision #643: SimEngine.RollDoubts): each enemy's own powers (by amount, and being
/// there at all, whichever branch has it), its fields and HP, and whether the branches agree on who's alive; a later roll whose condition asks one is known
/// neither way, so its enemy's forecast ends before it (Projection.UnknownRolls). A condition that asks none of it, or asks it of another enemy, stands.
/// </summary>
public class ProjectionDoubtsTests
{
    private const string Count = "Monster.Roller.Count";

    private static ProjectedMove Quiet(string id, params SimAction[] actions) => new(id) { Actions = actions };

    /// <summary>The roller (0): WAIT on screen, then BIG where <paramref name="condition"/> holds as each of your turns starts, else SMALL.</summary>
    private static ProjectedRules RollerRules(SimCondition condition)
    {
        var graph = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["WAIT"] = new MoveNodeMove("WAIT", FollowUp: "CHECK"),
            ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("BIG", (bool?)null), ("SMALL", (bool?)null) }) { Conditions = new SimCondition?[] { condition, new NotCondition(condition) } },
            ["BIG"] = new MoveNodeMove("BIG", FollowUp: "CHECK"),
            ["SMALL"] = new MoveNodeMove("SMALL", FollowUp: "CHECK"),
        }, InitialId: "WAIT");
        var moves = new Dictionary<string, ProjectedMove> { ["WAIT"] = Quiet("WAIT"), ["BIG"] = Quiet("BIG"), ["SMALL"] = Quiet("SMALL") };
        return new ProjectedRules(graph, Current: "WAIT", CurrentFollowUp: "CHECK", Log: new[] { "WAIT" }, moves);
    }

    private static SimEnemy Roller() => new() { Id = 0, Name = "Roller", Monster = "Roller", Hp = 40, Move = Array.Empty<SimAction>(), Fields = NamedCounts.Empty.With(Count, 0) };

    private static SimEnemy Picker(int id = 1) => new() { Id = id, Name = $"Picker{id}", Monster = "Picker", Hp = 40, Move = Array.Empty<SimAction>() };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 2, RoundNumber = 2 };
        state.You.Hp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    /// <summary>
    /// The roller rolling on <paramref name="state"/>, the picker (1) choosing at random between MARK (<paramref name="mark"/>) and REST in the next enemy turn
    /// (<paramref name="markFirst"/>: MARK is the first branch), resting after.
    /// </summary>
    private static Projection Project(SimState state, SimCondition condition, SimAction? mark = null, bool markFirst = true)
    {
        var turns = new List<IReadOnlyList<ProjectedChoice>>();
        if (mark != null)
        {
            var options = new[] { (Quiet("MARK", mark), 0.5), (Quiet("REST"), 0.5) };
            if (!markFirst) Array.Reverse(options);
            turns.Add(new[] { new ProjectedChoice(EnemyId: 1, options) });
            turns.Add(new[] { new ProjectedChoice(EnemyId: 1, new[] { (Quiet("REST"), 1.0) }) });
        }
        return SimEngine.Project(state, turns, new Dictionary<int, ProjectedRules> { [0] = RollerRules(condition) });
    }

    private static string Moves(Projection projection) => string.Join(" | ", projection.ForecastOf(enemyId: 0)!.Select(turn => string.Join(", ", turn.Moves.Select(move => move.Move))));

    /// <summary>The roller's first roll stands (before the pick); the one after it is known neither way.</summary>
    private static void Doubted(Projection projection, string first)
    {
        Assert.Equal(first, Moves(projection));
        Assert.Contains(0, projection.UnknownRolls);
    }

    private static void Stands(Projection projection, string moves)
    {
        Assert.Equal(moves, Moves(projection));
        Assert.Empty(projection.UnknownRolls);
    }

    private static CountCondition Holds(PowerId power) => new(SimCounted.MonsterPower, SimCompare.Greater, Than: 0) { Power = power };

    private static MovePowerAction Gives(PowerId power, int to, int amount = 2) => new(power, Amount: amount, To: new[] { to }, Debuff: false);

    [Fact]
    public void APowerAPickGaveTheRollerInOneOutcomeIsDoubtedWhicheverBranchHasIt()
    {
        Doubted(Project(Fight(Roller(), Picker()), Holds(PowerId.Strength), Gives(PowerId.Strength, to: 0), markFirst: true), first: "SMALL");
        Doubted(Project(Fight(Roller(), Picker()), Holds(PowerId.Strength), Gives(PowerId.Strength, to: 0), markFirst: false), first: "SMALL");
    }

    [Fact]
    public void APowersAmountApartIsDoubtedThoughEveryBranchHasIt()
    {
        // The roller has 1 Strength; MARK gives it 2 more: 3 in one outcome, 1 in the other, both holding it.
        var roller = Roller();
        roller.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1);
        Doubted(Project(Fight(roller, Picker()), Holds(PowerId.Strength), Gives(PowerId.Strength, to: 0)), first: "BIG");
    }

    [Fact]
    public void APowerApartOnAnotherEnemyOrAnotherPowerLeavesTheRollKnown()
    {
        // MARK gives the picker its Strength: the roller's own Strength agrees. And a power apart on the roller that its condition doesn't ask.
        Stands(Project(Fight(Roller(), Picker()), Holds(PowerId.Strength), Gives(PowerId.Strength, to: 1)), "SMALL | SMALL | SMALL");
        Stands(Project(Fight(Roller(), Picker()), Holds(PowerId.Dexterity), Gives(PowerId.Strength, to: 0)), "SMALL | SMALL | SMALL");
    }

    [Fact]
    public void ACountOfItsSideHoldingAPowerIsDoubtedWhereAnyEnemysPowerIsApart()
    {
        // Its side's living creatures holding Strength (decision #431's count): the picker's Strength apart changes the count; a count of those holding
        // Dexterity, or of all of them (no one died), doesn't.
        var holding = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Greater, Than: 0) { Power = PowerId.Strength };
        Doubted(Project(Fight(Roller(), Picker()), holding, Gives(PowerId.Strength, to: 1)), first: "SMALL");
        Stands(Project(Fight(Roller(), Picker()), holding with { Power = PowerId.Dexterity }, Gives(PowerId.Strength, to: 1)), "SMALL | SMALL | SMALL");
        Stands(Project(Fight(Roller(), Picker()), new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Greater, Than: 1), Gives(PowerId.Strength, to: 1)), "BIG | BIG | BIG");
    }

    [Theory]
    [InlineData(SimCounted.MonsterCounter)]
    [InlineData(SimCounted.MonsterState)]
    public void AFieldAPickSetOnTheRollerInOneOutcomeIsDoubted(SimCounted counted)
    {
        // MARK sets every Roller's Count to the most of theirs plus one (MoveCounterOfEachAction, decision #416): 1 in one outcome, 0 in the other.
        var setsIt = new MoveCounterOfEachAction("Roller", Count, MostPlus: 1);
        Doubted(Project(Fight(Roller(), Picker()), new CountCondition(counted, SimCompare.Greater, Than: 0) { Field = Count }, setsIt), first: "SMALL");
        // Another field of its stands.
        var roller = Roller();
        roller.Fields = roller.Fields.With("Monster.Roller.Other", 0);
        Stands(Project(Fight(roller, Picker()), new CountCondition(counted, SimCompare.Greater, Than: 0) { Field = "Monster.Roller.Other" }, setsIt), "SMALL | SMALL | SMALL");
    }

    [Fact]
    public void AConditionMadeOfPartsIsDoubtedWhereAnyPartAsksWhatsApart()
    {
        var apart = Holds(PowerId.Strength);
        var known = Holds(PowerId.Dexterity);
        var mark = Gives(PowerId.Strength, to: 0);
        Doubted(Project(Fight(Roller(), Picker()), new NotCondition(apart), mark), first: "BIG");
        Doubted(Project(Fight(Roller(), Picker()), new AllCondition(new SimCondition[] { new NotCondition(known), apart }), mark), first: "SMALL");
        Doubted(Project(Fight(Roller(), Picker()), new AnyCondition(new SimCondition[] { known, apart }), mark), first: "SMALL");
        Stands(Project(Fight(Roller(), Picker()), new AllCondition(new SimCondition[] { new NotCondition(known), new NotCondition(known) }), mark), "BIG | BIG | BIG");
        Stands(Project(Fight(Roller(), Picker()), new AnyCondition(new SimCondition[] { known, known }), mark), "SMALL | SMALL | SMALL");
    }

    /// <summary>
    /// The roller (out of reach of a random hit where <paramref name="rollerHittable"/> is false) beside two pickers; you with a Lightning orb of 3, which
    /// hits one of them at random as this turn ends: their HP apart.
    /// </summary>
    private static SimState UnderLightning(bool rollerHittable)
    {
        var roller = Roller();
        roller.Hittable = rollerHittable;
        var state = Fight(roller, Picker(id: 1), Picker(id: 2));
        state.You.Orbs = new List<SimOrb> { new() { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 } };
        state.You.OrbCapacity = 1;
        return state;
    }

    private static Projection ProjectUnderLightning(SimState state, SimCondition condition) =>
        SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), new Dictionary<int, ProjectedRules> { [0] = RollerRules(condition) });

    [Fact]
    public void ItsOwnHpARandomHitLeftApartIsDoubtedFromItsFirstRoll()
    {
        // HP is followed through the enemy turn ending yours now (decision #571): the hit left the roller's HP apart (40 or 37), so its first roll, which
        // asks it, isn't known; out of the hit's reach, its HP agrees and the roll stands though the pickers' HP is apart.
        var hp = new CountCondition(SimCounted.MonsterHp, SimCompare.Greater, Than: 38);
        var projection = ProjectUnderLightning(UnderLightning(rollerHittable: true), hp);
        Assert.Equal("", Moves(projection));
        Assert.True(projection.FirstRollUnknown(enemyId: 0));
        Stands(ProjectUnderLightning(UnderLightning(rollerHittable: false), hp), "BIG | BIG | BIG");
    }

    [Theory]
    [InlineData(SimCounted.MonsterSideAlive)]
    [InlineData(SimCounted.MonsterAlive)]
    [InlineData(SimCounted.FreeSlots)]
    public void WhosAliveAPickLeftApartIsDoubted(SimCounted counted)
    {
        // MARK is the picker's escape (MoveEscapeAction): gone in one outcome, so a count of the living, the free slots or whether it lives itself isn't
        // known; where MARK only gives the picker Strength, everyone lives in both, and the roll stands.
        var condition = new CountCondition(counted, SimCompare.Greater, Than: 0);
        Doubted(Project(InSlots(), condition, new MoveEscapeAction(To: new[] { 1 })), first: "BIG");
        Stands(Project(InSlots(), condition, Gives(PowerId.Strength, to: 1)), "BIG | BIG | BIG");
    }

    /// <summary>The roller and the picker each in a slot of an encounter of three.</summary>
    private static SimState InSlots()
    {
        var roller = Roller();
        var picker = Picker();
        roller.InSlot = picker.InSlot = true;
        var state = Fight(roller, picker);
        state.EncounterSlots = 3;
        return state;
    }
}
