using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Three damage terms that were captured at the play's start (decision #650 read them only to a gap) are read whole from their code (decision #653), so
/// each is asked on every hit with the board as it is then:
/// - UndyingSigil.ModifyDamageMultiplicative: a powered attack on its owner by another creature whose CurrentHp is at most its DoomPower amount is
///   halved (DamageDecrease 0.5). A play that brings an enemy to its Doom halves its attack that turn.
/// - OneForAllPower.ModifyDamageAdditive: its owner's own powered attack from a card that doesn't cost X gains Amount when its play spent no energy
///   (Resources.EnergySpent 0 for a play from hand; EnergyValue 0 for an auto-play).
/// - MiniatureCannon.ModifyDamageAdditive: its owner's powered attack from an upgraded card gains ExtraDamage 3, the card as it is at the hit.
/// </summary>
public class StaleCapturedTermsTests
{
    private static SimEnemy Attacker(int id, int hp, int hit) =>
        new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 60;
        state.You.MaxHp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static SimState Only(SimOutcome outcome) => Assert.Single(outcome.Branches);

    private static SimScript Strike(int damage, SimCard? card = null, bool autoPlay = false) => new()
    {
        Name = "Strike",
        Actions = { new CardPlayAction(new SimCardPlay(card ?? Card("Strike"), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, autoPlay), new SimAction[] { Attack(damage) }) },
    };

    [Fact]
    public void UndyingSigilHalvesTheAttackOfAnEnemyThePlayBringsToItsDoom()
    {
        // 30 HP under 10 Doom attacks for 20 at full. A 20-damage Strike takes it to 10, at its Doom: its 20 is halved to 10 (and Doom kills it at its
        // side's turn end, after it attacks). A 19-damage Strike leaves it at 11, over its Doom: the full 20.
        SimState Board()
        {
            var enemy = Attacker(id: 0, hp: 30, hit: 20);
            enemy.Powers = enemy.Powers.With(PowerId.Doom, amount: 10);
            var state = WithBystander(Fight(enemy));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            return state;
        }

        Assert.Equal(20, Only(SimEngine.Run(Board())).Taken);
        var atItsDoom = Only(SimEngine.Run(Board(), Strike(damage: 20)));
        Assert.Equal(10, atItsDoom.Taken);
        Assert.False(atItsDoom.Enemy(id: 0)!.Alive);
        Assert.Null(atItsDoom.Unmodelled);
        Assert.Equal(20, Only(SimEngine.Run(Board(), Strike(damage: 19))).Taken);
    }

