using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Snecko Oil's roll of the costs in your hand followed with its exact chances (decision #533): SneckoOil.OnUse sets each card of your hand that isn't
/// X-cost and costs 0 or more before any modifier to Rng.CombatEnergyCosts.NextInt(4) this turn (SetThisTurnOrUntilPlayed: CostChange.Roll). Each card's
/// cost is then each of 0 to 3 as likely, apart from the others', and what reads it branches on what it needs: Simpleton's pick of the cheapest as your
/// turn ends is each card's exact chance (checked here against every outcome of every roll together on small hands), Mummified Hand's pick a branch on
/// whether each card costs. A second read after Simpleton's pick, which says something of every roll together, is unknown with its reason.
/// </summary>
public class RolledHandCostTests
{
    private const int XCost = 999999999;

    private static SimState Board(int simpleton = 1)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 100 } } };
        state.You.HandCount = 6;
        state.You.Simpleton = simpleton;
        return state;
    }

    /// <summary>A Strike of <paramref name="damage"/> (each card its own, so the enemy's HP tells which card Simpleton played).</summary>
    private static SimHandCard Strike(int id, int cost, int damage) => new()
    {
        Id = id, Name = "Strike" + id, IsAttack = true, Cost = cost, LocalCost = cost == XCost ? null : cost, Card = new SimCard("Strike" + id, SimCardType.Attack),
        Plays = { new SimPlay { Name = "Strike" + id, IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = damage }, Hits = 1, HandCard = id, HandDelta = -1 } },
    };

    private static ChangeCostsAction SneckoRoll => new(CostsOf.EveryInHand, CostChange.Roll, Amount: 4);

    private static SimScript Snecko(SimCardType type = SimCardType.Skill) =>
        Play(new SimCard("Snecko Oil", type) { OthersInHandCost = true, HandId = 7 }, target: Who.None, plays: 1, SneckoRoll);

    /// <summary>Every outcome of every card's roll together (4^n), Simpleton's pick each as likely among the cheapest: each card's chance of being played.</summary>
    private static double[] BruteForceCheapest(int[] baseCosts)
    {
        var chances = new double[baseCosts.Length];
        var rolled = baseCosts.Select((cost, index) => (cost, index)).Where(card => card.cost != XCost && card.cost >= 0).Select(card => card.index).ToArray();
        var outcomes = (int)Math.Pow(4, rolled.Length);
        for (var outcome = 0; outcome < outcomes; outcome++)
        {
            var costs = (int[])baseCosts.Clone();
            var digits = outcome;
            foreach (var index in rolled)
            {
                costs[index] = digits % 4;
                digits /= 4;
            }
            var lowest = costs.Min();
            var cheapest = Enumerable.Range(0, costs.Length).Where(index => costs[index] == lowest).ToList();
            foreach (var index in cheapest) chances[index] += 1.0 / outcomes / cheapest.Count;
        }
        return chances;
    }

    public static IEnumerable<object[]> Hands() => new[]
    {
        new object[] { new[] { 2 } },
        new object[] { new[] { 1, 3 } },
        new object[] { new[] { 0, 2, XCost } },
        new object[] { new[] { 1, 1, 1 } },
        new object[] { new[] { 3, 0, 2, 1 } },
        new object[] { new[] { 2, XCost, 1, 1, 0 } },
    };

    [Theory]
    [MemberData(nameof(Hands))]
    public void SimpletonsPickAmongRolledCostsIsEachCardsExactChance(int[] baseCosts)
    {
        var state = Board();
        state.You.AutoHand = baseCosts.Select((cost, index) => Strike(id: 11 + index, cost, damage: 1 << index)).ToList();
        var outcome = SimEngine.Run(state, Snecko());
        Assert.False(outcome.AnyUnmodelled);
        var expected = BruteForceCheapest(baseCosts);
        for (var index = 0; index < baseCosts.Length; index++)
        {
            var damage = 1 << index;
            Assert.Equal(expected[index], outcome.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 100 - damage).Sum(branch => branch.Weight), precision: 9);
        }
        Assert.Equal(1, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ACostBelowZeroIsntRolled()
    {
        // SneckoOil.OnUse rolls only a card whose cost before any modifier is 0 or more (GetWithModifiers(None) >= 0): one below 0 keeps it, and is
        // Simpleton's cheapest whatever the other card rolls.
        var state = Board();
        state.You.AutoHand = new() { Strike(id: 11, cost: -1, damage: 7), Strike(id: 12, cost: 2, damage: 6) };
        var outcome = SimEngine.Run(state, Snecko());
        Assert.False(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.Equal(93, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void AReadAfterSimpletonsPickOfRolledCostsIsUnknown()
    {
        // Two picks: the first is each card's exact chance; what it didn't pick says something of every roll together (the cheapest was the one it
        // took), so the second pick's read of the rolls left is unknown, with its reason, never the chances the cards had apart.
        var state = Board(simpleton: 2);
        state.You.AutoHand = new() { Strike(id: 11, cost: 1, damage: 1), Strike(id: 12, cost: 1, damage: 2), Strike(id: 13, cost: 1, damage: 4) };
        var outcome = SimEngine.Run(state, Snecko());
        Assert.True(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.RolledCostReadAgain, branch.Unmodelled));
        // A mask over every roll (Free Attack: each Attack costs 0) needs no branch on them: both picks are known, each as likely.
        var masked = Board(simpleton: 2);
        masked.You.Powers = masked.You.Powers.With(PowerId.FreeAttack, 1);
        masked.You.AutoHand = new() { Strike(id: 11, cost: 1, damage: 1), Strike(id: 12, cost: 2, damage: 2) };
        var free = SimEngine.Run(masked, Snecko());
        Assert.DoesNotContain(free.Branches, branch => branch.Unmodelled == SimEngine.RolledCostReadAgain);
    }

    [Fact]
    public void ACardTheFirstPickCouldNeverTakeKeepsItsRoll()
    {
        // A card at 0 that isn't rolled (an X cost isn't; here a cost below 0, which Simpleton takes first) and a rolled card: the pick never reads the
        // roll, so a second pick reads it apart, exactly.
        var state = Board(simpleton: 2);
        state.You.AutoHand = new() { Strike(id: 11, cost: -1, damage: 1), Strike(id: 12, cost: 2, damage: 2), Strike(id: 13, cost: XCost, damage: 4) };
        var outcome = SimEngine.Run(state, Snecko());
        Assert.False(outcome.AnyUnmodelled);
        // The rolled card (0 to 3) is always cheaper than the X cost: both picks known.
        Assert.All(outcome.Branches, branch => Assert.Equal(97, branch.Enemy(id: 1)!.Hp));
    }

    /// <summary>
    /// Every outcome of every card's roll together, then Mummified Hand's pick (each as likely among the cards that cost; none: nothing changes) made
    /// free, then Simpleton's pick of the cheapest: each card's chance of being played.
    /// </summary>
    private static double[] BruteForceMummifiedThenCheapest(int count)
    {
        var chances = new double[count];
        var outcomes = (int)Math.Pow(4, count);
        for (var outcome = 0; outcome < outcomes; outcome++)
        {
            var costs = new int[count];
            var digits = outcome;
            for (var i = 0; i < count; i++)
            {
                costs[i] = digits % 4;
                digits /= 4;
            }
            var costing = Enumerable.Range(0, count).Where(index => costs[index] > 0).ToList();
            var frees = costing.Count == 0 ? new List<int?> { null } : costing.Select(index => (int?)index).ToList();
            foreach (var free in frees)
            {
                var after = (int[])costs.Clone();
                if (free is { } freed) after[freed] = 0;
                var lowest = after.Min();
                var cheapest = Enumerable.Range(0, count).Where(index => after[index] == lowest).ToList();
                foreach (var index in cheapest) chances[index] += 1.0 / outcomes / frees.Count / cheapest.Count;
            }
        }
        return chances;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MummifiedHandsPickAmongRolledCostsIsExact(int count)
    {
        // A Power played rolls the hand (Snecko Oil's roll on the play, for the test), then Mummified Hand makes a random card that costs free: whether
        // each rolled card costs is a branch, the pick in each; then Simpleton's pick reads the rolls held to those outcomes.
        var state = Board();
        state.You.Relics = state.You.Relics.With(RelicId.MummifiedHand, amount: 0, data: 0);
        state.You.AutoHand = Enumerable.Range(0, count).Select(index => Strike(id: 11 + index, cost: 2, damage: 1 << index)).ToList();
        // The hand is the cards listed (Mummified Hand picks among your whole hand: decision #615).
        state.You.HandCount = count;
        var outcome = SimEngine.Run(state, Snecko(SimCardType.Power));
        Assert.False(outcome.AnyUnmodelled);
        var expected = BruteForceMummifiedThenCheapest(count);
        for (var index = 0; index < count; index++)
        {
            var damage = 1 << index;
            Assert.Equal(expected[index], outcome.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 100 - damage).Sum(branch => branch.Weight), precision: 9);
        }
    }

    [Fact]
    public void MoreRolledCardsThanMummifiedHandsSplitFollowsAreUnknown()
    {
        var state = Board();
        state.You.HandCount = 7;
        state.You.Relics = state.You.Relics.With(RelicId.MummifiedHand, amount: 0, data: 0);
        state.You.AutoHand = Enumerable.Range(0, 7).Select(index => Strike(id: 11 + index, cost: 2, damage: index + 1)).ToList();
        var outcome = SimEngine.Run(state, Snecko(SimCardType.Power));
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.RolledCostingTooMany, branch.Unmodelled));
    }
}
