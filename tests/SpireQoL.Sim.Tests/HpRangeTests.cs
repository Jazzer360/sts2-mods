using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A projection's tests of an enemy's HP past what it follows (decision #855). An HP loss the projection didn't follow (SimEnemy.HpLossNotFollowed: a tick
/// past its first enemy turn, a kill there) leaves the enemy's HP a range, from the HP the projection holds down to that less the losses. Every test of
/// it is asked at both ends: a move's condition, a later roll's condition, a read model's guard that isn't a kill. Where the answers differ, the step it
/// decides is unknown, with why (decision #92), never the answer at the HP the projection holds; where they agree, it stays exact. A kill's test keeps
/// its own rule (decision #851: either end holding is a kill that may happen).
/// </summary>
public class HpRangeTests
{
    /// <summary>An enemy (E0) the projection holds at <paramref name="hp"/> with <paramref name="notFollowed"/> of HP loss it didn't follow.</summary>
    private static SimState Board(int hp, int notFollowed, bool forecasting = true)
    {
        var state = new SimState { Forecasting = forecasting, SideEnding = TurnSide.Enemies };
        state.You.Hp = 50;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = hp, MaxHp = 40 });
        state.MutableEnemy(id: 0)!.HpLossNotFollowed = notFollowed;
        return state;
    }

    private static readonly CountCondition AtMostTen = new(SimCounted.MonsterHp, SimCompare.LessOrEqual, Than: 10);

    [Fact]
    public void AMovesHpTestThatALossNotFollowedSplitsIsUnknown()
    {
        // The enemy at 12 in the projection with 5 not followed: by then it holds 7 to 12, so "its HP at most 10" may go either way.
        var split = Board(hp: 12, notFollowed: 5);
        Assert.Null(SimEngine.Holds(split, AtMostTen, monster: 0));
        Assert.Equal(SimEngine.HpRangeSplitsATest, split.Unmodelled);
        // With 1 not followed (11 to 12) it's no at both ends: exact.
        var narrow = Board(hp: 12, notFollowed: 1);
        Assert.False(SimEngine.Holds(narrow, AtMostTen, monster: 0));
        Assert.Null(narrow.Unmodelled);
        // At most 20 holds at both ends of 7 to 12: exact.
        var agreed = Board(hp: 12, notFollowed: 5);
        Assert.True(SimEngine.Holds(agreed, new CountCondition(SimCounted.MonsterHp, SimCompare.LessOrEqual, Than: 20), monster: 0));
        Assert.Null(agreed.Unmodelled);
        // Outside a projection every loss is followed: the HP is the one held.
        var followed = Board(hp: 12, notFollowed: 5, forecasting: false);
        Assert.False(SimEngine.Holds(followed, AtMostTen, monster: 0));
        Assert.Null(followed.Unmodelled);
    }

    [Fact]
    public void AMovesTestOfItsSidesLifeIsUnknownWhereALossNotFollowedMayHaveKilled()
    {
        // At 4 with 6 not followed it may be dead by then: how many of its side live isn't known.
        var mayBeDead = Board(hp: 4, notFollowed: 6);
        Assert.Null(SimEngine.Holds(mayBeDead, new CountCondition(SimCounted.MonsterSideAlive, SimCompare.Greater, Than: 0), monster: 0));
        Assert.Equal(SimEngine.HpRangeSplitsATest, mayBeDead.Unmodelled);
    }

    [Fact]
    public void AMovesTestOfItsOwnLifeReadsItAlive()
    {
        // Decision #860: a move is made only while its monster lives, and the projection shows what it does while it lives (decision #308), as a read
        // model's test of its own owner's life (decision #857). At 4 with 6 not followed it may be dead by then, yet its move asks it alive: exact.
        var alive = Board(hp: 4, notFollowed: 6);
        Assert.True(SimEngine.Holds(alive, new CountCondition(SimCounted.MonsterAlive, SimCompare.Greater, Than: 0), monster: 0));
        Assert.Null(alive.Unmodelled);
        var dead = Board(hp: 4, notFollowed: 6);
        Assert.False(SimEngine.Holds(dead, new CountCondition(SimCounted.MonsterAlive, SimCompare.Equal, Than: 0), monster: 0));
        Assert.Null(dead.Unmodelled);
        // A death the simulation follows (its own attack's Thorns, Fabricator's SpawnBot) still reads dead.
        var killed = Board(hp: 4, notFollowed: 6);
        killed.MutableEnemy(id: 0)!.Hp = 0;
        Assert.True(SimEngine.Holds(killed, new CountCondition(SimCounted.MonsterAlive, SimCompare.Equal, Than: 0), monster: 0));
        Assert.Null(killed.Unmodelled);
        // At 10 with 6 not followed it lives at both ends, as before.
        var lives = Board(hp: 10, notFollowed: 6);
        Assert.True(SimEngine.Holds(lives, new CountCondition(SimCounted.MonsterAlive, SimCompare.Greater, Than: 0), monster: 0));
        Assert.Null(lives.Unmodelled);
    }

    [Fact]
    public void AMovesConditionalStepOnASplitHpTestMakesTheProjectionUnknownWithWhy()
    {
        // A move's step on its HP (a WhenAction) asked where the range splits it: the projection says why it can't follow, not the hand-matching reason.
        var state = Board(hp: 12, notFollowed: 5);
        state.MutableEnemy(id: 0)!.Move = new SimAction[] { new WhenAction(AtMostTen, new SimAction[] { new MoveHealAction(Amount: 5, To: new[] { 0 }) }) };
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Equal(SimEngine.HpRangeSplitsATest, branch.Unmodelled);
    }

    /// <summary>LOW while its HP is at most 10, else HIGH; the game's lambda answered HIGH when the rules were read.</summary>
    private static MoveGraph LowOrHigh() => new(new Dictionary<string, MoveNode>
    {
        ["CHECK"] = new MoveNodeConditional("CHECK", new[] { ("LOW", (bool?)false), ("HIGH", (bool?)true) })
        {
            Conditions = new SimCondition?[] { AtMostTen, new NotCondition(AtMostTen) },
        },
        ["LOW"] = new MoveNodeMove("LOW", FollowUp: "CHECK"),
        ["HIGH"] = new MoveNodeMove("HIGH", FollowUp: "CHECK"),
    }, InitialId: "CHECK");

    [Fact]
    public void ALaterRollThatAsksASplitHpIsUnknownNotAnsweredAsReadNow()
    {
        // Past the first enemy turn the roll asks the projected state: split, it's none known, never HIGH as the game answered it when the rules were read.
        Assert.Null(IntentForecast.NextInProjection(LowOrHigh(), "CHECK", new[] { "HIGH" }, Board(hp: 12, notFollowed: 5), enemyId: 0));
        // Narrow enough to agree: HIGH for certain.
        var agreed = IntentForecast.NextInProjection(LowOrHigh(), "CHECK", new[] { "HIGH" }, Board(hp: 12, notFollowed: 1), enemyId: 0);
        Assert.Equal(new[] { ("HIGH", 1.0) }, agreed);
    }

    private static readonly PowerId Guarded = PowerId.Of("TestGuardedByHpPower");

    /// <summary>A power that gives its owner 3 Strength as the side ends while its owner's HP is at most 10 (a guard on HP that isn't a kill: Red Skull's shape).</summary>
    private static ReadModel GuardedModel() => new(new ModelSpec(Guarded.Name, ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new ApplyPowerStep(PowerId.Strength.Name, HookTarget.Owner, new HookConstant(3m))
            {
                When = new HookMath(HookOperation.LessOrEqual, new HookFactValue(HookFact.CreatureHp) { Creature = new HookCreature(HookWho.Owner) }, new HookConstant(10m)),
            },
        }),
    }));

    private static SimState GuardedBoard(int hp, int notFollowed, bool forecasting = true)
    {
        var state = Board(hp, notFollowed, forecasting);
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(Guarded, amount: 1);
        return state;
    }

    [Fact]
    public void AReadModelsGuardOnHpThatALossNotFollowedSplitsIsUnknown()
    {
        var split = Assert.Single(GuardedModel().BeforeSideTurnEnd(GuardedBoard(hp: 12, notFollowed: 5), owner: 0));
        Assert.Equal(SimEngine.HpRangeSplitsATest, split.Unmodelled);
        // Agreeing ends: exact, and the guard says no.
        var narrow = Assert.Single(GuardedModel().BeforeSideTurnEnd(GuardedBoard(hp: 12, notFollowed: 1), owner: 0));
        Assert.Null(narrow.Unmodelled);
        Assert.Equal(0, narrow.Enemy(id: 0)!.Powers[PowerId.Strength]);
        // Outside a projection the HP held is the one asked.
        var followed = Assert.Single(GuardedModel().BeforeSideTurnEnd(GuardedBoard(hp: 12, notFollowed: 5, forecasting: false), owner: 0));
        Assert.Null(followed.Unmodelled);
        Assert.Equal(0, followed.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    private static readonly PowerId Finisher = PowerId.Of("TestFinisherPower");

    /// <summary>A kill as the side ends of each of it whose HP is at most 10 (Doom's shape, with its test a comparison of HP).</summary>
    private static ReadModel FinisherModel() => new(new ModelSpec(Finisher.Name, ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new KillEachStep(HookItems.SideEnding)
            {
                Where = new HookMath(HookOperation.LessOrEqual, new HookFactValue(HookFact.CreatureHp) { Creature = new HookCreature(HookWho.Each) }, new HookConstant(10m)),
            },
        }),
    }));

    [Fact]
    public void AKillsHpTestKeepsItsOwnRuleAMayBeKillNotAnUnknown()
    {
        // Decision #851: the kill's test asked at both ends is a kill that may happen, kept as a loss not followed; the comparison inside it doesn't
        // also make the projection unknown.
        var state = Board(hp: 12, notFollowed: 5);
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(Finisher, amount: 1);
        var projected = Assert.Single(FinisherModel().BeforeSideTurnEnd(state, owner: 0));
        Assert.Null(projected.Unmodelled);
        Assert.True(projected.Enemy(id: 0)!.MayHaveDiedUnfollowed);
    }

    private static readonly SimState.ScopedQuestion<int, bool> Throws = static (SimState state, in int asked) => throw new InvalidOperationException($"asked {asked}");

    private static readonly SimState.ScopedQuestion<int, (bool LessUnfollowed, bool RangeAskedAround)> FlagsInside =
        static (SimState state, in int asked) => (state.EnemyHpLessUnfollowed, state.HpRangeAskedAround);

    [Fact]
    public void AScopedQuestionLeavesItsFlagAsItWasWhenItThrows()
    {
        // Decision #856: the flags are set only around the question asked, whatever it does; nothing outside can leave one set.
        var state = Board(hp: 12, notFollowed: 5);
        Assert.Throws<InvalidOperationException>(() => state.AskedLessUnfollowed(Throws, asked: 1));
        Assert.False(state.EnemyHpLessUnfollowed);
        Assert.Throws<InvalidOperationException>(() => state.AskedInsideAnHpRangeQuestion(Throws, asked: 2));
        Assert.False(state.HpRangeAskedAround);
        // Inside, each sets its own; nested, the inner one leaves the outer's as it found it.
        Assert.Equal((true, false), state.AskedLessUnfollowed(FlagsInside, asked: 0));
        Assert.Equal((false, true), state.AskedInsideAnHpRangeQuestion(FlagsInside, asked: 0));
        Assert.Equal((true, true), state.AskedInsideAnHpRangeQuestion(static (SimState outer, in int asked) => outer.AskedLessUnfollowed(FlagsInside, in asked), asked: 0));
        Assert.False(state.EnemyHpLessUnfollowed);
        Assert.False(state.HpRangeAskedAround);
    }

    /// <summary>Enemies at <paramref name="hps"/> in a projection, each with the HP loss it didn't follow in <paramref name="notFollowed"/>.</summary>
    private static SimState Enemies(int[] hps, int[] notFollowed)
    {
        var state = new SimState { Forecasting = true };
        state.You.Hp = 50;
        for (var i = 0; i < hps.Length; i++)
        {
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = hps[i] });
            state.MutableEnemy(id: i)!.HpLossNotFollowed = notFollowed[i];
        }
        return state;
    }

    [Fact]
    public void APickOfTheLeastHpStandsOnlyWhereNoHpInTheRangesCouldChangeIt()
    {
        // E0 at 10 (6 to 10), E1 at 12 (7 to 12): the projection picks E0, but E0 at 10 and E1 at 7 picks E1. Both ends agree (E0 at 6 is less than
        // E1 at 7): the range of each, not only its ends, decides a pick.
        var crossing = Enemies(hps: new[] { 10, 12 }, notFollowed: new[] { 4, 5 });
        Assert.True(SimEngine.LeastHpPickSplits(crossing, crossing.Enemy(id: 0)!, crossing.Enemy(id: 1)!, pickedFirst: true));
        Assert.Equal(SimEngine.HpRangeSplitsAPick, crossing.Unmodelled);
        // E1 at 20 (15 to 20) can't fall to E0's 10: it stands.
        var apart = Enemies(hps: new[] { 10, 20 }, notFollowed: new[] { 4, 5 });
        Assert.False(SimEngine.LeastHpPickSplits(apart, apart.Enemy(id: 0)!, apart.Enemy(id: 1)!, pickedFirst: true));
        Assert.Null(apart.Unmodelled);
        // As little as the pick at the least: the pick stands only where it's the first of them in the order (MinBy's first among equals).
        var tied = Enemies(hps: new[] { 10, 15 }, notFollowed: new[] { 0, 5 });
        Assert.False(SimEngine.LeastHpPickSplits(tied, tied.Enemy(id: 0)!, tied.Enemy(id: 1)!, pickedFirst: true));
        Assert.True(SimEngine.LeastHpPickSplits(tied, tied.Enemy(id: 0)!, tied.Enemy(id: 1)!, pickedFirst: false));
        // A pick a loss not followed may have killed may be gone by then.
        var mayBeGone = Enemies(hps: new[] { 3, 20 }, notFollowed: new[] { 3, 0 });
        Assert.True(SimEngine.LeastHpPickSplits(mayBeGone, mayBeGone.Enemy(id: 0)!, mayBeGone.Enemy(id: 1)!, pickedFirst: true));
    }

    [Fact]
    public void AnAttackAtTheLeastHpInAProjectionIsUnknownWhereTheRangesCross()
    {
        var crossing = Enemies(hps: new[] { 10, 12 }, notFollowed: new[] { 4, 5 });
        var attack = ScriptBuilder.Play(ScriptBuilder.Card("MementoMori"), target: Who.None, plays: 1,
            ScriptBuilder.Attack(baseDamage: 1, mode: SimPlay.Target.LeastHp));
        Assert.Contains(ScriptBuilder.After(crossing, attack), branch => branch.Unmodelled == SimEngine.HpRangeSplitsAPick);
        var apart = Enemies(hps: new[] { 10, 20 }, notFollowed: new[] { 4, 5 });
        Assert.All(ScriptBuilder.After(apart, attack), branch => Assert.Null(branch.Unmodelled));
    }
}
