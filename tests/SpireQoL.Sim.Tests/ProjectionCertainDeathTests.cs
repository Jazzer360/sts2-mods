using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An enemy's death in the Intent Forecast's projection (decision #909): one that comes in every outcome before your next turn with no more plays (its
/// Poison as its turn starts, its Doom as it ends, your Thorns as it attacks) is followed there, so the others' later turns are what they are without it.
/// One that comes in only some outcomes leaves everything as it was, and a dying enemy's own turns stay the ones it would have if it lived (decision #308).
/// The survivor is shaped as LivingShield (its SHIELD_SLAM_BRANCH: SMASH once GetAllyCount() is 0).
/// </summary>
public class ProjectionCertainDeathTests
{
    private const int Dying = 0;
    private const int Survivor = 1;

    private static ProjectedMove Attack(string id, int damage) => new(id)
    {
        Intent = new[] { new IntentHit(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    /// <summary>The survivor's rules: SLAM (on screen) while another of its side lives, else SMASH; the dying one's: JAB each turn.</summary>
    private static Dictionary<int, ProjectedRules> Rules()
    {
        var hasAnAlly = new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Greater, Than: 0) { ExcludingItself = true };
        var shield = new MoveGraph(new Dictionary<string, MoveNode>
        {
            ["SLAM"] = new MoveNodeMove("SLAM", FollowUp: "BRANCH"),
            ["BRANCH"] = new MoveNodeConditional("BRANCH", new[] { ("SLAM", (bool?)null), ("SMASH", (bool?)null) }) { Conditions = new SimCondition?[] { hasAnAlly, new NotCondition(hasAnAlly) } },
            ["SMASH"] = new MoveNodeMove("SMASH", FollowUp: "SMASH"),
        }, InitialId: "SLAM");
        var jabber = new MoveGraph(new Dictionary<string, MoveNode> { ["JAB"] = new MoveNodeMove("JAB", FollowUp: "JAB") }, InitialId: "JAB");
        return new Dictionary<int, ProjectedRules>
        {
            [Survivor] = new(shield, Current: "SLAM", CurrentFollowUp: "BRANCH", Log: new[] { "SLAM" },
                new Dictionary<string, ProjectedMove> { ["SLAM"] = Attack("SLAM", damage: 6), ["SMASH"] = Attack("SMASH", damage: 16) }),
            [Dying] = new(jabber, Current: "JAB", CurrentFollowUp: "JAB", Log: new[] { "JAB" }, new Dictionary<string, ProjectedMove> { ["JAB"] = Attack("JAB", damage: 3) }),
        };
    }

    private static SimEnemy Enemy(int id, int hp, int damage) => new()
    {
        Id = id, Name = $"E{id}", Monster = $"E{id}", Hp = hp, MaxHp = 60, Hits = { damage }, Intent = new List<IntentHit> { new(Base: damage) }, IntendsToAttack = true, CanTransitionAway = true,
    };

    private static SimState Board(int hp, PowerId? power = null, int amount = 0)
    {
        var state = new SimState { TurnNumber = 3, RoundNumber = 3, Enemies = { Enemy(Dying, hp, damage: 3), Enemy(Survivor, hp: 50, damage: 6) } };
        state.You.Hp = state.You.MaxHp = 80;
        if (power is { } given) state.Enemies[Dying].Powers = PowerSet.Empty.With(given, amount);
        return state;
    }

    private static Projection Project(SimState state) => SimEngine.Project(state, Array.Empty<IReadOnlyList<ProjectedChoice>>(), Rules());

    /// <summary>An enemy's later turns: each move with what its intent reads as your turn starts.</summary>
    private static string Turns(Projection projection, int enemyId) => string.Join(" | ", projection.ForecastOf(enemyId)!.Take(3).Select((turn, index) =>
        string.Join(" or ", turn.Moves.Select(option =>
            $"{option.Move} {(projection.Of(index, enemyId, option.Move) is { AtYourTurnStart: { } hits } ? string.Join("+", hits) : "?")}"))));

    private const string WithAnAlly = "SLAM 6 | SLAM 6 | SLAM 6";
    private const string Alone = "SMASH 16 | SMASH 16 | SMASH 16";
    /// <summary>A roll that asks whether an ally lives that may have died isn't known: its forecast ends before it.</summary>
    private const string Ends = "";

    private static void Followed(SimState state, string survivor)
    {
        var projection = Project(state);
        Assert.Equal(survivor, Turns(projection, Survivor));
        Assert.Equal("JAB, JAB, JAB", string.Join(", ", projection.Shown(Dying).Take(3).Select(turn => turn.Moves[0].Move))); // its own moves, as if it lives
        Assert.Equal(new[] { Dying }, projection.Deaths);
    }

    private static void NotFollowed(SimState state, string survivor)
    {
        var projection = Project(state);
        Assert.Equal(survivor, Turns(projection, Survivor));
        Assert.Empty(projection.Deaths);
    }

    [Fact]
    public void ADeathByItsPoisonLeavesTheOtherToMoveAlone()
    {
        Followed(Board(hp: 5, PowerId.Poison, amount: 5), Alone);
        NotFollowed(Board(hp: 60, PowerId.Poison, amount: 5), WithAnAlly);
        NotFollowed(Board(hp: 5), WithAnAlly);
    }

    [Fact]
    public void ADeathByItsDoomAsItsTurnEndsIsFollowed()
    {
        // DoomPower.BeforeSideTurnEnd, after its move: dead before the roll of your next turn.
        Followed(Board(hp: 5, PowerId.Doom, amount: 5), Alone);
        NotFollowed(Board(hp: 6, PowerId.Doom, amount: 5), WithAnAlly);
    }

    [Fact]
    public void ADeathByYourThornsAsItAttacksIsFollowed()
    {
        var state = Board(hp: 4);
        state.You.Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 4);
        Followed(state, Alone);
        state.Enemies[Dying].Hp = 60;
        NotFollowed(state, WithAnAlly);
    }

    [Fact]
    public void WhatItsDeathSetsOffReachesTheOthers()
    {
        // CrabRagePower.AfterDeath: 6 Strength once an ally dies, so the 16 lands as 22.
        var state = Board(hp: 5, PowerId.Poison, amount: 5);
        state.Enemies[Survivor].Powers = PowerSet.Empty.With(PowerId.CrabRage, amount: 1);
        Followed(state, "SMASH 22 | SMASH 22 | SMASH 22");
    }

    [Fact]
    public void ADeathInOnlySomeOutcomesChangesNothing()
    {
        // A Lightning orb's 5 at one of the two as your turn ends: half the outcomes have it die.
        var state = Board(hp: 5);
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 5, Evoke = 8 } };
        state.You.OrbCapacity = 3;
        NotFollowed(state, Ends);
    }

    [Fact]
    public void ADeathCertainButAtAnotherPointInSomeOutcomesChangesNothing()
    {
        // The orb's 5 at your turn's end or its Poison at its turn's start: dead in every outcome, but when isn't known.
        var state = Board(hp: 5, PowerId.Poison, amount: 5);
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 5, Evoke = 8 } };
        state.You.OrbCapacity = 3;
        NotFollowed(state, Ends);
    }

    [Fact]
    public void AFightWonBeforeYourTurnIsForecastAsBefore()
    {
        var state = Board(hp: 5, PowerId.Poison, amount: 5);
        state.Enemies[Survivor].Hp = 5;
        state.Enemies[Survivor].Powers = PowerSet.Empty.With(PowerId.Poison, amount: 5);
        NotFollowed(state, Ends);
    }

    [Fact]
    public void WithAnExtraTurnComingOnlyADeathByThisTurnsEndIsFollowed()
    {
        // Its Poison ticks after the extra turn, whose plays aren't known (decision #906: no HP followed from there).
        var state = Board(hp: 5, PowerId.Poison, amount: 5);
        state.You.Powers = PowerSet.Empty.With(PowerId.ExtraTurn, amount: 1);
        NotFollowed(state, Ends);
    }

    [Fact]
    public void ADeathThatKeepsItInTheFightIsntFollowed()
    {
        // ReattachPower: dead but kept in the fight while another segment lives, to come back.
        var state = Board(hp: 5);
        state.Enemies[Dying].Powers = PowerSet.Empty.With(PowerId.Poison, amount: 5).With(PowerId.Reattach, amount: 25);
        state.Enemies[Survivor].Powers = PowerSet.Empty.With(PowerId.Reattach, amount: 25);
        NotFollowed(state, Ends);
    }

    [Fact]
    public void TheDyingEnemysOwnNumbersAreTheOnesOfTheProjectionThatFollowsNoDeath()
    {
        // The survivor's moves given (no rule of its asks the board): the dying one's hits are as they were, though its ally's Crab Rage was set off.
        var state = Board(hp: 5, PowerId.Poison, amount: 5);
        state.Enemies[Survivor].Powers = PowerSet.Empty.With(PowerId.CrabRage, amount: 1);
        var turns = Enumerable.Repeat(new[] { new ProjectedChoice(Survivor, new[] { (Attack("SLAM", damage: 6), 1.0) }) }, 3).ToList();
        var projection = SimEngine.Project(state, turns, new Dictionary<int, ProjectedRules> { [Dying] = Rules()[Dying] });
        for (var turn = 0; turn < 3; turn++)
        {
            Assert.Equal(new[] { 3 }, projection.Of(turn, Dying, "JAB")!.AtYourTurnStart);
            Assert.Equal(new[] { 3 }, projection.Of(turn, Dying, "JAB")!.Lands);
            Assert.Equal(new[] { 12 }, projection.Of(turn, Survivor, "SLAM")!.Lands);
        }
    }
}