    [Fact]
    public void UndyingSigilHalvesTheAttackOfAnEnemyThePlayDooms()
    {
        // 30 HP, no Doom: the full 20. A play giving it 30 Doom brings it to its Doom: halved.
        SimState Board()
        {
            var state = WithBystander(Fight(Attacker(id: 0, hp: 30, hit: 20)));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            return state;
        }

        var doom = new SimScript
        {
            Name = "Doom",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(Card("Doom", SimCardType.Skill), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                    new SimAction[] { new ApplyPowerAction(PowerId.Doom, Amount: 30) { To = ApplyPowerAction.Where.Target, Debuff = true } }),
            },
        };
        Assert.Equal(20, Only(SimEngine.Run(Board())).Taken);
        Assert.Equal(10, Only(SimEngine.Run(Board(), doom)).Taken);
    }

    [Fact]
    public void UndyingSigilAsksAnHpThatsARollAtEveryValueItMayBe()
    {
        // Decision #933: a creature hatched or joined with its HP a roll holds the least of its values in the simulator. With no Doom, or less than that
        // least, its attack is whole whatever it rolled; with more, which it is isn't known. It was unknown each time, the hit worked out halved.
        foreach (var (doom, known) in new[] { (0, true), (19, true), (20, false) })
        {
            var state = WithBystander(Fight(Attacker(id: 0, hp: 20, hit: 4)));
            state.You.Relics = state.You.Relics.With(RelicId.UndyingSigil, 0);
            state.Enemies[0].HpRolled = true;
            state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Doom, doom);
            var branch = Only(SimEngine.Run(state));
            if (known) Assert.Equal((4, null), (branch.Taken, branch.Unmodelled));
            else Assert.Equal(SimEngine.HpRollSplitsATest, branch.Unmodelled);
        }
    }

    [Fact]
    public void OneForAllAddsToAnAttackWhosePlaySpentNoEnergy()
    {
        static SimState Board()
        {
            var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
            state.You.Powers = state.You.Powers.With(PowerId.OneForAll, amount: 4);
            return state;
        }

        int Dealt(SimCard card, bool autoPlay = false) => 50 - Only(SimEngine.Run(Board(), Strike(damage: 6, card, autoPlay))).Enemy(id: 0)!.Hp;

        // From hand: free (0 spent) gains 4; 1 spent gains nothing; X never does, even for 0.
        Assert.Equal(10, Dealt(Card("Strike") with { Energy = 0 }));
        Assert.Equal(6, Dealt(Card("Strike") with { Energy = 1 }));
        Assert.Equal(6, Dealt(Card("Whirlwind") with { CostsX = true }));
        // An auto-play spends nothing; it gains 4 when the card's energy value is 0, nothing when it's 1.
        Assert.Equal(10, Dealt(Card("Strike") with { Energy = 0 }, autoPlay: true));
        Assert.Equal(6, Dealt(Card("Strike") with { Energy = 1 }, autoPlay: true));
    }

    [Fact]
    public void OneForAllGainedInThePlayCountsForTheNextAttack()
    {
        // The power applied mid-play is asked on the hit after it: nothing captured at the play's start (when you had none) holds it back.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
        var script = new SimScript
        {
            Name = "OneForAll",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(Card("OneForAll") with { Energy = 0 }, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                    new SimAction[] { new ApplyPowerAction(PowerId.OneForAll, Amount: 4) { To = ApplyPowerAction.Where.You }, Attack(baseDamage: 6) }),
            },
        };
        Assert.Equal(40, Only(SimEngine.Run(state, script)).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void MiniatureCannonAddsToAnUpgradedCardsAttack()
    {
        static SimState Board()
        {
            var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
            state.You.Relics = state.You.Relics.With(RelicId.MiniatureCannon, 0);
            return state;
        }

        Assert.Equal(41, Only(SimEngine.Run(Board(), Strike(damage: 6, Card("Strike") with { Upgraded = true }))).Enemy(id: 0)!.Hp);
        Assert.Equal(44, Only(SimEngine.Run(Board(), Strike(damage: 6))).Enemy(id: 0)!.Hp);
    }

    /// <summary>
    /// Osty's attack (AttackCommand.FromOsty: CreatureCmd.Damage with Osty its dealer and the card its source) works out each hit through Hook.ModifyDamage as
    /// it lands, like yours (decision #654): its base the card's OstyDamage, the terms asked with Osty dealing it. The adapter read it whole once, at the
    /// play's start, so what the play changed before the hit was missed.
    /// </summary>
    private static SimScript OstyPlay(params SimAction[] body) => new()
    {
        Name = "Poke",
        Actions = { new CardPlayAction(new SimCardPlay(Card("Poke"), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), body) },
    };

    private static AttackAction OstyHit(int damage) => new(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: damage, SimProps.Move)) { ByOsty = true };

    [Fact]
    public void OstysHitTakesVulnerableThePlayGaveFirst()
    {
        // Vulnerable put on the target before Osty's hit in the same play: 10 × 1.5 = 15, where the number read at the play's start (no Vulnerable) gave 10.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
        state.You.WithOsty(hp: 10);
        var vulnerableFirst = OstyPlay(new ApplyPowerAction(PowerId.Vulnerable, Amount: 1) { To = ApplyPowerAction.Where.Target, Debuff = true }, OstyHit(damage: 10));
        Assert.Equal(35, Only(SimEngine.Run(state, vulnerableFirst)).Enemy(id: 0)!.Hp);
        Assert.Equal(40, Only(SimEngine.Run(state, OstyPlay(OstyHit(damage: 10)))).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void OstysHitTakesOstysStrengthNotYours()
    {
        // StrengthPower.ModifyDamageAdditive: `base.Owner != dealer` gives nothing, so Osty's hit takes Osty's Strength and not yours.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
        state.You.WithOsty(hp: 10);
        state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 5);
        Assert.Equal(40, Only(SimEngine.Run(state, OstyPlay(OstyHit(damage: 10)))).Enemy(id: 0)!.Hp);
        state.You.OstyPowers = state.You.OstyPowers.With(PowerId.Strength, amount: 2);
        Assert.Equal(38, Only(SimEngine.Run(state, OstyPlay(OstyHit(damage: 10)))).Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AReplayedOstyHitTakesWhatTheFirstPlayLeft()
    {
        // Slow (SlowPower.ModifyDamageMultiplicative: 10% more per card played this turn): Osty's second play's hit comes after one more card is played.
        // Read once at the start, both hits were the first's.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 100)));
        state.You.WithOsty(hp: 10);
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Slow, amount: 1);
        var card = Card("Poke");
        var replayed = new SimScript
        {
            Name = "Poke",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(card, Who.You, Target: 0, PlayIndex: 0, PlayCount: 2, AutoPlay: false), new SimAction[] { OstyHit(damage: 10) }),
                new CardPlayAction(new SimCardPlay(card, Who.You, Target: 0, PlayIndex: 1, PlayCount: 2, AutoPlay: false), new SimAction[] { OstyHit(damage: 10) }),
            },
        };
        var once = 100 - Only(SimEngine.Run(state, OstyPlay(OstyHit(damage: 10)))).Enemy(id: 0)!.Hp;
        var twice = 100 - Only(SimEngine.Run(state, replayed)).Enemy(id: 0)!.Hp;
        Assert.True(twice > 2 * once, $"the replay's hit takes Slow's count after the first play: {once} then {twice - once}");
    }

    /// <summary>
    /// Demonic Shield (decision #655): CreatureCmd.GainBlock(cardPlay.Target, CalculatedBlock.Calculate(target)), its multiplier its owner's block
    /// (card.Owner.Creature.Block) as the gain runs, through Hook.ModifyBlock for the teammate gaining it: your Dexterity (DexterityPower.ModifyBlockAdditive:
    /// the card's owner's), their Frail (FrailPower: the gainer's). The adapter read the whole gain once, at the play's start.
    /// </summary>
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 7)]
    public void DemonicShieldGivesYourBlockAsItRuns(int teammateFrail, int expected)
    {
        // You have 2 Dexterity and no block as the play starts; a block of 6 before the shield's gain gives you 8, so the teammate gains 8 + 2, × 0.75 when Frail.
        var state = WithBystander(Fight(Enemy(id: 0, hp: 50)));
        state.You.Powers = state.You.Powers.With(PowerId.Dexterity, amount: 2);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        if (teammateFrail > 0) state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Frail, amount: teammateFrail);
        var shield = new SimScript
        {
            Name = "DemonicShield",
            Actions =
            {
                new CardPlayAction(new SimCardPlay(Card("DemonicShield", SimCardType.Skill), Who.You, Target: Who.Teammate(teammateIndex: 0), PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                    new SimAction[]
                    {
                        new GainBlockAction(Times: 1, Base: 6, SimProps.Move),
                        new GainBlockAction(Times: 1, Base: 0, SimProps.Move) { BaseFrom = SimBlockBase.OwnerBlock, PerBlock = 1, To = Who.Teammate(teammateIndex: 0) },
                    }),
            },
        };
        var after = Assert.Single(After(state, shield));
        Assert.Equal(8, after.You.Block);
        Assert.Equal(expected, after.Teammates[0].Block);
    }

    /// <summary>
    /// Mirage (decision #661): CreatureCmd.GainBlock(you, CalculatedBlock.Calculate(target)), its multiplier the Poison summed over the living enemies
    /// (card.CombatState?.Enemies.Where(c =&gt; c.IsAlive).Sum(c =&gt; c.GetPowerAmount&lt;PoisonPower&gt;())), asked as the gain runs. On a board of 4 and 6 Poison
    /// (10 as the adapter reads it), Poison put on every enemy before the gain counts, and a poisoned enemy killed before it doesn't (an auto-play of
    /// Mirage after another play's, or a play whose steps come before its gain). The adapter read the sum once, at the play's start.
    /// </summary>
    [Theory]
    [InlineData(false, 14)]
    [InlineData(true, 6)]
    public void MiragesBlockIsTheLivingEnemiesPoisonAsItRuns(bool killFirst, int expected)
    {
        var poisoned = Enemy(id: 0, hp: 50);
        poisoned.Powers = poisoned.Powers.With(PowerId.Poison, amount: 4);
        var dying = Enemy(id: 1, hp: 5);
        dying.Powers = dying.Powers.With(PowerId.Poison, amount: 6);
        var state = Fight(poisoned, dying);
        var body = new List<SimAction>();
        if (killFirst) body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 10, SimProps.Move) { Fixed = true }));
        body.Add(new ApplyPowerAction(PowerId.Poison, Amount: 2) { To = ApplyPowerAction.Where.AllEnemies, Debuff = true });
        body.Add(new GainBlockAction(Times: 1, Base: 0, SimProps.Move) { BaseFrom = SimBlockBase.EnemiesPower, PerBlock = 1, SummedPower = PowerId.Poison });
        var mirage = new SimScript
        {
            Name = "Mirage",
            Actions = { new CardPlayAction(new SimCardPlay(Card("Mirage", SimCardType.Skill), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false), body.ToArray()) },
        };
        var after = Assert.Single(After(state, mirage));
        Assert.Equal(killFirst, !after.Enemy(id: 1)!.Alive);
        Assert.Equal(expected, after.You.Block);
    }
}
