using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Interchangeable creatures a death adds (decision #580): Infested's four Wrigglers are the same monster (Wriggler, StartStunned set on each before
/// CreatureCmd.Add), each joining with an HP none before it took (decision #276), so the 120 orders of four of 17 to 21 are 5 sets, given lowest first.
/// What the merge may not change: the outcomes' HP lost, deaths, the enemies on the board and the spawns' HPs as a set, each with its chance, the
/// kills a tab reads; the test switch (SimEngine.KeepingSpawnOrders) runs the same board with every order kept to compare.
/// </summary>
public class SpawnOrderTests
{
    private static SimOrb Lightning() => new() { Kind = OrbKind.Lightning, Passive = 4, Evoke = 9 };

    private static List<SimSpawn> Wrigglers(PowerSet? powers = null) => Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 17, 18, 19, 20, 21 })
        { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true, NextMoveId = "SPAWNED_MOVE", Powers = powers ?? PowerSet.Empty }).ToList();

    private static SimState Board(int orbs, int parasiteHp = 17, PowerSet? wrigglerPowers = null)
    {
        var state = new SimState { TurnNumber = 3 };
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.Enemies.Add(new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Monster = "PhrogParasiteElite", Hp = parasiteHp, Hits = new() { 4, 4, 4, 4 },
            Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1), Spawns = Wrigglers(wrigglerPowers),
        });
        state.You.OrbCapacity = Math.Max(1, orbs);
        state.You.Orbs = Enumerable.Range(0, orbs).Select(_ => Lightning()).ToList();
        return state;
    }

    private static SimPlay Attack(int damage, int hits = 1, SimPlay.Target mode = SimPlay.Target.Single)
    {
        var play = new SimPlay
        {
            Name = "Strike", IsAttack = true, HitTarget = mode, TargetId = 0, Hits = hits,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        };
        for (var enemy = 0; enemy <= 4; enemy++) play.HitDamage[enemy] = damage;
        return play;
    }

#if DEBUG
    /// <summary>Each outcome as what can be told apart without the spawns' order (you, the board's enemies, the spawns' HPs as a set), with its chance.</summary>
    private static Dictionary<string, double> Spread(SimOutcome outcome)
    {
        var spread = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var branch in outcome.Branches)
        {
            var board = string.Join(" ", branch.Enemies.Where(enemy => enemy.AddedBy == null)
                .Select(enemy => $"{enemy.Id}:{enemy.Hp}/{enemy.Block}/{enemy.DiedBeforeActing}/{enemy.Powers.Items.Length}"));
            var spawns = string.Join(" ", branch.Enemies.Where(enemy => enemy.AddedBy != null)
                .Select(enemy => $"{enemy.Hp}/{enemy.MaxHp}/{enemy.Block}/{enemy.Powers[PowerId.Strength]}/{enemy.Stunned}").Order(StringComparer.Ordinal));
            var key = $"you {branch.You.Hp} {branch.You.Block} {branch.You.Energy} {branch.Taken} {branch.Died}; board {board}; spawns {spawns}; {branch.Unmodelled}";
            spread[key] = spread.GetValueOrDefault(key) + branch.Weight;
        }
        return spread;
    }
#endif

    /// <summary>
    /// The board's outcomes merged against the same with every order kept (the test switch is the Debug build's: the Release build, which
    /// tools/SimProfile builds the tests in, only runs it).
    /// </summary>
    private static void SameOutcomes(SimState state, SimPlay? play)
    {
#if DEBUG
        SimOutcome every;
        using (SimEngine.KeepingSpawnOrders()) every = SimEngine.Run(state, play);
        var merged = SimEngine.Run(state, play);
        Assert.False(every.Truncated);
        Assert.False(merged.Truncated);
        var expected = Spread(every);
        var actual = Spread(merged);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, chance) in expected) Assert.Equal(chance, actual[key], tolerance: 1e-12);
        Assert.Equal(every.TakenMin, merged.TakenMin);
        Assert.Equal(every.TakenMax, merged.TakenMax);
        Assert.Equal(every.YouDieChance().Low, merged.YouDieChance().Low, tolerance: 1e-12);
        Assert.Equal(every.DeathSkullChance(enemyId: 0).Low, merged.DeathSkullChance(enemyId: 0).Low, tolerance: 1e-12);
        Assert.Equal(every.PlayKillsInAll, merged.PlayKillsInAll);
        Assert.Equal(every.KilledByPlayInAny.Count > 0, merged.KilledByPlayInAny.Count > 0);
        Assert.Equal(every.KilledByPlayInAll.Contains(0), merged.KilledByPlayInAll.Contains(0));
        Assert.Equal(every.UnmodelledReasons.Order(StringComparer.Ordinal), merged.UnmodelledReasons.Order(StringComparer.Ordinal));
        Assert.True(merged.Branches.Count <= every.Branches.Count);
#else
        Assert.False(SimEngine.Run(state, play).Truncated);
