using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a death brings in, read from code (decision #276). InfestedPower.AfterDeath: four times a Wriggler made, StartStunned = true, then CreatureCmd.Add,
/// each made as it's added, so its HP is none the ones before it took (Creature.SetUniqueMonsterHpValue over the enemies then): 5, 4, 3 and 2 values,
/// a branch each, never a roll. StockPower.AfterDeath while its Amount is above 0: the next Axebot, StockAmount = Amount - 1. SteamEruptionPower.AfterDeath:
/// the Waterfall Giant's TriggerAboutToBlowState: its HP set to 999999999 (it's in the fight again: ShouldCreatureBeRemovedFromCombatAfterDeath false,
/// only Steam Eruption staying on it), its next move About to Blow (no attack). Each ShouldStopCombatFromEnding is true: an enemy that dies during its own
/// move goes on with it while one of these holds the fight's end back (CombatManager.IsEnding).
/// </summary>
public class DeathAddsTests
{
    private static SimPlay Strike(int target, int damage, int hits = 1, SimPlay.Target mode = SimPlay.Target.Single)
    {
        var play = new SimPlay { Name = "Strike", IsAttack = true, HitTarget = mode, TargetId = target, Hits = hits,
            Card = new SimCardPlay(new SimCard("Strike", SimCardType.Attack) { Energy = 1 }, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
        play.HitDamage[target] = damage;
        return play;
    }

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static SimEnemy Parasite() => new()
    {
        Id = 0, Name = "Phrog Parasite", Hp = 5, Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1),
        Spawns = Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 17, 18, 19, 20, 21 }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true }).ToList(),
    };

    [Fact]
    public void InfestedsFourWrigglersJoinEachWithAnHpNoneBeforeItTook()
    {
        var outcome = SimEngine.Run(Fight(Parasite()), Strike(target: 0, damage: 6));
        Assert.Null(outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled);
        // 5 × 4 × 3 × 2 orders of HP, each its share; the orders of the same four HPs are one (decision #580: interchangeable, given them lowest
        // first), so the 5 sets of four of the five, each with its 24 orders' share.
        Assert.Equal(5, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch =>
        {
            var wrigglers = branch.Enemies.Skip(1).ToList();
            Assert.Equal(new[] { 1, 2, 3, 4 }, wrigglers.Select(wriggler => wriggler.Id));
            Assert.Equal(4, wrigglers.Select(wriggler => wriggler.Hp).Distinct().Count());
            Assert.Equal(wrigglers.Select(wriggler => wriggler.Hp).Order(), wrigglers.Select(wriggler => wriggler.Hp));
            Assert.All(wrigglers, wriggler => Assert.Equal(wriggler.Hp, wriggler.MaxHp));
            Assert.All(wrigglers, wriggler => Assert.InRange(wriggler.Hp, 17, 21));
            Assert.All(wrigglers, wriggler => Assert.Equal(0, wriggler.AddedBy));
            Assert.Equal(24.0 / 120, branch.Weight, precision: 9);
        });
        Assert.Equal(5, outcome.Branches.Select(branch => string.Join(",", branch.Enemies.Skip(1).Select(wriggler => wriggler.Hp))).Distinct().Count());
        // They join doing nothing this turn: the parasite's death is the play's kill.
        Assert.Contains(0, outcome.KilledByPlayInAll);
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void TheSpawnsAfterTheOneFreeHpTakeAnyOfTheWholeRange()
    {
        // Decision #597: a Wriggler of a range of 17 and 18, the board's at 17, so 18 is the one value free. The first of the four the death adds takes
        // it; each after it finds none free and rolls over the whole range (Creature.SetUniqueMonsterHpValue: Rng.NextInt), a branch each, where each
        // was 18 again.
        var parasite = new SimEnemy
        {
            Id = 0, Name = "Phrog Parasite", Hp = 5, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.Infested, amount: 1),
            Spawns = Enumerable.Range(0, 4).Select(_ => new SimSpawn("Wriggler", new[] { 18 }) { Source = PowerId.Infested, Monster = "Wriggler", UniqueFromEarlier = true, RangeHp = new[] { 17, 18 } }).ToList(),
        };
        var outcome = SimEngine.Run(Fight(parasite, new SimEnemy { Id = 1, Name = "Wriggler", Monster = "Wriggler", Hp = 17, MaxHp = 17 }), Strike(target: 0, damage: 6));
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        // The four that joined, lowest first (decision #580): 18, and the other three 17 or 18 each, half and half.
        var joined = outcome.Branches.ToDictionary(branch => string.Join(",", branch.Enemies.Where(enemy => enemy.AddedBy == 0).Select(enemy => enemy.Hp)), branch => branch.Weight);
        Assert.Equal(new[] { "17,17,17,18", "17,17,18,18", "17,18,18,18", "18,18,18,18" }, joined.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { 0.125, 0.375, 0.375, 0.125 }, joined.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => Math.Round(entry.Value, 9)));
    }

    [Fact]
    public void AnAttackOnEveryEnemyAfterTheKillHitsTheWrigglers()
    {
        // The first hit kills the parasite; the second, on every enemy (AttackCommand.TargetingAllOpponents: its targets found again for each hit, "new
        // creatures added to the combat will become valid targets"), lands on the four Wrigglers that joined, 6 off each.
        var play = Strike(target: 0, damage: 6, hits: 2, mode: SimPlay.Target.All);
        for (var wriggler = 1; wriggler <= 4; wriggler++) play.HitDamage[wriggler] = 6;
        var outcome = SimEngine.Run(Fight(Parasite()), play);
        Assert.All(outcome.Branches, branch => Assert.All(branch.Enemies.Skip(1), wriggler => Assert.InRange(wriggler.Hp, 17 - 6, 21 - 6)));
    }

    [Fact]
    public void StocksNextAxebotJoinsWithOneStockLess()
    {
        var axebot = new SimEnemy
        {
            Id = 0, Name = "Axebot", Hp = 4, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 2),
            Spawns = new List<SimSpawn> { new("Axebot", new[] { 90 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1) } },
        };
        var branch = Assert.Single(SimEngine.Run(Fight(axebot), Strike(target: 0, damage: 6)).Branches);
        var next = branch.Enemy(id: 1)!;
        Assert.Equal(90, next.Hp);
        Assert.Equal(1, next.Powers[PowerId.Stock]);
        Assert.Equal("Axebot", next.Monster);
    }

    /// <summary>
    /// The board's Axebot (Stock 2, its HP <paramref name="hp"/>), as the adapter reads it (decision #555): its next (Stock 1, read with Stock 2) and,
    /// read from the next one's own Stock made off the board, the last (no Stock, read with Stock 1), each 10 HP more; with <paramref name="lastRead"/>
    /// false, the next one's own adds unread (past the depth read, or a power that couldn't be made).
    /// </summary>
    private static SimEnemy AxebotWithTwoMore(int hp, bool lastRead = true)
    {
        var lastAxebot = new SimSpawn("Axebot", new[] { 100 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true, ReadAtAmount = 1 };
        return new SimEnemy
        {
            Id = 0, Name = "Axebot", Monster = "Axebot", Hp = hp, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 2),
            Spawns = new List<SimSpawn>
            {
                new("Axebot", new[] { 5 })
                {
                    Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1), ReadAtAmount = 2,
                    Spawns = lastRead ? new List<SimSpawn> { lastAxebot } : null,
                },
            },
        };
    }

    [Fact]
    public void APlayKillingTheNextAxebotTooBringsInTheLast()
    {
        // StockPower.AfterDeath of the next Axebot (Stock 1, its AfterAddedToRoom's) adds the last one, with none left (decision #555: read from the
        // Stock it joins with, made off the board). Two hits on every enemy: the first kills the board's Axebot, the second the next one; the last joins.
        var twice = Strike(target: 0, damage: 6, hits: 2, mode: SimPlay.Target.All);
        twice.HitDamage[1] = 6;
        var branch = Assert.Single(SimEngine.Run(Fight(AxebotWithTwoMore(hp: 4)), twice).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(id: 1)!.Alive);
        var lastAxebot = branch.Enemy(id: 2)!;
        Assert.Equal((100, 1, 0), (lastAxebot.Hp, lastAxebot.AddedBy!.Value, lastAxebot.Powers[PowerId.Stock]));
        Assert.False(SimEngine.FightOver(branch));
        // A third hit kills the last one too: it has no Stock, so its death adds none, and the fight is won.
        var thrice = Strike(target: 0, damage: 200, hits: 3, mode: SimPlay.Target.All);
        thrice.HitDamage[1] = 200;
        thrice.HitDamage[2] = 200;
        var won = Assert.Single(SimEngine.Run(Fight(AxebotWithTwoMore(hp: 4)), thrice).Branches);
        Assert.Null(won.Unmodelled);
        Assert.Equal(3, won.Enemies.Count);
        Assert.All(won.Enemies, enemy => Assert.False(enemy.Alive));
    }

    [Fact]
    public void TheNextAxebotKilledInTheSamePlayIsUnknown()
    {
        // What the joined one's death adds, where the adapter couldn't read it (decision #555 reads it where it can), isn't known (decision #554), never
        // none. Two hits on every enemy.
        var axebot = AxebotWithTwoMore(hp: 4, lastRead: false);
        var twice = Strike(target: 0, damage: 6, hits: 2, mode: SimPlay.Target.All);
        twice.HitDamage[1] = 6;
        var killed = SimEngine.Run(Fight(axebot), twice);
        Assert.Contains(killed.Branches, branch => branch.Unmodelled?.Contains("that joined in the prediction adds one as it dies", StringComparison.Ordinal) == true);
        // Hit once, the next Axebot lives: known.
        var once = Assert.Single(SimEngine.Run(Fight(axebot), Strike(target: 0, damage: 6, hits: 1, mode: SimPlay.Target.All)).Branches);
        Assert.Null(once.Unmodelled);
        Assert.Equal(5, once.Enemy(id: 1)!.Hp);
        // A joined creature with no power that adds one dies known.
        var last = new SimEnemy
        {
            Id = 0, Name = "Axebot", Hp = 4, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1),
            Spawns = new List<SimSpawn> { new("Axebot", new[] { 5 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true } },
        };
        var both = Assert.Single(SimEngine.Run(Fight(last), twice).Branches);
        Assert.Null(both.Unmodelled);
        Assert.False(both.Enemy(id: 1)!.Alive);
    }

    [Fact]
    public void TheNextAxebotDyingAsTheEnemiesTurnStartsBringsInTheLast()
    {
        // The play kills the board's Axebot; the next one joins with Poison (a power it joins with, here for the test), which kills it as the enemies'
        // turn starts, bringing in the last (decision #555). The Biter's attack after it is known. With the next one's own adds unread, that turn is
        // unknown from its death on (decision #554), never a fight without the last Axebot.
        SimState FightWith(bool lastRead)
        {
            var axebot = AxebotWithTwoMore(hp: 3, lastRead);
            axebot.Spawns![0] = axebot.Spawns[0] with { Powers = axebot.Spawns[0].Powers.With(PowerId.Poison, amount: 10) };
            var biter = new SimEnemy { Id = 1, Name = "Biter", Hp = 200, Hits = new() { 5 }, Intent = new List<IntentHit> { new(Base: 5) }, IntendsToAttack = true };
            return Fight(axebot, biter);
        }
        var outcome = SimEngine.Run(FightWith(lastRead: true), Strike(target: 0, damage: 6));
        var followed = Assert.Single(outcome.Branches);
        Assert.Null(followed.Unmodelled);
        Assert.False(followed.Enemy(id: 2)!.Alive);
        Assert.Equal((100, 2), (followed.Enemy(id: 3)!.Hp, followed.Enemy(id: 3)!.AddedBy!.Value));
        Assert.Equal(5, outcome.TakenMax);
        var unread = SimEngine.Run(FightWith(lastRead: false), Strike(target: 0, damage: 6));
        Assert.Contains(unread.Branches, branch => branch.Unmodelled?.Contains("that joined in the prediction adds one as it dies", StringComparison.Ordinal) == true);
    }

    private static SimEnemy AxebotReadAt(int stock) => new()
    {
        Id = 0, Name = "Axebot", Hp = 4, Powers = PowerSet.Empty.With(PowerId.Stock, amount: stock),
        Spawns = new List<SimSpawn>
        {
            new("Axebot", new[] { 90 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: stock - 1), ReadAtAmount = stock },
        },
    };

    [Fact]
    public void StocksNextAxebotReadWithItsStockOnTheBoardJoinsWhileTheDeathHasThatStock()
    {
        // StockPower.AfterDeath reads its own Amount on the way (Amount > 0) and into the next Axebot (StockAmount = Amount - 1): the adapter reads it
        // with the board's amount, and the death asks it as it runs (decision #315). Killed with the same Stock, it's the creature read.
        var branch = Assert.Single(SimEngine.Run(Fight(AxebotReadAt(stock: 2)), Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.Enemy(id: 1)!.Powers[PowerId.Stock]);
    }

    [Fact]
    public void StocksNextAxebotIsUnknownWhenThePlayChangedItsStockBeforeTheDeath()
    {
        // The play takes one Stock off before its kill: the next Axebot would start with none and 10 more HP, not the one read on the board, so the death
        // is unknown, never the board's creature (decision #315).
        var play = Strike(target: 0, damage: 6);
        play.Body.Insert(0, new ApplyPowerAction(PowerId.Stock, Amount: -1));
        var outcome = SimEngine.Run(Fight(AxebotReadAt(stock: 2)), play);
        Assert.True(outcome.AnyUnmodelled);
        Assert.Contains(outcome.Branches, branch => branch.Unmodelled?.Contains("read with its StockPower at 2, now 1", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void ACreatureADeathAddsThatWasntReadMakesItUnknown()
    {
        var parasite = Parasite();
        parasite.Spawns = new List<SimSpawn> { new("", Array.Empty<int>()) { Source = PowerId.Infested, Unread = "creatures added in a loop the reader can't count" } };
        var outcome = SimEngine.Run(Fight(parasite), Strike(target: 0, damage: 6));
        Assert.True(outcome.AnyUnmodelled);
    }

    [Fact]
    public void ThornsKillingTheLastAxebotDuringItsAttackLeavesItsMoveGoingOn()
    {
        // HammerUppercutMove: its attack, then Weak on its targets. Your Thorns kills it during the attack; its Stock holds the fight's end back (its next
        // Axebot comes in), so its Weak lands. With no power holding the end back, the fight is over and its move stops there.
        SimState Board(bool stock)
        {
            var axebot = new SimEnemy
            {
                Id = 0, Name = "Axebot", Hp = 2, Hits = new() { 5 }, IntendsToAttack = true,
                Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MovePowerAction(PowerId.Weak, Amount: 2, To: new[] { Who.You }, Debuff: true) },
            };
            if (stock) axebot.Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1);
            var state = Fight(axebot);
            state.You.Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 3);
            return state;
        }
        var held = Assert.Single(SimEngine.Run(Board(stock: true)).Branches);
        Assert.Equal(2, held.You.Powers[PowerId.Weak]);
        var ended = Assert.Single(SimEngine.Run(Board(stock: false)).Branches);
        Assert.False(ended.You.Powers.Has(PowerId.Weak));
    }

    [Fact]
    public void TheAxebotADeathInAMoveAddsJoinsBeforeWhatTheRestOfTheMoveAdds()
    {
        // The Axebot's move attacks, then adds an Eye (CreatureCmd.Add). Your Thorns kills it during the attack: StockPower.AfterDeath adds the next Axebot
        // then, inside the attack, so it's the next creature in the fight and the Eye the move adds after it the one after.
        var eye = new SimSpawn("Eye with Teeth", new[] { 6 }) { Monster = "EyeWithTeeth", UniqueFromEarlier = true };
        var axebot = new SimEnemy
        {
            Id = 0, Name = "Axebot", Monster = "Axebot", Hp = 2, Hits = new() { 5 }, IntendsToAttack = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1),
            Spawns = new List<SimSpawn> { new("Axebot", new[] { 90 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true } },
            Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveSpawnAction(eye) },
        };
        var state = Fight(axebot);
        state.You.Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 3);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(new[] { "Axebot", "Axebot", "EyeWithTeeth" }, branch.Enemies.Select(enemy => enemy.Monster));
        Assert.Equal(new[] { 0, 1, 2 }, branch.Enemies.Select(enemy => enemy.Id));
    }

    [Fact]
    public void OnMainTheAxebotTheDeathAddsJoinsInsideTheMoveSoItsWeakStillLands()
    {
        // Main's CreatureCmd.Kill takes the dying Axebot's powers as it dies (MainRule.PowersGoAtDeath), but StockPower.AfterDeath has added the next
        // Axebot before that (CreatureCmd.Add inside the kill, inside the attack): the fight isn't ending, so the move's Weak lands, as on beta.
        var axebot = new SimEnemy
        {
            Id = 0, Name = "Axebot", Monster = "Axebot", Hp = 2, Hits = new() { 5 }, IntendsToAttack = true, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 1),
            Spawns = new List<SimSpawn> { new("Axebot", new[] { 90 }) { Source = PowerId.Stock, Monster = "Axebot", UniqueFromEarlier = true } },
            Move = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1), new MovePowerAction(PowerId.Weak, Amount: 2, To: new[] { Who.You }, Debuff: true) },
        };
        var state = Fight(axebot);
        state.MainRules |= MainRule.PowersGoAtDeath;
        state.You.Powers = PowerSet.Empty.With(PowerId.Thorns, amount: 3);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.True(branch.Enemy(id: 1) is { Alive: true, Hp: 90 });
        Assert.Equal(2, branch.You.Powers[PowerId.Weak]);
    }

    private static SimEnemy Giant(int hp) => new()
    {
        Id = 0, Name = "Waterfall Giant", Monster = "WaterfallGiant", Hp = hp, Hits = new() { 20 }, IntendsToAttack = true,
        Powers = PowerSet.Empty.With(PowerId.SteamEruption, amount: 10).With(PowerId.Strength, amount: 3),
        SetMoves = new Dictionary<string, SimMove?> { ["AboutToBlowState"] = new SimMove(Array.Empty<int>(), Array.Empty<SimAction>()) },
    };

    [Fact]
    public void SteamEruptionBringsItsGiantBackAboutToBlow()
    {
        var outcome = SimEngine.Run(Fight(Giant(hp: 5)), Strike(target: 0, damage: 6));
        var branch = Assert.Single(outcome.Branches);
        Assert.Null(branch.Unmodelled);
        var giant = branch.Enemy(id: 0)!;
        Assert.True(giant.Revived);
        Assert.Equal(999999999, giant.Hp);
        // Its powers came off but Steam Eruption, and its move is About to Blow: no hit on you, and it doesn't die before acting.
        Assert.Equal(new[] { PowerId.SteamEruption }, giant.Powers.Items.Select(entry => entry.Name));
        Assert.Equal(0, outcome.TakenMax);
        Assert.Equal(0, outcome.DeadChance(enemyId: 0));
        // The play killed it (its death was told): its crossed tab's rule sees the kill.
        Assert.Contains(0, outcome.KilledByPlayInAll);
    }

    [Fact]
    public void AGiantYourPlayKillsShowsNoHitOnYouAfterThePlay()
    {
        // A 2.0.1 crash report (Twin Shot+ with 11 Aim on the Giant at 33 HP, its intent 16): a NullReferenceException in the play's simulation.
        // TriggerAboutToBlowState sets its move to About to Blow (SetMoveImmediate: no attack), which takes away the intent the adapter read, so the
        // intent after the play is the new move's: no hit on you, where its intent before the play was 16 (SimOutcome.IntentsAfterPlay).
        var giant = Giant(hp: 33);
        giant.Powers = PowerSet.Empty.With(PowerId.SteamEruption, amount: 50);
        giant.Hits = new() { 16 };
        giant.Intent = new() { new IntentHit(Base: 16) };
        var outcome = SimEngine.Run(Fight(giant), Strike(target: 0, damage: 22, hits: 2));
        Assert.True(Assert.Single(outcome.Branches).Enemy(id: 0)!.Revived);
        var intent = outcome.IntentsAfterPlay[0];
        Assert.Equal((16, 0, 0), (intent.Before, intent.Least, intent.Most));
        Assert.False(intent.DeadInSome);
        Assert.True(intent.Changed);
    }

    [Theory]
    [InlineData(92, true)]
    [InlineData(6, false)]
    public void AGiantKilledInATwoPlayerFightByOstyOrYouComesBack(int hp, bool byOsty)
    {
        // Two 2.0.2 dev reports (20261128-040804-242898, -040826-48e8b3): a NullReferenceException in the simulations of Unleash (the Giant at 92) and
        // Strike (at 6), each the play that would kill it, in a fight with a Regent, while the teammate's attack resolved. Their stack was lost (the
        // rethrow replaced the worker's, kept since). The cause was the intent the Giant's About to Blow takes away, read after the play as if it
        // were still there (AGiantYourPlayKillsShowsNoHitOnYouAfterThePlay): with the intent the game showed, their board failed the same way.
        var state = Fight(Giant(hp));
        state.Enemies[0].Intent = new() { new IntentHit(Base: 20) };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.SteamEruption, amount: 30).With(PowerId.Weak, amount: 1).With(PowerId.Vulnerable, amount: 1);
        state.You.WithOsty(hp: 33);
        state.You.OstyMaxHp = 65;
        state.You.Powers = PowerSet.Empty.With(PowerId.Lethality, amount: 75).With(PowerId.Strength, amount: -2).With(PowerId.Friendship, amount: 1)
            .With(PowerId.NecroMastery, amount: 1);
        state.Teammates.Add(new SimPlayer { Hp = 50, MaxHp = 70 }.WithOsty(hp: 7));
        var play = Strike(target: 0, damage: byOsty ? 102 : 10);
        play.ByOsty = byOsty;
        var branch = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.True(branch.Enemy(id: 0)!.Revived);
    }

    [Fact]
    public void ARevivedGiantsPoisonIsGoneWithItsPower()
    {
        // A dev review (Memento Mori on a poisoned Giant at 12 HP): CreatureCmd.Kill's RemoveAllPowersAfterDeath takes its Poison off as it comes
        // back, so the preview of its next tick (SimEngine.PoisonPreview, what the state after the play is held to) goes with it.
        var giant = Giant(hp: 12);
        giant.PoisonStacks = 4;
        var branch = Assert.Single(SimEngine.Run(Fight(giant), Strike(target: 0, damage: 12)).Branches);
        var revived = branch.Enemy(id: 0)!;
        Assert.True(revived.Revived);
        Assert.False(revived.Powers.Has(PowerId.Poison));
        Assert.Equal(0, SimEngine.PoisonPreview(branch, creature: 0));
    }

    [Fact]
    public void AGiantYourEndOfTurnKillsDiesBeforeActingForTheDeathSkull()
    {
        // Decision #295: your end of turn kills it (Lightning's passive), Steam Eruption brings it straight back. The Death Skull says it dies
        // before acting (DeathSkullChance); the lethal tag's "dead when it would act" (DeadChanceRange) and the enemy turn are unchanged.
        var state = Fight(Giant(hp: 3));
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 } };
        state.You.OrbCapacity = 1;
        var outcome = SimEngine.Run(state);
        var giant = Assert.Single(outcome.Branches).Enemy(id: 0)!;
        Assert.True(giant.Revived);
        Assert.False(giant.DiedBeforeActing);
        Assert.True(outcome.DeathSkullChance(enemyId: 0).Certain);
        Assert.False(outcome.DeadChanceRange(enemyId: 0).Possible);
        Assert.Equal(0, outcome.TakenMax);
    }

    [Fact]
    public void AGiantYourEndOfTurnLeavesAliveHasNoDeathSkull()
    {
        var state = Fight(Giant(hp: 10));
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 } };
        state.You.OrbCapacity = 1;
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.DeathSkullChance(enemyId: 0).Possible);
        Assert.False(Assert.Single(outcome.Branches).Enemy(id: 0)!.RevivedBeforeActing);
    }

    [Fact]
    public void ARevivedGiantIsATargetForTheHitsAfterIt()
    {
        // The first random hit can kill the Giant; the second lands on it or the other enemy, half the time each, where a dead Giant left the other the
        // only target. The other takes exactly one hit half the time (Giant then other, other then Giant), where it was three quarters.
        var other = new SimEnemy { Id = 1, Name = "Other", Hp = 30 };
        var play = Strike(target: 0, damage: 6, hits: 2, mode: SimPlay.Target.Random);
        play.HitDamage[1] = 6;
        var outcome = SimEngine.Run(Fight(Giant(hp: 5), other), play);
        Assert.Equal(0.5, outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 24).Low, precision: 9);
        Assert.Equal(0.25, outcome.Chance(branch => branch.Enemy(id: 1)!.Hp == 30).Low, precision: 9);
    }

    [Fact]
    public void AMoveSetThatWasntReadMakesItUnknown()
    {
        var giant = Giant(hp: 5);
        giant.SetMoves = new Dictionary<string, SimMove?> { ["AboutToBlowState"] = null };
        Assert.True(SimEngine.Run(Fight(giant), Strike(target: 0, damage: 6)).AnyUnmodelled);
    }

    [Fact]
    public void PhilosophersStoneGivesAnEnemyStrengthAsItJoinsMidFight()
    {
        // Hook.AfterCreatureAddedToCombat (CreatureCmd.Add, after the creature sets itself up): Philosopher's Stone, read from its code
        // (creature.Side != base.Owner.Creature.Side: PowerCmd.Apply<StrengthPower> of its StrengthPower value, no applier), on the next Axebot.
        Assert.IsType<ReadModel>(SimModels.Get(RelicId.PhilosophersStone.Name));
        var axebot = AxebotReadAt(stock: 2);
        axebot.Powers = axebot.Powers.With(PowerId.Strength, amount: 1); // the board's enemies have it already, as the adapter reads them
        var state = Fight(axebot);
        state.You.Relics = state.You.Relics.With(RelicId.PhilosophersStone, 0);
        var branch = Assert.Single(SimEngine.Run(state, Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(1, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(1, branch.Enemy(id: 1)!.Powers[PowerId.Stock]);
    }

    [Fact]
    public void ACreatureJoiningWithoutPhilosophersStoneHasNoStrength()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(AxebotReadAt(stock: 2)), Strike(target: 0, damage: 6)).Branches);
        Assert.Equal(0, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void EveryWrigglerJoiningGetsPhilosophersStonesStrength()
    {
        // Each creature a death adds is told on its own, as each CreatureCmd.Add runs the hook.
        var state = Fight(Parasite());
        state.You.Relics = state.You.Relics.With(RelicId.PhilosophersStone, 0);
        var outcome = SimEngine.Run(state, Strike(target: 0, damage: 6));
        Assert.All(outcome.Branches, branch => Assert.All(branch.Enemies.Skip(1), wriggler => Assert.Equal(1, wriggler.Powers[PowerId.Strength])));
    }

    [Fact]
    public void ACreatureJoiningWhereAListenerIsntSimulatedIsUnknown()
    {
        // A listener of AfterCreatureAddedToCombat with no model (Fur Coat's, until decision #594 read it): the adapter names it on each spawn
        // (SimSpawn.JoinUnread), and what follows the joining is unknown, never the creature as it joined.
        var axebot = AxebotReadAt(stock: 2);
        axebot.Spawns = axebot.Spawns!.Select(spawn => spawn with { JoinUnread = "a listener's AfterCreatureAddedToCombat isn't simulated" }).ToList();
        var branch = Assert.Single(SimEngine.Run(Fight(axebot), Strike(target: 0, damage: 6)).Branches);
        Assert.Equal("a listener's AfterCreatureAddedToCombat isn't simulated", branch.Unmodelled);
    }

    /// <summary>
    /// You with Fur Coat (read from its code, decision #594), its two tests of the board (its marks are there; the room the run is in is among them) each
    /// decided as the adapter decides them: 1 or 0, or not told (null).
    /// </summary>
    internal static SimState WithFurCoat(SimState state, int? marked)
    {
        var furCoat = Assert.IsType<ReadModel>(SimModels.Get(RelicId.FurCoat.Name));
        state.You.Relics = state.You.Relics.With(RelicId.FurCoat, 0);
        var boardTests = furCoat.OwnFields.Where(field => field.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(2, boardTests.Count);
        if (marked is { } holds)
            foreach (var (_, key) in boardTests) state.You.Fields = state.You.Fields.With(key, holds);
        return state;
    }

    [Fact]
    public void FurCoatSetsACreatureJoiningInAMarkedRoomToOneHp()
    {
        // FurCoat.AfterCreatureAddedToCombat: an enemy joining a marked room's fight, CreatureCmd.SetCurrentHp(creature, 1): the next Axebot at 1 HP of
        // its 90, its Stock as it joined.
        var branch = Assert.Single(SimEngine.Run(WithFurCoat(Fight(AxebotReadAt(stock: 2)), marked: 1), Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        var axebot = branch.Enemy(id: 1)!;
        Assert.Equal((1, 90, 1), (axebot.Hp, axebot.MaxHp!.Value, axebot.Powers[PowerId.Stock]));
    }

    [Fact]
    public void FurCoatOutsideAMarkedRoomLeavesAJoiningCreaturesHp()
    {
        var branch = Assert.Single(SimEngine.Run(WithFurCoat(Fight(AxebotReadAt(stock: 2)), marked: 0), Strike(target: 0, damage: 6)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(90, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void FurCoatsRoomNotToldOnTheBoardIsUnknown()
    {
        // Its tests not decided (a state written without them, or the evaluator couldn't tell): what follows the joining is unknown, never a guess.
        var branch = Assert.Single(SimEngine.Run(WithFurCoat(Fight(AxebotReadAt(stock: 2)), marked: null), Strike(target: 0, damage: 6)).Branches);
        Assert.Contains("wasn't told on the board", branch.Unmodelled);
    }

    [Fact]
    public void EachAddTakesItsOwnCreaturesByItsCodeOffset()
    {
        // Decision #345: a power with two adds on different conditions, the first not holding on the board (so not read), the second read at offset
        // 40. The read SpawnStep at 40 takes the creature at 40, the first of its own; by ordinal it would have been taken by the add at 20, whose
        // creature isn't read: that step finds none and is unknown, never another add's creature.
        var dead = new SimEnemy { Id = 0, Name = "E0", Spawns = new List<SimSpawn> { new("Axebot", new[] { 30 }) { Source = PowerId.Stock, At = 40 } } };
        Assert.Equal("Axebot", new PendingSpawn(Dead: 0, PowerId.Stock, Ordinal: 0, At: 40).Of(dead)?.Name);
        Assert.Null(new PendingSpawn(Dead: 0, PowerId.Stock, Ordinal: 0, At: 20).Of(dead));
        // A hand-written model's (no add named) takes them in order; a spawn read with no add (its code unread) answers any add.
        Assert.Equal("Axebot", new PendingSpawn(Dead: 0, PowerId.Stock, Ordinal: 0).Of(dead)?.Name);
        var unread = new SimEnemy { Id = 0, Name = "E0", Spawns = new List<SimSpawn> { new("", Array.Empty<int>()) { Source = PowerId.Stock, Unread = "unread" } } };
        Assert.Equal("unread", new PendingSpawn(Dead: 0, PowerId.Stock, Ordinal: 0, At: 20).Of(unread)?.Unread);
    }
}
