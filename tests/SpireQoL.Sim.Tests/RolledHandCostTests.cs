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

    [Fact]
    public void TwoOutcomesAPassGivesOneCostAddTheirChances()
    {
        // Curious 1 (CuriousPower.TryModifyEnergyCostInCombat: its owner's Powers that cost more than 0 cost 1 less): a Power rolled to 0, 1, 2 or 3 costs 0 in
        // two outcomes of the four (0 and 1), 1 or 2 in one each. Beside a card at 0 that isn't rolled, Simpleton's pick is the Power where it costs 0 and the
        // game's pick of the two falls on it: 1/2 × 1/2. The other card is the rest, 3/4.
        var state = Board();
        state.You.HandCount = 2;
        state.You.Powers = state.You.Powers.With(PowerId.Curious, amount: 1);
        var power = Strike(id: 11, cost: 2, damage: 1);
        power.IsAttack = false;
        power.Card = new SimCard("Strike11", SimCardType.Power);
        state.You.AutoHand = new() { power.WithRolledCosts([0, 1, 2, 3]), Strike(id: 12, cost: 0, damage: 2) };
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0.25, outcome.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 99).Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(0.75, outcome.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 98).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void MummifiedHandsSplitWeighsEachWayByItsCardsChanceOfCosting()
    {
        // MummifiedHand.AfterCardPlayed picks among the cards that cost (NextItem: each as likely). A card rolled to 0..3 costs in three outcomes of four; a
        // card at 2 always does. It costs (3/4): the pick is either card, 3/8 each; it doesn't (1/4): the pick is the card at 2. So the rolled card is the free
        // one 3/8 of the time and the card at 2 5/8, of the weight the branch had (here a half).
        var state = Board();
        state.You.HandCount = 2;
        state.Weight = 0.5;
        state.You.AutoHand = new() { Strike(id: 11, cost: 2, damage: 1).WithRolledCosts([0, 1, 2, 3]), Strike(id: 12, cost: 2, damage: 2) };
        var branches = SimEngine.FreeInHand(state, Who.You, played: 7).ToList();
        Assert.Equal(0.5, branches.Sum(branch => branch.Weight), precision: 9);
        // The card at 2 left costing 2 is the ways the rolled card is the free one.
        var rolledFree = branches.Where(branch => branch.You.AutoHand!.Single(card => card.Id == 12).LocalCost == 2).ToList();
        Assert.All(rolledFree, branch => Assert.Equal(0, branch.You.AutoHand!.Single(card => card.Id == 11).LocalCost));
        Assert.Equal(0.5 * 3 / 8, rolledFree.Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(0.5 * 5 / 8, branches.Where(branch => branch.You.AutoHand!.Single(card => card.Id == 12).LocalCost == 0).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ARolledCostIsKnownWhereThePassesGiveEveryOutcomeTheSame()
    {
        // HandCost of a card whose roll isn't read yet (decision #533): Free Attack makes every Attack cost 0, so each outcome costs 0 and the cost is known; with
        // no pass it's one of four, so it isn't. Curious 1 gives a Power rolled to 0 or 1 the same 0, and one rolled to 0, 1 or 2 two costs.
        var strike = Strike(id: 11, cost: 2, damage: 1).WithRolledCosts([0, 1, 2, 3]);
        var free = Board();
        free.You.Powers = free.You.Powers.With(PowerId.FreeAttack, 1);
        Assert.Equal(0, SimEngine.HandCost(free, Who.You, strike));
        Assert.Null(SimEngine.HandCost(Board(), Who.You, strike));
        var curious = Board();
        curious.You.Powers = curious.You.Powers.With(PowerId.Curious, amount: 1);
        var power = Strike(id: 12, cost: 1, damage: 2);
        power.IsAttack = false;
        power.Card = new SimCard("Strike12", SimCardType.Power);
        Assert.Equal(0, SimEngine.HandCost(curious, Who.You, power.WithRolledCosts([0, 1])));
        Assert.Null(SimEngine.HandCost(curious, Who.You, power.WithRolledCosts([0, 1, 2])));
    }

    [Fact]
    public void MummifiedHandSplitsOnAsManyRolledCardsAsItFollows()
    {
        // Six cards whose rolls decide whether each is among Mummified Hand's pick (MostRolledCostingSplit): each way is followed (64 before the pick), none
        // unknown, the weights adding to the branch's; a seventh is past it (MoreRolledCardsThanMummifiedHandsSplitFollowsAreUnknown).
        var state = Board();
        state.You.HandCount = 6;
        state.You.AutoHand = Enumerable.Range(0, 6).Select(index => Strike(id: 11 + index, cost: 2, damage: index + 1).WithRolledCosts([0, 1, 2, 3])).ToList();
        var branches = SimEngine.FreeInHand(state, Who.You, played: 7).ToList();
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(1, branches.Sum(branch => branch.Weight), precision: 9);
    }
}
