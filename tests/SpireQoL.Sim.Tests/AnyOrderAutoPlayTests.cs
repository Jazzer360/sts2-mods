using System.Reflection;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An auto-play of an unordered pile's cards whose plays commute is one branch per set of cards (decision #679: SimEngine.AutoPlayInAnyOrder): every
/// order of a set reaches the same state, so the set is followed once, weighted by the chance of drawing it. Held here to following every order
/// (SimWork.EveryOrder) on generated piles and boards, and shown keeping the orders where a card's play or a listener can tell them apart.
/// </summary>
public class AnyOrderAutoPlayTests
{
    private readonly ITestOutputHelper _out;
    public AnyOrderAutoPlayTests(ITestOutputHelper output) => _out = output;

    private static SimCardPlay PlayOf(string name, SimCardType type, int target) =>
        new(new SimCard(name, type), Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true);

    /// <summary>A pile card whose play is <paramref name="hits"/> hits of <paramref name="damage"/> at its target, one play per enemy it can be aimed at.</summary>
    private static SimDrawCard Attack(string key, int damage, int hits, IReadOnlyList<int> enemies) => new(key)
    {
        FromPile = new SimHandCard
        {
            Name = key, IsAttack = true,
            Plays = enemies.Select(enemy => new SimPlay
            {
                Name = key, IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = enemy, Card = PlayOf(key, SimCardType.Attack, enemy),
                Body = { new AttackAction(hits, SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [enemy] = damage } }) },
            }).ToList(),
        },
    };

    private static SimDrawCard Block(string key, int block) => new(key)
    {
        FromPile = new SimHandCard
        {
            Name = key,
            Plays = { new SimPlay { Name = key, AutoPlay = true, HandDelta = 0, TargetId = Who.None, Card = PlayOf(key, SimCardType.Skill, Who.None),
                Body = { new GainBlockAction(Times: 1, block, SimProps.Move) } } },
        },
    };

    /// <summary>A card with no play (a Status): into the discard pile unplayed.</summary>
    private static SimDrawCard Unplayable(string key) => new(key) { FromPile = new SimHandCard { Name = key } };

    /// <summary>A Skill that puts Vulnerable on its target: a power applied, so its play isn't one that commutes.</summary>
    private static SimDrawCard Vulnerable(string key, IReadOnlyList<int> enemies) => new(key)
    {
        FromPile = new SimHandCard
        {
            Name = key,
            Plays = enemies.Select(enemy => new SimPlay
            {
                Name = key, AutoPlay = true, HandDelta = 0, TargetId = enemy, Card = PlayOf(key, SimCardType.Skill, enemy),
                Body = { new ApplyPowerAction(PowerId.Vulnerable, Amount: 2) { Debuff = true } },
            }).ToList(),
        },
    };

    /// <summary>Cascade playing <paramref name="count"/> cards off your draw pile (CardPileCmd.AutoPlayFromDrawPile, Top), then to your discard pile.</summary>
    private static SimScript Cascade(int count) => SimScript.Of(new SimPlay
    {
        Name = "Cascade", HandCard = 7, HandDelta = -1,
        Card = new SimCardPlay(new SimCard("Cascade", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new AutoPlayFromDrawAction(count) },
    });

    private static SimState Board(List<SimDrawGroup> rest, IReadOnlyList<(int Id, int Hp, int Block)> enemies, List<SimDrawGroup>? discard = null)
    {
        var state = new SimState();
        foreach (var (id, hp, block) in enemies) state.Enemies.Add(new SimEnemy { Id = id, Name = $"E{id}", Hp = hp, MaxHp = hp, Block = block });
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = rest, Discard = discard ?? new() };
        return state;
    }

    /// <summary>The outcome's branches as their keys and weights, in one order: two runs reach the same states with the same chances when these match.</summary>
    private static List<(long Key, double Weight)> Branches(SimOutcome outcome) =>
        outcome.Branches.GroupBy(branch => branch.Key()).Select(group => (group.Key, group.Sum(branch => branch.Weight))).OrderBy(branch => branch.Key).ToList();

    private static (SimOutcome AnyOrder, SimOutcome EveryOrder) BothWays(SimState state, int count)
    {
        var anyOrder = SimEngine.Run(SimState.FromJson(state.ToJson()), Cascade(count), new SimWork());
        var everyOrder = SimEngine.Run(SimState.FromJson(state.ToJson()), Cascade(count), new SimWork { EveryOrder = true });
        return (anyOrder, everyOrder);
    }

    private static void SameOutcome(SimOutcome anyOrder, SimOutcome everyOrder, string what)
    {
        var mine = Branches(anyOrder);
        var theirs = Branches(everyOrder);
        Assert.True(mine.Count == theirs.Count, $"{what}: {mine.Count} branches, every order {theirs.Count}");
        for (var i = 0; i < mine.Count; i++)
        {
            Assert.True(mine[i].Key == theirs[i].Key, $"{what}: branch {i} differs");
            Assert.True(Math.Abs(mine[i].Weight - theirs[i].Weight) < 1e-9, $"{what}: branch {i}'s chance {mine[i].Weight} against {theirs[i].Weight}");
        }
    }

    /// <summary>Block on a quarter of the enemies: an enemy's block keeps a set with an attack in every order (which hits it takes whole depends on it).</summary>
    private static int EnemyBlock(Random random) => random.Next(4) == 0 ? random.Next(1, 8) : 0;

    [Fact]
    public void EveryOrderOfACommutingSetReachesTheOneBranch()
    {
        // Generated piles of attacks, block and Status cards, on boards with powers whose damage and block terms read only the powers (Strength,
        // Dexterity, Vulnerable, Weak, Frail), one or two enemies, some with block, counts up to past the pile (a shuffle, then card by card).
        var random = new Random(679);
        var reduced = 0;
        for (var run = 0; run < 120; run++)
        {
            var enemies = random.Next(2) == 0
                ? new List<(int, int, int)> { (1, 500, EnemyBlock(random)) }
                : new List<(int, int, int)> { (1, 500, EnemyBlock(random)), (2, 500, EnemyBlock(random)) };
            var ids = enemies.Select(enemy => enemy.Item1).ToList();
            var rest = new List<SimDrawGroup>();
            var profiles = random.Next(2, 6);
            for (var i = 0; i < profiles; i++)
            {
                var card = random.Next(5) switch
                {
                    0 or 1 => Attack($"attack{i}", damage: random.Next(3, 10), hits: random.Next(1, 3), ids),
                    2 or 3 => Block($"block{i}", block: random.Next(3, 9)),
                    _ => Unplayable($"status{i}"),
                };
                rest.Add(new SimDrawGroup(card, random.Next(1, 4)));
            }
            var state = Board(rest, enemies, discard: new() { new SimDrawGroup(Block("discarded", block: 4), 2) });
            if (random.Next(2) == 0) state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: random.Next(1, 4));
            if (random.Next(2) == 0) state.You.Powers = state.You.Powers.With(PowerId.Dexterity, amount: random.Next(1, 3));
            if (random.Next(3) == 0) state.You.Powers = state.You.Powers.With(PowerId.Frail, amount: 2);
            if (random.Next(2) == 0) state.MutableEnemy(1)!.Powers = state.Enemy(1)!.Powers.With(PowerId.Vulnerable, amount: 2);
            if (random.Next(3) == 0) state.You.Powers = state.You.Powers.With(PowerId.Weak, amount: 2);
            var count = random.Next(2, state.You.Draw!.RestCount + 3);
            var (anyOrder, everyOrder) = BothWays(state, count);
            Assert.False(everyOrder.Truncated);
            SameOutcome(anyOrder, everyOrder, $"run {run}: {count} of {string.Join(", ", rest.Select(group => $"{group.Card.Key}×{group.Count}"))}");
            if (anyOrder.Steps < everyOrder.Steps) reduced++;
        }
        _out.WriteLine($"{reduced} of 120 followed as sets");
        Assert.True(reduced >= 70, $"only {reduced} of 120 boards were followed as sets"); // 74 (2026-12-08)
    }

    [Fact]
    public void ASetOfTenOffThirteenIsOneBranchPerSet()
    {
        // Thirteen different block cards, ten played: 286 sets of ten (13 choose 10), each of their orders (13!/3!, about a billion) the same state.
        var rest = Enumerable.Range(0, 13).Select(index => new SimDrawGroup(Block($"block{index}", block: 1 << (index % 6)), 1)).ToList();
        var outcome = SimEngine.Run(Board(rest, new[] { (1, 100, 0) }), Cascade(10), new SimWork());
        _out.WriteLine($"steps {outcome.Steps}, copies {outcome.Copies}, most held {outcome.PeakHeld}, {outcome.Branches.Count} branches");
        Assert.False(outcome.Truncated);
        Assert.Equal(1.0, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
        Assert.All(outcome.Branches, branch => Assert.Equal(3, branch.You.Draw!.RestCount));
        // Each set's block is its own: the most is the ten biggest.
        Assert.Equal(rest.Select(group => group.Card.FromPile!.Plays[0].Body.OfType<GainBlockAction>().Single().Base).OrderDescending().Take(10).Sum(),
            outcome.Branches.Max(branch => branch.You.Block));
    }

    [Fact]
    public void ACardThatAppliesAPowerKeepsItsOrders()
    {
        // Vulnerable before the Strike makes it hit 9, after it 6: two outcomes, each half the time (the Strike first, or the Vulnerable first).
        var ids = new[] { 1 };
        var strike = Attack("strike", damage: 6, hits: 1, ids);
        var bash = Vulnerable("vulnerable", ids);
        Assert.True(SimEngine.PlaysInAnyOrder(strike, forceExhaust: false, upgrade: false));
        Assert.False(SimEngine.PlaysInAnyOrder(bash, forceExhaust: false, upgrade: false));
        var state = Board(new() { new SimDrawGroup(strike, 1), new SimDrawGroup(bash, 1) }, new[] { (1, 100, 0) });
        var (anyOrder, everyOrder) = BothWays(state, count: 2);
        SameOutcome(anyOrder, everyOrder, "Strike and Vulnerable");
        Assert.Equal(everyOrder.Steps, anyOrder.Steps);
        Assert.Equal(0.5, anyOrder.Chance(branch => branch.Enemy(id: 1)!.Hp == 100 - 9).Low, precision: 9);
        Assert.Equal(0.5, anyOrder.Chance(branch => branch.Enemy(id: 1)!.Hp == 100 - 6).Low, precision: 9);
    }

    [Fact]
    public void AListenerThatCountsThePlaysKeepsTheirOrders()
    {
        // Pen Nib one attack from its doubling (AfterCardPlayed counts the attacks; its term doubles the tenth): the attack played second is doubled,
        // so a 5 and an 8 deal 5 + 16 or 8 + 10, half the time each.
        var ids = new[] { 1 };
        var state = Board(new() { new SimDrawGroup(Attack("five", damage: 5, hits: 1, ids), 1), new SimDrawGroup(Attack("eight", damage: 8, hits: 1, ids), 1) }, new[] { (1, 100, 0) });
        state.You.Relics = state.You.Relics.With(RelicId.PenNib, amount: 8);
        SimEngine.SetField(state, Who.You, RelicId.PenNib.Name + ".AttacksPlayed", 8);
        Assert.False(BlindToOrder(state, cards: 2));
        var (anyOrder, everyOrder) = BothWays(state, count: 2);
        SameOutcome(anyOrder, everyOrder, "Pen Nib");
        Assert.Equal(0.5, anyOrder.Chance(branch => branch.Enemy(id: 1)!.Hp == 100 - 5 - 16).Low, precision: 9);
        Assert.Equal(0.5, anyOrder.Chance(branch => branch.Enemy(id: 1)!.Hp == 100 - 8 - 10).Low, precision: 9);
    }

    [Fact]
    public void AKillSendsTheSetBackToEveryOrder()
    {
        // The enemy dies to the second attack in some orders: the attacks after it aren't played. Followed in every order, as before (the plays as a set
        // made first, then left: more steps than every order alone).
        var ids = new[] { 1, 2 };
        var rest = new List<SimDrawGroup> { new(Attack("big", damage: 9, hits: 1, ids), 2), new(Block("block", block: 5), 2), new(Attack("small", damage: 3, hits: 1, ids), 1) };
        var state = Board(rest, new[] { (1, 12, 0), (2, 40, 0) });
        var (anyOrder, everyOrder) = BothWays(state, count: 4);
        SameOutcome(anyOrder, everyOrder, "a kill");
        Assert.True(anyOrder.Steps > everyOrder.Steps);
    }

    [Fact]
    public void EveryHookIsPlacedForAPlayInAnyOrder()
    {
        // Each of SimModel's hooks is one a play runs, a damage or block term, or one such plays never run: a new hook is placed before it's trusted.
        var notHooks = new HashSet<string> { nameof(SimModel.OutcomeTab), nameof(SimModel.HarmfulFor), nameof(SimModel.MayActOnTheEnemiesSide), nameof(SimModel.StaysOnDeadOwner),
            nameof(SimModel.RunsForEachPileCopy) };
        var hooks = typeof(SimModel).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.IsVirtual && !method.IsFinal && !method.IsSpecialName && method.DeclaringType == typeof(SimModel) && !notHooks.Contains(method.Name))
            .Select(method => method.Name).Distinct().ToList();
        foreach (var hook in hooks)
        {
            var places = new[] { SimEngine.HooksInAPlay, SimEngine.TermHooks, SimEngine.HooksOutsideAnyOrderPlays }.Count(set => set.Contains(hook));
            Assert.True(places == 1, $"{hook} is in {places} of the lists");
        }
        foreach (var name in SimEngine.HooksInAPlay.Concat(SimEngine.TermHooks).Concat(SimEngine.HooksOutsideAnyOrderPlays))
            Assert.Contains(name, hooks);
    }

    [Fact]
    public void ThePowersTermsThatReadOnlyThePowersLetAPlayBeInAnyOrder()
    {
        // Strength's, Dexterity's, Vulnerable's, Weak's and Frail's terms read their amounts and the damage's or block's own facts.
        foreach (var power in new[] { PowerId.Strength, PowerId.Dexterity, PowerId.Vulnerable, PowerId.Weak, PowerId.Frail })
        {
            var state = Board(new(), new[] { (1, 50, 0) });
            state.You.Powers = state.You.Powers.With(power, amount: 2);
            Assert.True(BlindToOrder(state, cards: 2), power.ToString());
        }
    }

    /// <summary>The board's listeners can't tell the order of a set of <paramref name="cards"/> of its draw pile's cards (decision #681).</summary>
    private static bool BlindToOrder(SimState state, int cards) =>
        SimEngine.ListenersBlindToOrder(state, SimEngine.CandidatesOf(state.You.Draw!.Rest, Who.You, cards, upgrade: false), cards);

    // ------------------------------------------------------------------ each listener's footprint on the plays (decision #681)

    private static void Relic(SimState state, RelicId relic, string field, int value)
    {
        state.You.Relics = state.You.Relics.With(relic, amount: 1);
        SimEngine.SetField(state, Who.You, relic.Name + "." + field, value);
    }

    [Fact]
    public void ACounterThatOnlyAddsLetsTheSetThrough()
    {
        // Nunchaku one attack from its tenth: its count ends at the same number in any order, and its energy is gained once whichever attack is tenth.
        // Kusarigama two from its third: its 6 damage is dealt once, whichever attack is third. Mummified Hand acts on a Power played, which no card of
        // the set is.
        var ids = new[] { 1 };
        var rest = new List<SimDrawGroup> { new(Attack("five", damage: 5, hits: 1, ids), 1), new(Attack("eight", damage: 8, hits: 1, ids), 1), new(Block("block", block: 4), 1) };
        var state = Board(rest, new[] { (1, 100, 0) });
        Relic(state, RelicId.Nunchaku, "AttacksPlayed", 9);
        Relic(state, RelicId.Kusarigama, "AttacksPlayedThisTurn", 1);
        state.You.Relics = state.You.Relics.With(RelicId.MummifiedHand, amount: 1);
        Assert.True(BlindToOrder(state, cards: 3));
        var (anyOrder, everyOrder) = BothWays(state, count: 3);
        SameOutcome(anyOrder, everyOrder, "Nunchaku, Kusarigama and Mummified Hand");
        Assert.True(anyOrder.Steps < everyOrder.Steps);
        Assert.Equal(1.0, anyOrder.Chance(branch => branch.Enemy(id: 1)!.Hp == 100 - 5 - 8 - 6).Low, precision: 9);
    }

    [Fact]
    public void PenNibLetsTheSetThroughWhereNoPlayOfItIsTheTenthAttack()
    {
        // Pen Nib at 5 with two attacks: no play of the set reaches its tenth, so its term doubles none of them in any order. At 8 the second attack
        // is the tenth, which one depends on the order: kept in every order. At 7 the set brings it to 9, where its term asks whether the damage's card
        // is being played (a card in your hand shows its doubling then): a different term from the one at 7 and 8, so kept in every order too.
        var ids = new[] { 1 };
        foreach (var (played, blind) in new[] { (5, true), (0, true), (7, false), (8, false), (9, false) })
        {
            var rest = new List<SimDrawGroup> { new(Attack("five", damage: 5, hits: 1, ids), 1), new(Attack("eight", damage: 8, hits: 1, ids), 1), new(Block("block", block: 4), 1) };
            var state = Board(rest, new[] { (1, 100, 0) });
            Relic(state, RelicId.PenNib, "AttacksPlayed", played);
            Assert.True(blind == BlindToOrder(state, cards: 3), $"Pen Nib at {played}");
            var (anyOrder, everyOrder) = BothWays(state, count: 3);
            SameOutcome(anyOrder, everyOrder, $"Pen Nib at {played}");
        }
    }

    [Fact]
    public void EveryOrderOfASetWithCountingRelicsReachesTheOneBranch()
    {
        // Generated piles of attacks, block and Status cards with Pen Nib, Nunchaku, Kusarigama and Mummified Hand at any count, one or two enemies (the
        // two: Kusarigama's damage at a random one), some with block: every one the same branches and weights as every order.
        var random = new Random(681);
        var reduced = 0;
        for (var run = 0; run < 120; run++)
        {
            var enemies = random.Next(2) == 0
                ? new List<(int, int, int)> { (1, 500, EnemyBlock(random)) }
                : new List<(int, int, int)> { (1, 500, EnemyBlock(random)), (2, 500, EnemyBlock(random)) };
            var ids = enemies.Select(enemy => enemy.Item1).ToList();
            var rest = new List<SimDrawGroup>();
            var profiles = random.Next(2, 6);
            for (var i = 0; i < profiles; i++)
            {
                var card = random.Next(5) switch
                {
                    0 or 1 => Attack($"attack{i}", damage: random.Next(3, 10), hits: random.Next(1, 3), ids),
                    2 or 3 => Block($"block{i}", block: random.Next(3, 9)),
                    _ => Unplayable($"status{i}"),
                };
                rest.Add(new SimDrawGroup(card, random.Next(1, 4)));
            }
            var state = Board(rest, enemies, discard: new() { new SimDrawGroup(Block("discarded", block: 4), 2) });
            if (random.Next(2) == 0) Relic(state, RelicId.PenNib, "AttacksPlayed", random.Next(10));
            if (random.Next(2) == 0) Relic(state, RelicId.Nunchaku, "AttacksPlayed", random.Next(10));
            if (random.Next(2) == 0) Relic(state, RelicId.Kusarigama, "AttacksPlayedThisTurn", random.Next(3));
            if (random.Next(2) == 0) state.You.Relics = state.You.Relics.With(RelicId.MummifiedHand, amount: 1);
            if (random.Next(2) == 0) state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: random.Next(1, 4));
            if (random.Next(3) == 0) state.MutableEnemy(1)!.Powers = state.Enemy(1)!.Powers.With(PowerId.Vulnerable, amount: 2);
            var count = random.Next(2, state.You.Draw!.RestCount + 3);
            var (anyOrder, everyOrder) = BothWays(state, count);
            Assert.False(everyOrder.Truncated);
            SameOutcome(anyOrder, everyOrder, $"run {run}: {count} of {string.Join(", ", rest.Select(group => $"{group.Card.Key}×{group.Count}"))}");
            if (anyOrder.Steps < everyOrder.Steps) reduced++;
        }
        _out.WriteLine($"{reduced} of 120 followed as sets");
        Assert.True(reduced >= 60, $"only {reduced} of 120 boards were followed as sets"); // 68 (2026-12-08)
    }
}
