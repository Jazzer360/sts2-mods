using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's calculated damage whose multiplier is a count the simulator keeps is asked as each hit lands (decision #662), as AttackCommand does
/// (CreatureCmd.Damage's amount: CalculatedDamageVar.Calculate(singleTarget) at the hit): CalculationBase + CalculationExtra × the count then.
/// The adapter worked it out once as the board was read, so a card played later in a simulation than the read, after a step that changed the
/// count (Stampede's or Simpleton's play of it at your turn's end, a pile's auto-play of it, an earlier step of the same play), dealt the board's:
/// - Body Slam: card.Owner.Creature.Block (the play owner's block);
/// - Bully, Time's Up: target?.GetPowerAmount&lt;VulnerablePower or DoomPower&gt;() ?? 0 (the hit's single target; 0 with none);
/// - Mind Blast: GetPile(Draw, card.Owner).Cards.Count; Ashen Strike: GetPile(Exhaust, card.Owner).Cards.Count.
/// A calculated block the same (decision #733): Stack's GetPile(Discard, card.Owner).Cards.Count(), as the gain runs.
/// </summary>
public class CalculatedCountTests
{
    private static CountCondition Counting(SimCounted counted, PowerId? power = null) => new(counted, SimCompare.Equal, Than: 0) { Power = power };

    /// <summary>A calculated attack as the adapter builds it: the board's number on each target, and the count it multiplies, asked as it lands.</summary>
    private static AttackAction Calculated(CountCondition count, decimal calculationBase, decimal perCount, decimal atBoard, SimPlay.Target mode = SimPlay.Target.Single, params int[] targets) =>
        new(Hits: 1, mode, new DamageSpec(calculationBase, SimProps.Move)
        {
            BaseOn = targets.ToDictionary(target => target, _ => atBoard),
            Multiplied = new SimMultiplier(count, perCount),
        });

