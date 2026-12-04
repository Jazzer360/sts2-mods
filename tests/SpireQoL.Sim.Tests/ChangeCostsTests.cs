using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A play that changes other cards' energy cost (decision #435: CardEnergyCost's local modifiers, CardModel.SetToFreeThisTurn): Enlightenment's cost of 1 on
/// every card of your hand (reduce-only), Bullet Time's free hand, Expect a Fight's Attacks cheaper, Transfigure's +1 on your pick, Snecko Oil's roll. What it
/// changes this turn is a later read of those cards' cost in it: Simpleton's cheapest card at the turn's end. Where nothing reads the hand's costs, nothing
/// changes; where which card isn't known (your pick) or its new cost isn't (a change not read), unknown (a roll's chances: RolledHandCostTests). And a power's own method a play runs on the power it applied
/// (Crimson Mantle's IncrementSelfDamage): one more on the copy's own value.
/// </summary>
public class ChangeCostsTests
{
    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 6, Hits = new List<int> { 4 } } } };
        state.You.HandCount = 3;
        state.You.Simpleton = 1;
        return state;
    }

    private static SimHandCard Strike(int id, int cost) => new()
    {
        Id = id, Name = "Strike", IsAttack = true, Cost = cost, LocalCost = cost, Card = new SimCard("Strike", SimCardType.Attack),
        Plays = { new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = 6 }, Hits = 1, HandCard = id, HandDelta = -1 } },
    };

    private static SimHandCard Defend(int id, int cost) => new()
    {
        Id = id, Name = "Defend", Cost = cost, LocalCost = cost, Card = new SimCard("Defend", SimCardType.Skill),
        Plays = { new SimPlay { Name = "Defend", BlockAmount = 5, BlockGains = 1, HandCard = id, HandDelta = -1 } },
    };

    private static SimScript Changing(params SimAction[] body) => Play(Card("Enlightenment", SimCardType.Skill), target: Who.None, plays: 1, body);

    [Fact]
    public void EnlightenmentsCostOfOneMakesSimpletonsPickARoll()
    {
        // Enlightenment.OnPlay: each card of your hand EnergyCost.SetThisTurnOrUntilPlayed(1, reduceOnly: true). The Defend costs 1, the Strike 2: Simpleton
        // plays the Defend. After it both cost 1, and Simpleton's pick among the cheapest is a roll: the Strike in half the branches (the enemy dies).
        var state = Board();
        state.You.AutoHand = new() { Defend(id: 12, cost: 1), Strike(id: 11, cost: 2) };
        Assert.False(SimEngine.Run(state).DeadInAny(enemyId: 1));
        var outcome = SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Set, Amount: 1) { ReduceOnly = true }));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0.5, outcome.Branches.Where(branch => !branch.Enemy(id: 1)!.Alive).Sum(branch => branch.Weight), precision: 6);
        // Reduce-only: a card that costs 0 keeps its 0 (the Defend free, the Strike 2 → 1: still the Defend).
        var cheap = Board();
        cheap.You.AutoHand = new() { Defend(id: 12, cost: 0), Strike(id: 11, cost: 2) };
        Assert.False(SimEngine.Run(cheap, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Set, Amount: 1) { ReduceOnly = true })).DeadInAny(enemyId: 1));
        // Not reduce-only (a set cost of 1 on each): the same roll.
        var set = SimEngine.Run(cheap, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Set, Amount: 1)));
        Assert.True(set.DeadInAny(enemyId: 1));
        Assert.False(set.DeadInAll(enemyId: 1));
    }

    [Fact]
    public void ExpectAFightsCheaperAttacksAndBulletTimesFreeHand()
    {
        // Expect a Fight: each Attack in your hand AddUntilPlayed(-Energy): the Strike 2 → 0, now the cheapest: Simpleton plays it, the enemy dies.
        var state = Board();
        state.You.AutoHand = new() { Defend(id: 12, cost: 1), Strike(id: 11, cost: 2) };
        var cheaper = SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Add, Amount: -2) { Type = SimCardType.Attack }));
        Assert.False(cheaper.AnyUnmodelled);
        Assert.True(cheaper.DeadInAll(enemyId: 1));
        // A Skill isn't one: -1 on Attacks only leaves the Strike at 1, the Defend at 1: a roll.
        var tied = SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Add, Amount: -1) { Type = SimCardType.Attack }));
        Assert.True(tied.DeadInAny(enemyId: 1));
        Assert.False(tied.DeadInAll(enemyId: 1));
        // Bullet Time: SetToFreeThisTurn on each card of your hand: both free, a roll.
        var free = SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Free, Amount: 0)));
        Assert.True(free.DeadInAny(enemyId: 1));
        Assert.False(free.DeadInAll(enemyId: 1));
    }

    [Fact]
    public void ACostItCantWorkOutOrACardYouPickIsUnknownWhereSomethingReadsIt()
    {
        var state = Board();
        state.You.AutoHand = new() { Defend(id: 12, cost: 0), Strike(id: 11, cost: 2) };
        // A cost raised from 0 (an earlier modifier may have taken it below 0 before the clamp), Snecko Oil's roll, your pick (Transfigure's +1).
        Assert.True(SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Add, Amount: 1))).AnyUnmodelled);
        Assert.True(SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.NotRead, Amount: 0))).AnyUnmodelled);
        Assert.True(SimEngine.Run(state, Changing(new ChangeCostsAction(CostsOf.Picked, CostChange.Add, Amount: 1))).AnyUnmodelled);
        // Nothing reads your hand's costs (no auto-play from it): nothing changes, nothing unknown.
        var plain = Board();
        plain.You.Simpleton = 0;
        foreach (var action in new[] { new ChangeCostsAction(CostsOf.Picked, CostChange.Add, Amount: 1), new ChangeCostsAction(CostsOf.EveryInHand, CostChange.NotRead, Amount: 0),
                     new ChangeCostsAction(CostsOf.MadeOfAClass, CostChange.Set, Amount: 0) { Made = "AdaptiveStrike" } })
            Assert.False(SimEngine.Run(plain, Changing(action)).AnyUnmodelled);
        // An X cost and a cost below 0 before any modifier (Unplayable) keep their own: the Defend's 1 to 0 makes it Simpleton's, the X card stays last.
        var odd = Board();
        odd.You.AutoHand = new() { Defend(id: 12, cost: 1), new SimHandCard { Id = 13, Name = "Whirlwind", IsAttack = true, Cost = 999999999, Card = new SimCard("Whirlwind", SimCardType.Attack) } };
        Assert.False(SimEngine.Run(odd, Changing(new ChangeCostsAction(CostsOf.EveryInHand, CostChange.Set, Amount: 0))).AnyUnmodelled);
    }

    [Fact]
    public void APowersOwnMethodAddsToTheValueOfTheCopyItApplied()
    {
        // CrimsonMantle.OnPlay: PowerCmd.Apply<CrimsonMantlePower>, then its IncrementSelfDamage(): DynamicVars["SelfDamage"].BaseValue++, its read model's
        // own value (Var.SelfDamage, which its AfterPlayerTurnStart reads). From where a new one starts (its canonical value), then one more each time.
        var mantle = Assert.IsType<ReadModel>(SimModels.Get(PowerId.CrimsonMantle.Name));
        var field = HookField.VarPrefix + "SelfDamage";
        var start = (int)mantle.Spec.Values().OfType<HookField>().First(value => value.Field == field).Canonical;
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new List<int> { 4 } } } };
        var apply = new ApplyPowerAction(PowerId.CrimsonMantle, Amount: 1) { To = ApplyPowerAction.Where.You };
        var increment = new SetAppliedPowerVarAction(PowerId.CrimsonMantle, Var: "SelfDamage", Value: 1) { Adds = true };
        var once = After(state, Play(Card("CrimsonMantle", SimCardType.Power), target: Who.None, plays: 1, apply, increment)).Single();
        Assert.Equal(start + 1, SimEngine.FieldsOf(once, Who.You)[mantle.FieldKey(field)]);
        var twice = After(once, Play(Card("CrimsonMantle", SimCardType.Power), target: Who.None, plays: 1, apply, increment)).Single();
        Assert.Equal(start + 2, SimEngine.FieldsOf(twice, Who.You)[mantle.FieldKey(field)]);
        Assert.Null(twice.Unmodelled);
    }
}
