using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A read model's tests of whether a creature lives, in a projection past what it follows (decision #857). An HP loss the projection didn't follow
/// (SimEnemy.HpLossNotFollowed) that reaches an enemy's HP may have killed it by then: whether it's alive or dead, its block, the hittable enemies'
/// count, a power summed over the living opponents, and a count or the first of a list of the living are each asked at both ends of the range (the
/// enemy alive as held, and dead), as decision #855 asks an HP comparison. Where they differ, the step they decide is unknown, with why; where they
/// agree, it stays exact. An equality on a count is known only where no count between its ends could change it. A model's test of its own owner's
/// life reads it alive: its hook runs only while it lives, and the projection shows what it does while it lives (decision #308).
/// </summary>
public class HpRangeLivingTests
{
    private static readonly PowerId Watcher = PowerId.Of("TestWatchesTheLivingPower");

    /// <summary>A power that gives its owner 3 Strength as the side ends where <paramref name="when"/> holds.</summary>
    private static ReadModel Guarded(HookValue when) => new(new ModelSpec(Watcher.Name, ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new ApplyPowerStep(PowerId.Strength.Name, HookTarget.Owner, new HookConstant(3m)) { When = when },
        }),
    }));

    /// <summary>
    /// Enemies at <paramref name="hps"/> in a projection (or not), each with the HP loss it didn't follow in <paramref name="notFollowed"/>, the first
    /// holding the watching power.
    /// </summary>
    private static SimState Board(int[] hps, int[] notFollowed, bool forecasting = true)
    {
        var state = new SimState { Forecasting = forecasting, SideEnding = TurnSide.Enemies };
        state.You.Hp = 50;
        for (var i = 0; i < hps.Length; i++)
        {
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = hps[i], MaxHp = 40 });
            state.MutableEnemy(id: i)!.HpLossNotFollowed = notFollowed[i];
        }
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(Watcher, amount: 1);
        return state;
    }

    private static SimState After(HookValue when, SimState state) => Assert.Single(Guarded(when).BeforeSideTurnEnd(state, owner: 0));

    private static void Unknown(HookValue when, SimState state) => Assert.Equal(SimEngine.HpRangeSplitsATest, After(when, state).Unmodelled);

    private static void Exact(HookValue when, SimState state, int strength)
    {
        var after = After(when, state);
        Assert.Null(after.Unmodelled);
        Assert.Equal(strength, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    private static readonly HookValue ApplierAlive = new HookFactValue(HookFact.CreatureAlive) { Creature = new HookCreature(HookWho.Applier) };

    /// <summary>The watching power on you, applied by E0 (Magic Bomb's shape), asked as the side ends.</summary>
    private static SimState OnYou(HookValue when, SimState state)
    {
        state.You.Powers = state.You.Powers.With(Watcher, amount: 1, data: DataCreature.Of(0));
        return Assert.Single(Guarded(when).BeforeSideTurnEnd(state, owner: Who.You));
    }

    [Fact]
    public void WhetherAnotherCreatureLivesIsUnknownWhereALossNotFollowedMayHaveKilledIt()
    {
        // Magic Bomb's applier alive: E0 at 4 with 6 not followed may be dead by then.
        Assert.Equal(SimEngine.HpRangeSplitsATest, OnYou(ApplierAlive, Board(hps: new[] { 4 }, notFollowed: new[] { 6 })).Unmodelled);
        // At 10 with 6 not followed it lives at both ends: exact.
        var lives = OnYou(ApplierAlive, Board(hps: new[] { 10 }, notFollowed: new[] { 6 }));
        Assert.Null(lives.Unmodelled);
        Assert.Equal(3, lives.You.Powers[PowerId.Strength]);
        // Outside a projection every loss is followed.
        var followed = OnYou(ApplierAlive, Board(hps: new[] { 4 }, notFollowed: new[] { 6 }, forecasting: false));
        Assert.Null(followed.Unmodelled);
        Assert.Equal(3, followed.You.Powers[PowerId.Strength]);
    }

    [Fact]
    public void AModelsTestOfItsOwnOwnersLifeReadsItAlive()
    {
        // Poison's !base.Owner.IsDead before its tick and its decrement, Regen's before it heals: its hook runs only while its owner lives, and the
        // projection shows what the enemy does while it lives, its later moves included (decision #308).
        var ownerAlive = new HookNot(new HookTest("Test:0001", new HookFactValue(HookFact.OwnerDead)));
        Exact(ownerAlive, Board(hps: new[] { 4 }, notFollowed: new[] { 6 }), strength: 3);
        Exact(new HookFactValue(HookFact.CreatureAlive) { Creature = new HookCreature(HookWho.Owner) }, Board(hps: new[] { 4 }, notFollowed: new[] { 6 }), strength: 3);
        // And it counts among its side's living: E0 and E1 live as held, E0 still at the least.
        Exact(new HookMath(HookOperation.Equal, new HookCount(HookItems.Teammates, Where: null), new HookConstant(2m)),
            Board(hps: new[] { 4, 20 }, notFollowed: new[] { 6, 0 }), strength: 3);
    }

    [Fact]
    public void TheHittableEnemiesCountIsAskedAtBothEnds()
    {
        // Lightning's HittableEnemies.Count != 0: E0 lives, E1 may have died. Two or one, never none: exact.
        var anyHittable = new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.HittableEnemyCount), new HookConstant(0m));
        Exact(anyHittable, Board(hps: new[] { 20, 4 }, notFollowed: new[] { 0, 6 }), strength: 3);
        // More than one: two held, one at the least.
        var several = new HookMath(HookOperation.Greater, new HookFactValue(HookFact.HittableEnemyCount), new HookConstant(1m));
        Unknown(several, Board(hps: new[] { 20, 4 }, notFollowed: new[] { 0, 6 }));
        Exact(several, Board(hps: new[] { 20, 10 }, notFollowed: new[] { 0, 6 }), strength: 3);
    }

    [Fact]
    public void AnEqualityOnACountOfTheLivingIsKnownOnlyWhereNoCountBetweenItsEndsChangesIt()
    {
        // Three hittable, two of them may have died: three held, one at the least. "Two" is no at both ends, and yes where one of the two died.
        var board = new[] { 20, 4, 4 };
        var losses = new[] { 0, 6, 6 };
        var two = new HookMath(HookOperation.Equal, new HookCount(HookItems.HittableEnemies, Where: null), new HookConstant(2m));
        Unknown(two, Board(board, losses));
        // Five is none of three, two or one: exact.
        Exact(new HookMath(HookOperation.Equal, new HookCount(HookItems.HittableEnemies, Where: null), new HookConstant(5m)), Board(board, losses), strength: 0);
        // Its side's living (Reattach's teammates), not two: no at both ends, yes between.
        Unknown(new HookMath(HookOperation.NotEqual, new HookCount(HookItems.Teammates, Where: null), new HookConstant(2m)), Board(board, losses));
        // Where only one may have died, its side counts three or two: "one" is no throughout.
        Exact(new HookMath(HookOperation.Equal, new HookCount(HookItems.SideEnding, Where: null), new HookConstant(1m)),
            Board(hps: new[] { 20, 4, 20 }, notFollowed: new[] { 0, 6, 0 }), strength: 0);
    }

    [Fact]
    public void APowerSummedOverTheLivingOpponentsIsAskedAtBothEnds()
    {
        // A player's power summing its living opponents' Strength (Accelerant's shape): E0's 2 Strength counts held, and not where it may have died.
        var state = Board(hps: new[] { 4 }, notFollowed: new[] { 6 });
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2);
        var summed = new HookMath(HookOperation.Greater, new HookFactValue(HookFact.OpponentsPowerAmount) { Of = PowerId.Strength.Name }, new HookConstant(0m));
        Assert.Equal(SimEngine.HpRangeSplitsATest, OnYou(summed, state).Unmodelled);
    }

    [Fact]
    public void ABlockReadOfAnEnemyThatMayHaveDiedIsUnknown()
    {
        // Its block, none once it's dead: E0, which applied the power on you.
        var state = Board(hps: new[] { 4 }, notFollowed: new[] { 6 });
        state.MutableEnemy(id: 0)!.Block = 5;
        var blocks = new HookMath(HookOperation.Greater, new HookFactValue(HookFact.CreatureBlock) { Creature = new HookCreature(HookWho.Applier) }, new HookConstant(0m));
        Assert.Equal(SimEngine.HpRangeSplitsATest, OnYou(blocks, state).Unmodelled);
    }

    [Fact]
    public void ATestAroundOneWhoseEndsAgreeDecidesItNotTheOneInside()
    {
        // "Alive or not, at least 0" holds at both ends: the alive test inside it splits, but the comparison around it is what the step asks.
        var always = new HookMath(HookOperation.GreaterOrEqual, new HookMath(HookOperation.And, ApplierAlive, new HookConstant(1m)), new HookConstant(0m));
        var after = OnYou(always, Board(hps: new[] { 4 }, notFollowed: new[] { 6 }));
        Assert.Null(after.Unmodelled);
        Assert.Equal(3, after.You.Powers[PowerId.Strength]);
    }

    private static readonly PowerId Finisher = PowerId.Of("TestFinishesTheLivingPower");

    [Fact]
    public void AKillGuardedByAnotherLivingKeepsItsOwnRule()
    {
        // Decision #851: a kill's guard asked at both ends is a kill that may happen, never an unknown, its alive test inside it included: E1 kills
        // itself while E0, which may have died, lives.
        var model = new ReadModel(new ModelSpec(Finisher.Name, ModelKind.Power, new[]
        {
            new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[] { new KillStep { When = ApplierAlive } }),
        }));
        var state = Board(hps: new[] { 4, 20 }, notFollowed: new[] { 6, 0 });
        state.MutableEnemy(id: 1)!.Powers = PowerSet.Empty.With(Finisher, amount: 1, data: DataCreature.Of(0));
        var projected = Assert.Single(model.BeforeSideTurnEnd(state, owner: 1));
        Assert.Null(projected.Unmodelled);
        Assert.True(projected.Enemy(id: 1)!.MayHaveDiedUnfollowed);
    }
}
