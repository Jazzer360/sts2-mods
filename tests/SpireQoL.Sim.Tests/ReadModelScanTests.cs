using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The read models' scan for a test of the HP range its two ends don't decide (decision #858). A projection asks a test of an enemy's HP or life at the
/// HP every enemy holds and at the least every enemy may hold (decisions #855, #857); a comparison of two different creatures' HP moves both ways between
/// those (one enemy's losses, not the other's), so no two ends decide it. None of the game's classes has one: a game update that adds one fails here,
/// and in a projection it's unknown where the range is asked, never the answer at the HP held.
/// </summary>
public class ReadModelScanTests
{
    private static HookFactValue HpOf(HookWho who) => new(HookFact.CreatureHp) { Creature = new HookCreature(who) };

    [Fact]
    public void NoReadModelComparesTwoCreaturesHp()
    {
        var found = ReadModelsFile.Specs().SelectMany(spec => ReadModel.ComparisonsOfTwoCreaturesHp(spec).Select(comparison => $"{spec.Name}: {comparison}")).ToList();
        Assert.True(found.Count == 0, "A comparison of two creatures' HP, which a projection's two ends don't decide (decision #858): review it, and model the "
            + "range it asks (the forecast shows it unknown meanwhile):\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheScanFindsAComparisonOfTwoCreaturesHpWhereverItIs()
    {
        // In a step's condition, inside a test and an And; in a binding; in a list's filter.
        var inACondition = new ModelSpec("TestComparesHpPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
            {
                new ApplyPowerStep(PowerId.Strength.Name, HookTarget.Owner, new HookConstant(1m))
                {
                    When = new HookMath(HookOperation.And, new HookConstant(1m), new HookTest("Test:0001", new HookMath(HookOperation.Less, HpOf(HookWho.Owner), HpOf(HookWho.Target)))),
                },
            }),
        });
        Assert.Single(ReadModel.ComparisonsOfTwoCreaturesHp(inACondition));
        var inABinding = new ModelSpec("TestBindsHpPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.ModifyDamageMultiplicative, Array.Empty<HookStep>())
            {
                Bound = new[] { new HookBinding("weaker", new HookMath(HookOperation.LessOrEqual, HpOf(HookWho.Dealer), HpOf(HookWho.Target))) },
            },
        });
        Assert.Single(ReadModel.ComparisonsOfTwoCreaturesHp(inABinding));
        var inAFilter = new HookCount(HookItems.HittableEnemies, Where: new HookMath(HookOperation.Less, HpOf(HookWho.Each), HpOf(HookWho.Owner)));
        Assert.True(ReadModel.EndsDontDecide(new HookMath(HookOperation.Greater, inAFilter, new HookConstant(0m))));
        // A list of the living filtered by a power's own question of each (Doom's IsOwnerDoomed, its HP against its amount).
        var doomed = new HookFirst(HookItems.Teammates, Where: new HookFactValue(HookFact.CreaturePowerTest) { Of = $"{PowerId.Doom.Name}.IsOwnerDoomed", Creature = new HookCreature(HookWho.Each) });
        Assert.True(ReadModel.EndsDontDecide(new HookMath(HookOperation.Equal, doomed, new HookFactValue(HookFact.CreatureId) { Creature = new HookCreature(HookWho.Owner) })));
        // One creature's HP, against an amount or against itself, is decided by its ends.
        Assert.False(ReadModel.ComparesTwoCreaturesHp(new HookMath(HookOperation.LessOrEqual, HpOf(HookWho.Target), new HookFactValue(HookFact.Amount))));
        Assert.False(ReadModel.ComparesTwoCreaturesHp(new HookMath(HookOperation.Less, HpOf(HookWho.Owner), new HookMath(HookOperation.Add, HpOf(HookWho.Owner), new HookConstant(1m)))));
        Assert.False(ReadModel.EndsDontDecide(new HookMath(HookOperation.LessOrEqual, HpOf(HookWho.Owner), new HookConstant(10m))));
    }

    private static readonly PowerId Weakest = PowerId.Of("TestWhenAnotherIsWeakerPower");

    /// <summary>A power that gives its owner 3 Strength as the side ends where some hittable enemy holds less HP than it.</summary>
    private static ReadModel AnotherWeaker() => new(new ModelSpec(Weakest.Name, ModelKind.Power, new[]
    {
        new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new ApplyPowerStep(PowerId.Strength.Name, HookTarget.Owner, new HookConstant(3m))
            {
                When = new HookMath(HookOperation.Greater,
                    new HookCount(HookItems.HittableEnemies, Where: new HookMath(HookOperation.Less, HpOf(HookWho.Each), HpOf(HookWho.Owner))), new HookConstant(0m)),
            },
        }),
    }));

    private static SimState Board(int[] notFollowed, bool forecasting = true)
    {
        var state = new SimState { Forecasting = forecasting, SideEnding = TurnSide.Enemies };
        state.You.Hp = 50;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 10, MaxHp = 40 });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 12, MaxHp = 40 });
        for (var i = 0; i < notFollowed.Length; i++) state.MutableEnemy(id: i)!.HpLossNotFollowed = notFollowed[i];
        state.MutableEnemy(id: 0)!.Powers = PowerSet.Empty.With(Weakest, amount: 1);
        return state;
    }

    [Fact]
    public void AComparisonOfTwoCreaturesHpIsUnknownInAProjectionWhereItsEndsAgree()
    {
        // E0 at 10 (6 to 10), E1 at 12 (7 to 12): "E1 holds less than E0" is no held (12, 10) and no at the least (7, 6), yes at E1 7 and E0 10.
        var projected = Assert.Single(AnotherWeaker().BeforeSideTurnEnd(Board(notFollowed: new[] { 4, 5 }), owner: 0));
        Assert.Equal(SimEngine.HpRangeCantTellATest, projected.Unmodelled);
        // With no loss not followed, and outside a projection, it's the board's answer.
        var followed = Assert.Single(AnotherWeaker().BeforeSideTurnEnd(Board(notFollowed: new[] { 4, 5 }, forecasting: false), owner: 0));
        Assert.Null(followed.Unmodelled);
        Assert.Equal(0, followed.Enemy(id: 0)!.Powers[PowerId.Strength]);
        var none = Assert.Single(AnotherWeaker().BeforeSideTurnEnd(Board(notFollowed: new[] { 0, 0 }), owner: 0));
        Assert.Null(none.Unmodelled);
    }
}