#endif
    }

    public static IEnumerable<object[]> Orbs() => new[] { new object[] { 0 }, new object[] { 3 }, new object[] { 4 }, new object[] { 5 } };

    [Theory]
    [MemberData(nameof(Orbs))]
    public void TheStreamsBoardEndsTheSameOverTheSetsAsOverTheOrders(int orbs)
    {
        // The dev stream's board (SimPerformanceTests' Phrog Parasite's Wrigglers): a Strike for 6 at the Parasite at 17, the orbs' 4s at random as the
        // turn ends; and ending the turn now.
        SameOutcomes(Board(orbs), play: null);
        SameOutcomes(Board(orbs), Attack(damage: 6));
    }

    [Theory]
    [MemberData(nameof(Orbs))]
    public void AnAttackOnEveryEnemyThatKillsSomeOfThemEndsTheSame(int orbs)
    {
        // Its first hit kills the Parasite, its second lands on the four Wrigglers one after another (AttackCommand.TargetingAllOpponents), killing those at
        // 17 and 18; then the orbs.
        SameOutcomes(Board(orbs), Attack(damage: 18, hits: 2, mode: SimPlay.Target.All));
        SameOutcomes(Board(orbs), Attack(damage: 10, hits: 3, mode: SimPlay.Target.All));
    }

    [Theory]
    [MemberData(nameof(Orbs))]
    public void RandomHitsEndTheSame(int orbs) => SameOutcomes(Board(orbs, parasiteHp: 5), Attack(damage: 9, hits: 5, mode: SimPlay.Target.Random));

    [Fact]
    public void KillRewardsAndStrengthAsTheyJoinEndTheSame()
    {
        // Gremlin Horn's energy and draw on each kill (read from its code), Philosopher's Stone's Strength on each creature as it joins.
        var state = Board(orbs: 3);
        state.You.Relics = state.You.Relics.With(RelicId.GremlinHorn, 0).With(RelicId.PhilosophersStone, 0);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Strength, amount: 1);
        SameOutcomes(state, Attack(damage: 18, hits: 2, mode: SimPlay.Target.All));
        SameOutcomes(state, Attack(damage: 9, hits: 4, mode: SimPlay.Target.Random));
    }

    [Fact]
    public void YourThornsKillingItInItsMoveEndsTheSame()
    {
        // The Parasite killed by your Thorns during its attack (DeathOrderTests): the Wrigglers join in the enemy turn's move, the rest of it reads them.
        var state = Board(orbs: 0, parasiteHp: 3);
        state.You.Thorns = 5;
        SameOutcomes(state, play: null);
    }

    [Fact]
    public void AGroupWithAPowerThatListensToADeathKeepsEveryOrder()
    {
        // Crab Rage on each of them (an ally's death gives it Strength and block, CrabRagePower.AfterDeath): one dying before another in the same pass
        // changes what the next hit does to the other, so their places matter and every order stays a branch of its own.
        Assert.True(SimModels.Get(PowerId.CrabRage.Name)!.Overrides(nameof(SimModel.AfterDeath)));
        var state = Board(orbs: 0);
        state.Enemies[0].Spawns = Wrigglers(PowerSet.Empty.With(PowerId.CrabRage, amount: 2));
        var outcome = SimEngine.Run(state, Attack(damage: 18));
        Assert.Equal(120, outcome.Branches.Count);
        SameOutcomes(state, Attack(damage: 18, hits: 2, mode: SimPlay.Target.All));
    }

    [Fact]
    public void CreaturesThatDifferKeepTheirOrder()
    {
        // Surprise's gremlins are each its own monster: nothing to merge (SimEnemy.SameButHp).
        var gremlin = new SimSpawn("Fat Gremlin", new[] { 10, 11 }) { Source = PowerId.Infested, Monster = "FatGremlin", UniqueFromEarlier = true };
        var sneaky = new SimSpawn("Sneaky Gremlin", new[] { 10, 11 }) { Source = PowerId.Infested, Monster = "SneakyGremlin", UniqueFromEarlier = true };
        var state = Board(orbs: 0);
        state.Enemies[0].Spawns = new List<SimSpawn> { gremlin, sneaky };
        var outcome = SimEngine.Run(state, Attack(damage: 18));
        Assert.Equal(2, outcome.Branches.Count);
        Assert.Contains(outcome.Branches, branch => branch.Enemy(id: 1)!.Hp == 11 && branch.Enemy(id: 2)!.Hp == 10);
    }

    [Fact]
    public void TheMergeLeavesEachSetWithItsShare()
    {
        // Each set of four of the five HPs is 24 of the 120 orders.
        var outcome = SimEngine.Run(Board(orbs: 0), Attack(damage: 18));
        Assert.Equal(5, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch => Assert.Equal(0.2, branch.Weight, precision: 9));
        Assert.Equal(new[] { "17,18,19,20", "17,18,19,21", "17,18,20,21", "17,19,20,21", "18,19,20,21" },
            outcome.Branches.Select(branch => string.Join(",", branch.Enemies.Skip(1).Select(wriggler => wriggler.Hp))).Order(StringComparer.Ordinal));
    }
}