    private static SimScript Played(string name, int target, params SimAction[] body) => new()
    {
        Name = name,
        Actions = { new CardPlayAction(new SimCardPlay(Card(name), Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), body) },
    };

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = 60;
        state.You.MaxHp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    [Theory]
    [InlineData(0, 1, 10)]
    [InlineData(9, 1, 19)]
    [InlineData(10, 1, 25)]
    [InlineData(4, 2, 29)] // 10 (4 is no ten), then 10 and 5 for the 14 it has
    [InlineData(10, 2, 45)] // 15, then 20 for its 25
    public void NoEscapeCountsTheDoomEachPlayOfItLandsOn(int doom, int plays, int after)
    {
        // Decision #939: Apply<DoomPower>(CalculatedDoom): CalculationBase 10, plus CalculationExtra 5 for each DoomThreshold 10 of the target's Doom, rounded down.
        var state = Fight(Enemy(id: 1, hp: 500));
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Doom, doom);
        var noEscape = new SimPlay
        {
            Name = "NoEscape", HandCard = 7, HandDelta = -1, TargetId = 1, Plays = plays,
            Card = new SimCardPlay(new SimCard("NoEscape", SimCardType.Skill), Who.You, Target: 1, PlayIndex: 0, PlayCount: plays, AutoPlay: false),
            Body =
            {
                new ApplyPowerAction(PowerId.Doom, Amount: 10)
                {
                    To = ApplyPowerAction.Where.Target,
                    Multiplied = new SimMultiplier(new CountCondition(SimCounted.TargetPower, SimCompare.Equal, Than: 0) { Power = PowerId.Doom }, Per: 5) { Every = 10 },
                },
            },
        };
        Assert.Equal(after, Assert.Single(ThePlay.Leaves(state, noEscape)).Enemies[0].Powers[PowerId.Doom]);
    }

    [Fact]
    public void StampedesBodySlamDealsTheBlockYourTurnGained()
    {
        // The board: no block. You play a Defend of 8; Stampede plays Body Slam from your hand as your turn ends, with 8 block: 8 damage, where the
        // board's number was 0.
        var state = Fight(Enemy(id: 1, hp: 50));
        state.You.Stampede = 1;
        var bodySlam = new SimPlay
        {
            Name = "BodySlam", IsAttack = true, AutoPlay = true, HandCard = 11, HandDelta = -1, TargetId = 1,
            Card = new SimCardPlay(new SimCard("BodySlam", SimCardType.Attack), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { Calculated(Counting(SimCounted.OwnerBlock), calculationBase: 0, perCount: 1, atBoard: 0, targets: 1) },
        };
        state.You.AutoHand = new() { new SimHandCard { Id = 11, Name = "BodySlam", IsAttack = true, Cost = 1, Plays = { bodySlam } } };
        var defend = new SimPlay { Name = "Defend", BlockAmount = 8, BlockGains = 1, HandCard = 12, HandDelta = -1 };
        var outcome = SimEngine.Run(state, defend);
        Assert.All(outcome.Branches, branch => Assert.Equal(42, branch.Enemy(id: 1)!.Hp));
        Assert.Empty(outcome.UnmodelledReasons);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 6)]
    public void BodySlamCountsBlockAnEarlierStepGained(bool blockFirst, int expected)
    {
        var state = Fight(Enemy(id: 0, hp: 50));
        var body = new List<SimAction>();
        if (blockFirst) body.Add(Block(baseBlock: 6));
        body.Add(Calculated(Counting(SimCounted.OwnerBlock), calculationBase: 0, perCount: 1, atBoard: 0, targets: 0));
        var after = Assert.Single(After(state, Played("BodySlam", target: 0, body.ToArray())));
        Assert.Equal(50 - expected, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void BullyCountsTheVulnerableOnItsTargetAsItHits()
    {
        // Bully: 4 + 2 per Vulnerable. The board's target has 1 (6 at the read); 2 more put on first: 4 + 2×3 = 10, ×1.5 for Vulnerable = 15.
        var target = Enemy(id: 0, hp: 50);
        target.Powers = target.Powers.With(PowerId.Vulnerable, amount: 1);
        var state = Fight(target);
        var applied = new ApplyPowerAction(PowerId.Vulnerable, Amount: 2) { Debuff = true };
        var bully = Calculated(Counting(SimCounted.TargetPower, PowerId.Vulnerable), calculationBase: 4, perCount: 2, atBoard: 6, targets: 0);
        var after = Assert.Single(After(state, Played("Bully", target: 0, applied, bully)));
        Assert.Equal(50 - 15, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void TimesUpCountsTheDoomOnItsTargetAsItHits()
    {
        // Time's Up: its target's Doom. 5 at the read; 7 more applied first: 12.
        var target = Enemy(id: 0, hp: 50);
        target.Powers = target.Powers.With(PowerId.Doom, amount: 5);
        var state = Fight(target);
        var applied = new ApplyPowerAction(PowerId.Doom, Amount: 7) { Debuff = true };
        var timesUp = Calculated(Counting(SimCounted.TargetPower, PowerId.Doom), calculationBase: 0, perCount: 1, atBoard: 5, targets: 0);
        var after = Assert.Single(After(state, Played("TimesUp", target: 0, applied, timesUp)));
        Assert.Equal(50 - 12, after.Enemy(id: 0)!.Hp);
    }

    /// <summary>
    /// Rend: 10 + 5 per power on its target that's a debuff at its amount and isn't temporary (target?.Powers.Count(ShouldCountPower) ?? 0, decision
    /// #668). The board's target has Weak and a Strength loss (both debuffs) and Piercing Wail (a debuff, but an ITemporaryPower: not counted), so the
    /// read gave 20; Poison put on first is one more: 25. Without it, the board's 20.
    /// </summary>
    [Theory]
    [InlineData(true, 25)]
    [InlineData(false, 20)]
    public void RendCountsTheDebuffsOnItsTargetAsItHits(bool poisonFirst, int expected)
    {
        var target = Enemy(id: 0, hp: 60);
        target.Powers = target.Powers.With(PowerId.Weak, amount: 1).With(PowerId.Strength, amount: -2).With(PowerId.PiercingWail, amount: 2);
        var state = Fight(target);
        var body = new List<SimAction>();
        if (poisonFirst) body.Add(new ApplyPowerAction(PowerId.Poison, Amount: 3) { Debuff = true });
        body.Add(Calculated(Counting(SimCounted.TargetDebuffs), calculationBase: 10, perCount: 5, atBoard: 20, targets: 0));
        var after = Assert.Single(After(state, Played("Rend", target: 0, body.ToArray())));
        Assert.Equal(60 - expected, after.Enemy(id: 0)!.Hp);
    }

    /// <summary>Strength above 0 is a buff at its amount (PowerModel.GetTypeForAmount: a counter that can go below 0 is a debuff only there): not counted.</summary>
    [Fact]
    public void RendLeavesOutBuffs()
    {
        var target = Enemy(id: 0, hp: 60);
        target.Powers = target.Powers.With(PowerId.Strength, amount: 3);
        var state = Fight(target);
        var rend = Calculated(Counting(SimCounted.TargetDebuffs), calculationBase: 10, perCount: 5, atBoard: 99, targets: 0);
        var after = Assert.Single(After(state, Played("Rend", target: 0, rend)));
        Assert.Equal(60 - 10, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ATargetsPowerOnAnAttackOnSeveralEnemiesIsNone()
    {
        // AttackCommand calculates with Calculate(singleTarget), null while more than one target is left: the power counts for nothing then.
        var first = Enemy(id: 0, hp: 50);
        first.Powers = first.Powers.With(PowerId.Doom, amount: 5);
        var state = Fight(first, Enemy(id: 1, hp: 50));
        var allOfThem = Calculated(Counting(SimCounted.TargetPower, PowerId.Doom), calculationBase: 3, perCount: 1, atBoard: 8, mode: SimPlay.Target.All, targets: new[] { 0, 1 });
        var after = Assert.Single(After(state, Played("Doomed", target: Who.None, allOfThem)));
        Assert.Equal(47, after.Enemy(id: 0)!.Hp);
        Assert.Equal(47, after.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void MindBlastCountsYourDrawPileAsItHits()
    {
        // Mind Blast: the cards in your draw pile. 5 at the read; 2 drawn first: 3.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        var drawn = new CardEventAction(CardEvent.Drawn, Count: 2);
        var mindBlast = Calculated(Counting(SimCounted.DrawPile), calculationBase: 0, perCount: 1, atBoard: 5, targets: 0);
        var after = Assert.Single(After(state, Played("MindBlast", target: 0, drawn, mindBlast)));
        Assert.Equal(50 - 3, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ADrawPileNotFollowedByCardKeepsTheBoardsNumber()
    {
        // A draw pile followed neither by card nor by count (one no test sets, or one unreadable): the board's number stays.
        var state = Fight(Enemy(id: 0, hp: 50));
        var mindBlast = Calculated(Counting(SimCounted.DrawPile), calculationBase: 0, perCount: 1, atBoard: 5, targets: 0);
        var after = Assert.Single(After(state, Played("MindBlast", target: 0, mindBlast)));
        Assert.Equal(45, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void ADrawPileFollowedByCountIsThatCount()
    {
        // A teammate's draw pile is followed by its count (decision #730: SimPlayer.DrawPileCount): 5 at the read, 2 drawn since: 3.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.DrawPileCount = 3;
        var mindBlast = Calculated(Counting(SimCounted.DrawPile), calculationBase: 0, perCount: 1, atBoard: 5, targets: 0);
        var after = Assert.Single(After(state, Played("MindBlast", target: 0, mindBlast)));
        Assert.Equal(47, after.Enemy(id: 0)!.Hp);
    }

    /// <summary>
    /// Stack as the adapter builds it (decision #733): CreatureCmd.GainBlock of CalculatedBlock.Calculate(...), CalculationBase + CalculationExtra (1) ×
    /// PileType.Discard.GetPile(card.Owner).Cards.Count(), asked as the gain runs; the board's where the pile isn't followed.
    /// </summary>
    private static SimScript Stack(decimal calculationBase, decimal atBoard) =>
        Played("Stack", target: Who.None, new GainBlockAction(Times: 1, Base: calculationBase, SimProps.Move)
        {
            BaseFrom = SimBlockBase.Counted, Multiplied = new SimMultiplier(Counting(SimCounted.DiscardPile), Per: 1), CountedAtBoard = atBoard - calculationBase,
        });

    [Fact]
    public void StackCountsYourDiscardPileAsItGains()
    {
        // 3 cards in your discard pile at the read (3 block); a card played from your hand before it goes there: 4. Stack played later in a simulation
        // than the read (Simpleton's pick of it as your turn ends, a pile's auto-play of it) gains what the pile holds then.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.HandCount = 2;
        state.You.Draw = new SimDrawPile { Discard = new() { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        var defend = new SimScript
        {
            Name = "Defend",
            Actions = { new CardPlayAction(new SimCardPlay(Card("Defend", SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Array.Empty<SimAction>())
                { FromHand = true, HandCard = 1, PileProfile = new SimDrawCard("plain") } },
        };
        var played = Assert.Single(After(state, defend));
        Assert.Equal(4, played.You.Draw!.DiscardCount);
        Assert.Equal(4, Assert.Single(After(played, Stack(calculationBase: 0, atBoard: 3))).You.Block);
        // Upgraded (CalculationBase 3): 7.
        Assert.Equal(7, Assert.Single(After(played, Stack(calculationBase: 3, atBoard: 6))).You.Block);
    }

    [Fact]
    public void StacksDiscardPileFollowedByCountOrNotAtAll()
    {
        // A teammate's discard pile by its count (decision #730): 5. Followed neither way: the board's 3.
        var counted = Fight(Enemy(id: 0, hp: 50));
        counted.You.DiscardPileCount = 5;
        Assert.Equal(5, Assert.Single(After(counted, Stack(calculationBase: 0, atBoard: 3))).You.Block);
        Assert.Equal(3, Assert.Single(After(Fight(Enemy(id: 0, hp: 50)), Stack(calculationBase: 0, atBoard: 3))).You.Block);
    }

    /// <summary>
    /// Sacrifice as the adapter builds it (decision #663): its code works its block out before CreatureCmd.Kill of Osty (decimal blockGain =
    /// CalculatedBlock.Calculate(...): Osty's max HP × 3 while he lives) and gains it after, so the amount is kept where the code stores it
    /// (KeepAmountAction at the play's start) and the gain adds it (SimBlockBase.Kept); both steps only while Osty isn't missing.
    /// </summary>
    private static SimScript Sacrifice(decimal atBoard)
    {
        // The code's one test (Osty.CheckMissingWithAnim), asked once at the play's start and kept for both steps, as the adapter reads it.
        var missing = new OstyMissingCondition { At = "OnPlay:missing" };
        var alive = new NotCondition(missing);
        return Played("Sacrifice", target: Who.None, new AskAction(missing),
            new KeepAmountAction("CalculatedBlock", new SimMultiplier(Counting(SimCounted.OstyMaxHp), Per: 3), atBoard),
            new WhenAction(alive, new SimAction[] { new KillOstyAction() }),
            new WhenAction(alive, new SimAction[] { new GainBlockAction(Times: 1, Base: 0, SimProps.Move) { BaseFrom = SimBlockBase.Kept, KeptValue = "CalculatedBlock" } }));
    }

    [Fact]
    public void SacrificeGainsOstysMaxHpAsItWasBeforeItKillsHim()
    {
        // Osty at 5 of 12: Sacrifice kills him and gains 36. A base asked as the gain runs would read him dead (0).
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.WithOsty(hp: 5);
        state.You.OstyMaxHp = 12;
        var after = Assert.Single(After(state, Sacrifice(atBoard: 36)));
        Assert.Equal(0, after.You.OstyHp);
        Assert.Equal(36, after.You.Block);
    }

    [Fact]
    public void SacrificeAfterASummonGainsOstysNewMaxHp()
    {
        // A summon of 4 before it (an earlier step: Bodyguard's, or a play before an auto-play of Sacrifice) takes Osty's max HP to 16: 48 where the
        // board's number was 36.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.WithOsty(hp: 5);
        state.You.OstyMaxHp = 12;
        var summoned = Assert.Single(After(state, Played("Bodyguard", target: Who.None, new SummonAction(Amount: 4))));
        var after = Assert.Single(After(summoned, Sacrifice(atBoard: 36)));
        Assert.Equal(48, after.You.Block);
    }

    [Fact]
    public void SacrificeWithOstyDeadGainsNothing()
    {
        // Osty dead: CheckMissingWithAnim stops the play (no kill, no block); the kept amount is 0 (IsOstyAlive false) whatever the board gave.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.WithOsty(hp: 0);
        state.You.OstyMaxHp = 12;
        var after = Assert.Single(After(state, Sacrifice(atBoard: 36)));
        Assert.Equal(0, after.You.Block);
    }

    /// <summary>
    /// Unleash and Protector as the adapter builds them (decision #664): Osty's attack (AttackCommand.FromOsty) of CalculationBase + ExtraDamage ×
    /// his HP (Unleash) or max HP (Protector) while he's there and alive (osty != null &amp;&amp; osty.IsAlive ? osty.CurrentHp : 0), asked as it hits.
    /// </summary>
    private static AttackAction ByOsty(SimCounted counted, decimal calculationBase, decimal atBoard) =>
        Calculated(Counting(counted), calculationBase, perCount: 1, atBoard, targets: 0) with { ByOsty = true };

    [Theory]
    [InlineData(SimCounted.OstyHp, 6, 15)]
    [InlineData(SimCounted.OstyMaxHp, 10, 26)]
    public void UnleashAndProtectorCountOstyAsTheyHitAfterASummon(SimCounted counted, int calculationBase, int expected)
    {
        // Osty at 5 of 12 (the board: Unleash 6 + 5 = 11, Protector 10 + 12 = 22). A summon of 4 first raises his max HP to 16 and heals him to 9:
        // Unleash deals 6 + 9 = 15, Protector 10 + 16 = 26.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.WithOsty(hp: 5);
        state.You.OstyMaxHp = 12;
        var summoned = Assert.Single(After(state, Played("Bodyguard", target: Who.None, new SummonAction(Amount: 4))));
        Assert.Equal(9, summoned.You.OstyHp);
        var atBoard = counted == SimCounted.OstyHp ? 11 : 22;
        var after = Assert.Single(After(summoned, Played("Unleash", target: 0, ByOsty(counted, calculationBase, atBoard))));
        Assert.Equal(50 - expected, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AReplayedUnleashCountsTheHpThornsTookFromOsty()
    {
        // Unleash played twice (Burst's or Echo Form's replay) into 3 Thorns, Osty at 10 of 12: its first play deals 6 + 10 = 16 and Thorns hits
        // Osty back to 7; its second deals 6 + 7 = 13, where the board's number gave 16 again.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.Enemies[0].Thorns = 3;
        state.You.WithOsty(hp: 10);
        state.You.OstyMaxHp = 12;
        var unleash = new SimPlay
        {
            Name = "Unleash", IsAttack = true, ByOsty = true, TargetId = 0, Plays = 2,
            Card = new SimCardPlay(new SimCard("Unleash", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 2, AutoPlay: false),
            Body = { ByOsty(SimCounted.OstyHp, calculationBase: 6, atBoard: 16) },
        };
        var outcome = SimEngine.Run(state, unleash);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(outcome.Branches, branch => Assert.Equal(50 - 16 - 13, branch.Enemy(id: 0)!.Hp));
    }

    [Fact]
    public void PreciseCutCountsYourHandAsItHits()
    {
        // Precise Cut: 13 - 2 per card in your hand but itself (-(card in hand ? hand - 1 : hand): it plays from the play pile, so your hand then).
        // 3 others at the read (7); 2 drawn first: 13 - 2×5 = 3.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.HandCount = 3;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 5) } };
        var drawn = new CardEventAction(CardEvent.Drawn, Count: 2);
        var preciseCut = Calculated(Counting(SimCounted.HandCards), calculationBase: 13, perCount: -2, atBoard: 7, targets: 0);
        var after = Assert.Single(After(state, Played("PreciseCut", target: 0, drawn, preciseCut)));
        Assert.Equal(5, after.You.HandCount);
        Assert.Equal(50 - 3, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void PreciseCutPastItsBaseDealsNothing()
    {
        // 9 cards in your hand: 13 - 18 = -5, which deals nothing (the damage math's floor of 0), as the board's number did.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.HandCount = 9;
        var preciseCut = Calculated(Counting(SimCounted.HandCards), calculationBase: 13, perCount: -2, atBoard: -5, targets: 0);
        var after = Assert.Single(After(state, Played("PreciseCut", target: 0, preciseCut)));
        Assert.Equal(50, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AshenStrikeCountsYourExhaustPileAsItHits()
    {
        // Ashen Strike: 6 + 3 per card in your exhaust pile. 2 at the read (12); 2 more exhausted first: 6 + 3×4 = 18.
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.ExhaustPile = 2;
        var exhausted = new CardEventAction(CardEvent.Exhausted, Count: 2) { Indirect = true };
        var ashenStrike = Calculated(Counting(SimCounted.ExhaustPile), calculationBase: 6, perCount: 3, atBoard: 12, targets: 0);
        var after = Assert.Single(After(state, Played("AshenStrike", target: 0, exhausted, ashenStrike)));
        Assert.Equal(50 - 18, after.Enemy(id: 0)!.Hp);
    }

    /// <summary>
    /// Barrage: 5 damage, CalculationBase 0 + 1 hit per orb you have (card.Owner.PlayerCombatState.OrbQueue.Orbs.Count, decision #669), worked out as its
    /// OnPlay builds the attack (kept at the play's start), then through the game's hit-count hooks taken on the board for each count.
    /// </summary>
    private static SimScript Barrage(int hitsAtBoard, IReadOnlyList<int>? hooked = null) =>
        Played("Barrage", target: 0,
            new KeepAmountAction("CalculatedHits", new SimMultiplier(Counting(SimCounted.Orbs), Per: 1), hitsAtBoard),
            new AttackAction(Hits: hitsAtBoard, SimPlay.Target.Single, new DamageSpec(5, SimProps.Move))
            {
                HitsKept = "CalculatedHits", HitsBase = 0, HitsWithHooks = hooked ?? Enumerable.Range(0, 11).ToList(),
            });

    private static SimState WithOrbs(int orbs)
    {
        var state = Fight(Enemy(id: 0, hp: 50));
        state.You.OrbCapacity = 3;
        for (var i = 0; i < orbs; i++) state.You.Orbs.Add(new SimOrb { Kind = OrbKind.Lightning });
        return state;
    }

    [Theory]
    [InlineData(3, 15)]
    [InlineData(0, 0)]
    public void BarragesHitsAreYourOrbsAsItPlays(int orbs, int dealt)
    {
        // The board read 1 orb (1 hit); the orbs as it plays decide (3 channeled since: 3 hits; all evoked: none).
        var after = Assert.Single(After(WithOrbs(orbs), Barrage(hitsAtBoard: 1)));
        Assert.Equal(50 - dealt, after.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void BarragesHitsGoThroughTheHitCountHooks()
    {
        // Thumbscrew (one more hit past one), taken on the board for each count: 2 orbs, 3 hits.
        var thumbscrew = Enumerable.Range(0, 11).Select(count => count > 1 ? count + 1 : count).ToList();
        var after = Assert.Single(After(WithOrbs(orbs: 2), Barrage(hitsAtBoard: 1, thumbscrew)));
        Assert.Equal(50 - 15, after.Enemy(id: 0)!.Hp);
    }
}
