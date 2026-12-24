using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.ValueProps;
using SpireQoL.Procs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What a card's play does, end to end: the card built from the game's own objects (GameFight), read by the adapter and played by
/// the simulator, its outcome checked (decision #182, docs/CARD_PROGRAMS.md). They test what happens, not how the code is built, so
/// they hold through a rewrite of either. A bug in a card's play gets a case here as well as its simulator test.
/// </summary>
[Collection(GameFightCollection.Name)]
public class PlayBehaviourTests
{
    private const int StartHp = 80;

    // ---- the fight

    private static Creature Enemy(GameFight gameFight, int hp = 200)
    {
        var enemy = gameFight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(hp);
        enemy.SetCurrentHpInternal(hp);
        return enemy;
    }

    private static GameFight Fight()
    {
        var gameFight = new GameFight();
        gameFight.Me.Creature.SetMaxHpInternal(StartHp);
        gameFight.Me.Creature.SetCurrentHpInternal(StartHp);
        gameFight.Me.PlayerCombatState!.Energy = 3;
        return gameFight;
    }

    private static T Power<T>(Creature creature, int amount) where T : PowerModel
    {
        var power = (T)ModelDb.Power<T>().ToMutable();
        power.ApplyInternal(creature, amount);
        return power;
    }

    private static T Relic<T>(GameFight gameFight) where T : RelicModel
    {
        var relic = (T)ModelDb.Relic<T>().ToMutable();
        gameFight.Me.AddRelicInternal(relic);
        return relic;
    }

    private static void Cards<T>(GameFight gameFight, int count, PileType pile) where T : CardModel
    {
        for (var i = 0; i < count; i++) gameFight.Add<T>(pile);
    }

    /// <summary>The card played at <paramref name="target"/> (none: untargeted), every branch right after it resolves.</summary>
    private static List<SimState> PlayOut(GameFight gameFight, CardModel card, Creature? target = null, int plays = 1)
    {
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, target == null ? Who.None : ids[target], plays: plays);
        SimEngine.ApplyPlayTo(start, play, out var branches, out var truncated);
        Assert.False(truncated);
        Assert.NotEmpty(branches);
        return branches;
    }

    private static SimState Only(List<SimState> branches) => Assert.Single(branches);

    // ---- order: the card's code decides it

    [Fact]
    public void IronWaveBlocksBeforeItAttacksSoThornsHitsTheBlock()
    {
        // IronWave.OnPlay: GainBlock, then Attack. Thorns (BeforeDamageReceived) answers the attack with unpowered damage, which the
        // block just gained takes. The crossed Thorns tab shows either way: the attack sets it off and uses up block.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<ThornsPower>(enemy, amount: 3);
        var after = Only(PlayOut(gameFight, gameFight.Add<IronWave>(), enemy));
        Assert.Equal(StartHp, after.You.Hp);
        Assert.Equal(5 - 3, after.You.Block);
        Assert.True(after.Fired.Has(nameof(ThornsPower)));
        Assert.Equal(200 - 5, after.Enemies[0].Hp);
    }

    [Fact]
    public void DashBlocksBeforeItAttacks()
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<ThornsPower>(enemy, amount: 4);
        var after = Only(PlayOut(gameFight, gameFight.Add<Dash>(), enemy));
        Assert.Equal(StartHp, after.You.Hp);
        Assert.Equal(10 - 4, after.You.Block);
    }

    [Fact]
    public void FiendFiresExhaustsSetOffCharonsAshesBeforeItsAttackKills()
    {
        // FiendFire.OnPlay exhausts the hand, then attacks: Charon's Ashes (AfterCardExhausted) hits first, even when the attack
        // would kill (a dev review: the lethal Fiend Fire showed no Charon's Ashes tab).
        var gameFight = Fight();
        var enemy = Enemy(gameFight, hp: 10);
        Relic<CharonsAshes>(gameFight);
        var card = gameFight.Add<FiendFire>();
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Hand);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.True(after.Fired.Has(nameof(CharonsAshes)));
        Assert.True(after.Enemies[0].Hp <= 0);
    }

    [Fact]
    public void FiendFireWithDarkEmbraceDrawsForEachCardItExhaustsAndKeepsThem()
    {
        // Each exhaust draws one (DarkEmbracePower.AfterCardExhausted) into the room the card left; the drawn cards stay (a dev
        // review: 7 drawn where 2 were predicted). Fiend Fire exhausts itself afterwards (its Exhaust keyword), which draws a tenth.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<DarkEmbracePower>(gameFight.Me.Creature, amount: 1);
        var card = gameFight.Add<FiendFire>();
        Cards<StrikeIronclad>(gameFight, count: 9, PileType.Hand);
        Cards<DefendIronclad>(gameFight, count: 12, PileType.Draw);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.Equal(10, after.PlayEvents[CardEvent.Drawn]);
        Assert.Equal(10, after.You.HandCount);
    }

    [Fact]
    public void BattleTranceDrawsBeforeItsNoDraw()
    {
        // BattleTrance.OnPlay: Draw, then apply No Draw: its own draws happen.
        var gameFight = Fight();
        var card = gameFight.Add<BattleTrance>();
        Cards<DefendIronclad>(gameFight, count: 5, PileType.Draw);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(3, after.PlayEvents[CardEvent.Drawn]);
        Assert.Equal(3, after.You.HandCount);
    }

    // ---- amounts and conditions

    [Fact]
    public void ViciousDrawsItsAmountForEachVulnerableApplied()
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<ViciousPower>(gameFight.Me.Creature, amount: 2);
        var card = gameFight.Add<Bash>();
        Cards<DefendIronclad>(gameFight, count: 5, PileType.Draw);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.Equal(2, after.PlayEvents[CardEvent.Drawn]);
    }

    [Fact]
    public void SunderGivesItsEnergyOnlyWhenItKills()
    {
        // Sunder.OnPlay: Attack, then GainEnergy only if a hit killed its target, with another enemy keeping the fight going.
        var killed = Fight();
        var weak = Enemy(killed, hp: 5);
        Enemy(killed);
        var killedAfter = Only(PlayOut(killed, killed.Add<Sunder>(), weak));
        var survived = Fight();
        var strong = Enemy(survived, hp: 200);
        var survivedAfter = Only(PlayOut(survived, survived.Add<Sunder>(), strong));
        Assert.Equal(survivedAfter.You.Energy + 3, killedAfter.You.Energy);
        // The last enemy's death ends the fight: PlayerCmd.GainEnergy gives nothing once CombatManager.IsEnding (decision #301).
        var won = Fight();
        var last = Enemy(won, hp: 5);
        Assert.Equal(survivedAfter.You.Energy, Only(PlayOut(won, won.Add<Sunder>(), last)).You.Energy);
    }

    [Fact]
    public void WhirlwindHitsOncePerEnergy()
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var after = Only(PlayOut(gameFight, gameFight.Add<Whirlwind>(), enemy));
        Assert.Equal(200 - 3 * 5, after.Enemies[0].Hp);
    }

    [Fact]
    public void SecondWindExhaustsEachCardThenGainsItsBlock()
    {
        // SecondWind.OnPlay: for each non-Attack in hand, Exhaust it, then GainBlock. Feel No Pain gains block on each exhaust.
        var gameFight = Fight();
        Enemy(gameFight);
        Power<FeelNoPainPower>(gameFight.Me.Creature, amount: 3);
        var card = gameFight.Add<SecondWind>();
        Cards<DefendIronclad>(gameFight, count: 2, PileType.Hand);
        gameFight.Add<StrikeIronclad>();
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(2 * 5 + 2 * 3, after.You.Block);
        Assert.Equal(1, after.You.HandCount);
    }

    [Fact]
    public void ForgottenRitualGainsWhenTheFightsLogHasAnExhaustThisTurn()
    {
        // ForgottenRitual.OnPlay: GainEnergy only if WasCardExhaustedThisTurn (a CardExhaustedEntry of yours this turn). The ledger is seeded
        // from the game's log with the start state (decision #191); one from an earlier turn doesn't count.
        var log = GameFight.Log;
        log.Clear();
        try
        {
            var before = Fight();
            var earlier = before.Add<DefendIronclad>(PileType.Exhaust);
            log.Add(new MegaCrit.Sts2.Core.Combat.History.Entries.CardExhaustedEntry(earlier, before.Combat.RoundNumber - 1, before.Combat.CurrentSide, CombatManager.Instance.History, before.Combat.Players));
            var none = Only(PlayOut(before, before.Add<ForgottenRitual>()));
            var exhausted = Fight();
            var card = exhausted.Add<DefendIronclad>(PileType.Exhaust);
            log.Add(new MegaCrit.Sts2.Core.Combat.History.Entries.CardExhaustedEntry(card, exhausted.Combat.RoundNumber, exhausted.Combat.CurrentSide, CombatManager.Instance.History, exhausted.Combat.Players));
            var gained = Only(PlayOut(exhausted, exhausted.Add<ForgottenRitual>()));
            Assert.Equal(none.You.Energy + 3, gained.You.Energy);
        }
        finally
        {
            log.Clear();
        }
    }

    [Fact]
    public void SpiteHitsTwiceWhenYouLostHpThisTurn()
    {
        // Spite.OnPlay: hitCount = LostHpThisTurn ? HitCount : 1 (DamageReceivedEntry, yours, UnblockedDamage > 0). Each way's attack is on
        // its condition, asked on the ledger as the play runs (decision #191); damage your block took doesn't count.
        var log = GameFight.Log;
        log.Clear();
        try
        {
            var blocked = Fight();
            var blockedEnemy = Enemy(blocked);
            log.Add(new MegaCrit.Sts2.Core.Combat.History.Entries.DamageReceivedEntry(new DamageResult(blocked.Me.Creature, ValueProp.Move) { UnblockedDamage = 0, BlockedDamage = 6 },
                blocked.Me.Creature, blockedEnemy, null, blocked.Combat.RoundNumber, blocked.Combat.CurrentSide, CombatManager.Instance.History, blocked.Combat.Players));
            Assert.Equal(200 - 5, Only(PlayOut(blocked, blocked.Add<Spite>(), blockedEnemy)).Enemies[0].Hp);
            log.Clear();
            var hurt = Fight();
            var hurtEnemy = Enemy(hurt);
            log.Add(new MegaCrit.Sts2.Core.Combat.History.Entries.DamageReceivedEntry(new DamageResult(hurt.Me.Creature, ValueProp.Move) { UnblockedDamage = 3 },
                hurt.Me.Creature, hurtEnemy, null, hurt.Combat.RoundNumber, hurt.Combat.CurrentSide, CombatManager.Instance.History, hurt.Combat.Players));
            Assert.Equal(200 - 2 * 5, Only(PlayOut(hurt, hurt.Add<Spite>(), hurtEnemy)).Enemies[0].Hp);
        }
        finally
        {
            log.Clear();
        }
    }

    [Fact]
    public void EchoFormPlaysTheTurnsFirstCardTwiceAndAfterThatOnce()
    {
        // EchoFormPower.ModifyCardPlayCount: once more while fewer than its amount of your card plays this turn were the first of their series
        // (the game's log). The simulator decides it as the play starts, from the ledger (decision #191).
        var log = GameFight.Log;
        log.Clear();
        try
        {
            var first = Fight();
            var enemy = Enemy(first);
            Power<EchoFormPower>(first.Me.Creature, amount: 1);
            var firstStrike = first.Add<StrikeIronclad>();
            var firstAfter = Only(PlayOut(first, firstStrike, enemy, plays: CardPlays.Count(firstStrike)));
            Assert.Equal(200 - 2 * 6, firstAfter.Enemies[0].Hp);

            var later = Fight();
            var laterEnemy = Enemy(later);
            Power<EchoFormPower>(later.Me.Creature, amount: 1);
            var played = later.Add<DefendIronclad>(PileType.Discard);
            var earlier = new CardPlay
            {
                Card = played, Player = later.Me, Target = null, ResultPile = PileType.Discard, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1,
                Resources = new ResourceInfo { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 },
            };
            log.Add(new MegaCrit.Sts2.Core.Combat.History.Entries.CardPlayStartedEntry(earlier, later.Combat.RoundNumber, later.Combat.CurrentSide, CombatManager.Instance.History, later.Combat.Players));
            var strike = later.Add<StrikeIronclad>();
            var laterAfter = Only(PlayOut(later, strike, laterEnemy, plays: CardPlays.Count(strike)));
            Assert.Equal(200 - 6, laterAfter.Enemies[0].Hp);
        }
        finally
        {
            log.Clear();
        }
    }

    // ---- a pick in the middle of a play is each way of picking (decision #441)

    [Fact]
    public void AcrobaticsWithASlyCardInHandFollowsItPlayingItselfAsAWayOfPicking()
    {
        // Acrobatics draws 3, then you pick a card to discard. Which one is your own decision, each way followed: a Defend, or Reflex, which plays itself
        // as it's discarded (Sly: CardCmd.DiscardAndDraw's AutoPlay) and draws 2. Nothing is marked unknown; the draw and the discard are in every way.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<Acrobatics>();
        gameFight.Add<Reflex>();
        Cards<DefendIronclad>(gameFight, count: 5, PileType.Draw);
        Assert.False(SpireQoL.Procs.Programs.BoardCounts.DiscardsSlyWithoutPick(card));
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(3, branch.PlayEvents[CardEvent.Drawn]));
        Assert.All(branches, branch => Assert.Equal(1, branch.PlayEvents[CardEvent.Discarded]));
        Assert.Equal(new[] { 1 + 3 - 1, 1 + 3 - 1 + 2 }, branches.Select(branch => branch.You.HandCount).Order());
    }

    [Fact]
    public void StormOfSteelDiscardingASlyCardPlaysItBeforeItsShivs()
    {
        // The whole hand goes, no pick (decision #579): Reflex certainly plays itself once the hand is discarded (CardCmd.Discard's AutoPlay) and draws 2,
        // then Storm of Steel makes a Shiv for each card it discarded. Nothing is unknown.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<StormOfSteel>();
        gameFight.Add<Reflex>();
        gameFight.Add<DefendIronclad>();
        Cards<DefendIronclad>(gameFight, count: 5, PileType.Draw);
        Assert.True(SpireQoL.Procs.Programs.BoardCounts.DiscardsSlyWithoutPick(card));
        var after = Only(PlayOut(gameFight, card));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2, after.PlayEvents[CardEvent.Discarded]);
        Assert.Equal(2 + 2, after.You.HandCount);
    }

    [Fact]
    public void CalculatedGambleDrawsBeforeItsSlyCardPlaysItself()
    {
        // CardCmd.DiscardAndDraw: the hand (Reflex, a Defend) is discarded, its 2 draws empty the draw pile, and only then Reflex plays itself and draws 2:
        // the draw pile is empty, so your discard pile (the Defend; Reflex is being played) is shuffled in and 1 is drawn (decision #579). Reflex playing
        // first would have drawn both Defends, and the Gamble's draws 2 after a shuffle of both cards: 4 in all.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<CalculatedGamble>();
        gameFight.Add<Reflex>();
        gameFight.Add<DefendIronclad>();
        Cards<DefendIronclad>(gameFight, count: 2, PileType.Draw);
        var after = Only(PlayOut(gameFight, card));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2, after.PlayEvents[CardEvent.Discarded]);
        Assert.Equal(2, after.PlayEvents[CardEvent.Drawn]);
        Assert.Equal(2 + 1, after.You.HandCount);
    }

    [Fact]
    public void CalculatedGambleShufflingItsSlyCardIntoYourDrawPileIsUnknown()
    {
        // One card in the draw pile: the Gamble's second draw shuffles the discard pile in, Reflex with it, before Reflex plays itself. Where it is then
        // (your draw pile or your hand) isn't followed: unknown, never a play from the discard pile.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<CalculatedGamble>();
        gameFight.Add<Reflex>();
        gameFight.Add<DefendIronclad>();
        Cards<DefendIronclad>(gameFight, count: 1, PileType.Draw);
        Assert.All(PlayOut(gameFight, card), branch => Assert.Contains("shuffled into your draw pile", branch.Unmodelled));
    }

    // ---- the cards' own hooks: they listen from your piles, after your powers and relics

    [Fact]
    public void AVoidItDrawsTakesItsEnergy()
    {
        // Shrug It Off draws the Void, whose own AfterCardDrawn takes 1 energy: the adapter reads it among the cards that listen from
        // your piles (SimPlayer.Cards), with its energy in its draw profile.
        int EnergyAfterDrawing<T>() where T : CardModel
        {
            var gameFight = Fight();
            Enemy(gameFight);
            var card = gameFight.Add<ShrugItOff>();
            gameFight.Add<T>(PileType.Draw);
            return Only(PlayOut(gameFight, card)).You.Energy;
        }
        Assert.Equal(EnergyAfterDrawing<DefendIronclad>() - 1, EnergyAfterDrawing<MegaCrit.Sts2.Core.Models.Cards.Void>());
    }

    // ---- what happens between plays

    [Fact]
    public void KunaisDexterityLandsBetweenTwoPlaysOfIronWave()
    {
        // Kunai counts the first play (AfterCardPlayed) and gives Dexterity, which the second play's block gets.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var kunai = Relic<Kunai>(gameFight);
        AccessTools.Field(typeof(Kunai), "_attacksPlayedThisTurn").SetValue(kunai, 2);
        var after = Only(PlayOut(gameFight, gameFight.Add<IronWave>(), enemy, plays: 2));
        Assert.Equal(5 + 6, after.You.Block);
        Assert.Equal(1, after.You.Powers[PowerId.Dexterity]);
    }

    [Fact]
    public void TuningForkFiresOnACardWhosePickIsYours()
    {
        // A choice mid-play decides which card, not that the play goes on: Tuning Fork at 9 counts Acrobatics and fires its block.
        var gameFight = Fight();
        Enemy(gameFight);
        var fork = Relic<TuningFork>(gameFight);
        AccessTools.Field(typeof(TuningFork), "_skillsPlayed").SetValue(fork, 9);
        var card = gameFight.Add<Acrobatics>();
        gameFight.Add<StrikeIronclad>();
        Cards<DefendIronclad>(gameFight, count: 5, PileType.Draw);
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.True(branch.Fired.Has(nameof(TuningFork))));
        Assert.All(branches, branch => Assert.Equal(7, branch.You.Block)); // its Block value
    }

    // ---- replays: each play on the board the one before it left (decision #189)

    [Fact]
    public void FiendFireReplayedExhaustsTheHandEachPlayFinds()
    {
        // FiendFire.OnPlay: every card in your hand exhausted, then a hit for each. Played twice with 3 others and nothing to draw: the
        // first play takes the 3 and hits 3 times; the second finds an empty hand (the shared-out count hit 3 times on each play).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<FiendFire>();
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Hand);
        var after = Only(PlayOut(gameFight, card, enemy, plays: 2));
        Assert.Equal(200 - 3 * 7, after.Enemies.Single().Hp);
        Assert.Equal(0, after.You.HandCount);
    }

    [Fact]
    public void FiendFireReplayedWithDarkEmbraceExhaustsWhatTheFirstPlayDrew()
    {
        // With Dark Embrace each exhaust draws a card (DarkEmbracePower.AfterCardExhausted), so the second play exhausts the 3 the first
        // drew and hits 3 more times; its own exhaust after the last play draws once more.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<DarkEmbracePower>(gameFight.Me.Creature, amount: 1);
        var card = gameFight.Add<FiendFire>();
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Hand);
        Cards<DefendIronclad>(gameFight, count: 10, PileType.Draw);
        var after = Only(PlayOut(gameFight, card, enemy, plays: 2));
        Assert.Equal(200 - 6 * 7, after.Enemies.Single().Hp);
        Assert.Equal(3 + 3 + 1, after.You.Drawn);
        Assert.Equal(3 + 1, after.You.HandCount);
    }

    [Fact]
    public void AReplayedExhaustCardExhaustsItselfOnce()
    {
        // The card goes to its result pile once, after the last play (CardModel.OnPlayWrapper): Feel No Pain blocks once for its own
        // exhaust, and once for the one card its first play exhausts.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<FeelNoPainPower>(gameFight.Me.Creature, amount: 3);
        var card = gameFight.Add<FiendFire>();
        gameFight.Add<StrikeIronclad>();
        var after = Only(PlayOut(gameFight, card, enemy, plays: 3));
        Assert.Equal(3 * (1 + 1), after.You.Block);
    }

    [Theory]
    [InlineData(typeof(Acrobatics))]
    [InlineData(typeof(Survivor))]
    [InlineData(typeof(Prepared))]
    public void EachPlayOfAReplayedDiscardDiscards(Type cardType)
    {
        // Acrobatics and Prepared draw, then you discard; Survivor blocks, then you discard: each play discards (the shared-out count
        // gave the second play none). Tough Bandages blocks on each card discarded.
        var gameFight = Fight();
        Enemy(gameFight);
        Relic<ToughBandages>(gameFight);
        var card = (CardModel)typeof(GameFight).GetMethods().Single(method => method.Name == nameof(GameFight.Add) && method.IsGenericMethodDefinition)
            .MakeGenericMethod(cardType).Invoke(gameFight, new object?[] { PileType.Hand, false })!;
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Hand);
        Cards<DefendIronclad>(gameFight, count: 10, PileType.Draw);
        var perPlay = Sts2Mods.Core.Game.Sts2State.Var(card, "Cards", fallback: 1);
        var discards = cardType == typeof(Prepared) ? perPlay : 1;
        var branches = PlayOut(gameFight, card, plays: 2);
        Assert.All(branches, branch => Assert.Equal(2 * discards, branch.Fired[nameof(ToughBandages)]));
        Assert.All(branches, branch => Assert.Equal(discards, branch.PlayEvents[CardEvent.Discarded]));
    }

    [Fact]
    public void SurvivorDiscardingFlickFlackPlaysItIntoAnEnemysThorns()
    {
        // 2.0.1's issue #582 (Survivor against the Toadpoles): you picked Flick-Flack to discard, it played itself (Sly) at every enemy, and the Toadpole's
        // Thorns 2 hit you back into Survivor's block; the prediction had no damage to you. Since decision #441 (2.1.0) each way of picking is a branch and a
        // Sly card discarded plays itself: picking Flick-Flack takes 2 of your 8 block, picking the Strike none (the play check holds the play to your pick:
        // decision #438).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Power<ThornsPower>(enemy, amount: 2);
        var card = gameFight.Add<Survivor>();
        gameFight.Add<FlickFlack>();
        gameFight.Add<StrikeSilent>();
        Cards<DefendSilent>(gameFight, count: 5, PileType.Draw);
        var block = Sts2Mods.Core.Game.Sts2State.Var(card, "Block", fallback: 8);
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(StartHp, branch.You.Hp));
        Assert.Contains(branches, branch => branch.You.Block == block - 2);
        Assert.Contains(branches, branch => branch.You.Block == block);
    }

    [Fact]
    public void TheHermitWithACurseAndAnotherCardTakesOneCard()
    {
        // TheHermit.OnPlay: the card you pick is exhausted if it's a Curse, else discarded. With both in hand, one card leaves; which way
        // it goes is your pick: each way of picking (decision #448), the Curse exhausted in one, the Strike discarded in the other (an exhaust and a
        // discard were once counted, 2 cards leaving; then neither, decision #188).
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<TheHermit>();
        gameFight.Add<Normality>();
        gameFight.Add<StrikeIronclad>();
        Cards<DefendIronclad>(gameFight, count: 10, PileType.Draw);
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Equal(1, branch.You.HandCount - branch.You.Drawn));
        // The card played exhausts itself too: one exhaust more than the pick's.
        var exhaustsSelf = branches.Min(branch => branch.PlayEvents[CardEvent.Exhausted]);
        Assert.Contains(branches, branch => branch.PlayEvents[CardEvent.Discarded] == 1 && branch.PlayEvents[CardEvent.Exhausted] == exhaustsSelf);
        Assert.Contains(branches, branch => branch.PlayEvents[CardEvent.Discarded] == 0 && branch.PlayEvents[CardEvent.Exhausted] == exhaustsSelf + 1);
    }

    // ---- a filtered take's cards (decision #448): the filter's test of each card of your hand, read on its profile

    /// <summary>A fight with Burning Sticks unused (AfterCardExhausted: the first Skill you exhaust is copied), five Strikes to draw.</summary>
    private static GameFight BurningSticksFight()
    {
        var gameFight = Fight();
        Enemy(gameFight);
        Relic<BurningSticks>(gameFight);
        Cards<StrikeIronclad>(gameFight, count: 5, PileType.Draw);
        return gameFight;
    }

    [Fact]
    public void SecondWindsExhaustsAreTheCardsItTakes()
    {
        // SecondWind.OnPlay exhausts every card of your hand that isn't an Attack (GetCards: c.Type != CardType.Attack): a Defend among them is a Skill
        // exhausted, so Burning Sticks copies it, and nothing is unknown (before: `?`, which cards it took not known).
        var gameFight = BurningSticksFight();
        var card = gameFight.Add<SecondWind>();
        gameFight.Add<StrikeIronclad>();
        gameFight.Add<DefendIronclad>();
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.True(branch.Fired.Has(nameof(BurningSticks))));
    }

    [Fact]
    public void SecondWindExhaustingACurseIsntCopied()
    {
        var gameFight = BurningSticksFight();
        var card = gameFight.Add<SecondWind>();
        gameFight.Add<StrikeIronclad>();
        gameFight.Add<Injury>();
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.False(branch.Fired.Has(nameof(BurningSticks))));
    }

    [Fact]
    public void OptimismExhaustsItsSadness()
    {
        // Optimism.OnPlay exhausts each Sadness of your hand (c is Sadness, a Status): beside a Defend, the Sadness is the card exhausted, not copied
        // (upgraded, so it doesn't exhaust itself, a Skill; before: `?`).
        var gameFight = BurningSticksFight();
        var card = gameFight.Add<Optimism>(upgraded: true);
        gameFight.Add<Sadness>();
        gameFight.Add<DefendIronclad>();
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.False(branch.Fired.Has(nameof(BurningSticks))));
    }

    [Fact]
    public void FlakCannonTakesTheBurnFromYourHand()
    {
        // FlakCannon.OnPlay exhausts every Status of yours outside the exhaust pile (GetStatuses: c.Type == CardType.Status && c.Pile.Type != PileType.Exhaust):
        // the Burn in your hand is gone, so it doesn't burn you as your turn ends (before: kept, silently), and each card exhausted is a Status, never copied
        // (before: `?`, its type not read from the filter's test).
        var gameFight = BurningSticksFight();
        var card = gameFight.Add<FlakCannon>();
        gameFight.Add<Burn>();
        gameFight.Add<DefendIronclad>();
        gameFight.Add<DefendIronclad>();
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Empty(branch.You.TurnEndCards));
        Assert.All(branches, branch => Assert.False(branch.Fired.Has(nameof(BurningSticks))));
    }

    /// <summary>
    /// Flak Cannon with statuses in your hand, draw and discard piles (decision #889): <paramref name="hand"/> Dazed beside it, a Burn and a Dazed among the draw
    /// pile's five, a Soot and a Burn in the discard pile.
    /// </summary>
    private static (GameFight Fight, FlakCannon Card, Creature Enemy) FlakFight(int hand, bool upgraded = false, PileType from = PileType.Hand)
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<FlakCannon>(from, upgraded: upgraded);
        Cards<Dazed>(gameFight, count: hand, PileType.Hand);
        Cards<DefendIronclad>(gameFight, count: 3, PileType.Draw);
        gameFight.Add<Burn>(PileType.Draw);
        gameFight.Add<Dazed>(PileType.Draw);
        gameFight.Add<Soot>(PileType.Discard);
        gameFight.Add<Burn>(PileType.Discard);
        gameFight.Add<Burn>(PileType.Exhaust);
        return (gameFight, card, enemy);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void FlakCannonTakesEveryPilesStatuses(int hand, bool upgraded)
    {
        // FlakCannon.GetStatuses goes over AllCards: every status of your hand, draw and discard piles is exhausted, and it hits once for each (its count read
        // before them), the exhaust pile's Burn left out. Before: as many as your hand had cards left once its own statuses had gone (none here).
        var (gameFight, card, _) = FlakFight(hand, upgraded);
        var after = Only(PlayOut(gameFight, card));
        Assert.Null(after.Unmodelled);
        Assert.Equal(hand + 4, after.PlayEvents[CardEvent.Exhausted]);
        Assert.Equal(200 - (hand + 4) * (int)card.DynamicVars.Damage.BaseValue, after.Enemies[0].Hp);
        Assert.Equal((0, 3, 1), (after.You.HandCount, after.You.Draw!.Count, after.You.Draw.DiscardCount)); // Flak Cannon itself in the discard pile
    }

    [Fact]
    public void AStatusJossPaperDrawsAmongFlakCannonsIsExhaustedToo()
    {
        // The owner's report (20261224-073417-5f9bd5): Joss Paper's draw comes among the exhausts (its fifth card exhausted), and a status it draws was
        // already listed, so it's exhausted from your hand: six hits whatever it draws.
        var (gameFight, card, _) = FlakFight(hand: 2);
        AccessTools.PropertySetter(typeof(JossPaper), nameof(JossPaper.CardsExhausted)).Invoke(Relic<JossPaper>(gameFight), new object[] { 3 });
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(200 - 6 * 8, branch.Enemies[0].Hp));
        Assert.All(branches, branch => Assert.Equal(1, branch.You.Drawn));
        Assert.Equal(new[] { 0, 1 }, branches.Select(branch => branch.You.HandCount).Distinct().Order());
        Assert.Equal(2.0 / 5, branches.Where(branch => branch.You.HandCount == 0).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void AReplayedFlakCannonTakesTheDazedPersonalHiveMade()
    {
        // The owner's Entomancer: each hit makes a Dazed into your draw pile (Personal Hive), so a second play exhausts the first's and hits as many times.
        var (gameFight, card, enemy) = FlakFight(hand: 0);
        enemy.SetMaxHpInternal(500);
        enemy.SetCurrentHpInternal(500);
        Power<PersonalHivePower>(enemy, amount: 1);
        var branches = PlayOut(gameFight, card, plays: 2);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(branches, branch => Assert.Equal(500 - (4 + 4) * 8, branch.Enemies[0].Hp));
    }

    [Fact]
    public void FlakCannonOffTheTopOfYourDrawPileTakesEveryPiles()
    {
        // Havoc plays Flak Cannon, the draw pile's one card: two statuses in the discard pile, two hits.
        var gameFight = Fight();
        Enemy(gameFight);
        var havoc = gameFight.Add<Havoc>();
        gameFight.Add<DefendIronclad>();
        gameFight.Add<FlakCannon>(PileType.Draw);
        gameFight.Add<Burn>(PileType.Discard);
        gameFight.Add<Soot>(PileType.Discard);
        var after = Only(PlayOut(gameFight, havoc));
        Assert.Null(after.Unmodelled);
        Assert.Equal(200 - 2 * 8, after.Enemies[0].Hp);
    }

    [Fact]
    public void EveryCardThatTakesFromEveryPileTakesEachOfThem()
    {
        // The simulator follows a take over PlayerCombatState.AllCards as every card of it in turn (SimEngine.TakeFromEveryPile): a pick or a roll over every
        // pile, or a potion's take of them, would need its own rule.
        var cards = ModelDb.AllCards.Select(card => card.GetType()).Where(Procs.Programs.CardEffects.TakesEveryPiles).ToList();
        Assert.Contains(typeof(FlakCannon), cards);
        Assert.All(cards, type => Assert.All(
            Procs.Programs.CardEffects.ExhaustsOfOthers(type).Concat(Procs.Programs.CardEffects.Discards(type)).Concat(Procs.Programs.CardEffects.Transforms(type)).Where(Procs.Programs.CardEffects.OfEveryPile),
            take => Assert.Equal((Procs.Programs.CardEffects.TakeWay.Each, false), (take.Way, take.Single))));
        Assert.All(ModelDb.AllPotions, potion => Assert.False(Procs.Programs.CardEffects.TakesEveryPiles(potion.GetType()), potion.GetType().Name));
    }

    [Fact]
    public void TheHermitsPickOfACurseIsACurse()
    {
        // The Hermit with two Injuries in hand: one is exhausted, a Curse, not copied (before: `?`, the card exhausted not known). Burning Sticks then copies
        // The Hermit itself as it exhausts (a Skill), in every way.
        var gameFight = BurningSticksFight();
        var card = gameFight.Add<TheHermit>();
        gameFight.Add<Injury>();
        gameFight.Add<Injury>();
        var branches = PlayOut(gameFight, card);
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
    }

    [Fact]
    public void AReplayedPickFindsWhatTheFirstPlayDrew()
    {
        // Acrobatics alone in your hand, played twice: each play draws, then you discard one of what's there, so both plays discard.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<Acrobatics>();
        Cards<DefendIronclad>(gameFight, count: 10, PileType.Draw);
        var draws = Sts2Mods.Core.Game.Sts2State.Var(card, "Cards");
        var after = Only(PlayOut(gameFight, card, plays: 2));
        Assert.Equal(2 * draws, after.You.Drawn);
        Assert.Equal(2 * draws - 2, after.You.HandCount);
    }

    [Fact]
    public void MalaiseTakesStrengthAndGivesWeakForItsX()
    {
        // Malaise.OnPlay: powerAmount = its X (one more upgraded); PowerCmd.Apply<StrengthPower>(target, -powerAmount), then
        // Apply<WeakPower>(target, powerAmount). Its first Apply's amount is a negation the reader reads (it was left unread: no Strength loss).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var after = Only(PlayOut(gameFight, gameFight.Add<Malaise>(), enemy));
        Assert.Equal(-3, after.Enemies[0].Powers[PowerId.Strength]);
        Assert.Equal(3, after.Enemies[0].Powers[PowerId.Weak]);
    }

    // ---- made cards: each make step's own count, card, owner and pile (MadeCards)

    [Fact]
    public void LargessesCardGoesToTheTeammatesHandAndItsEventIsYours()
    {
        // Largesse.OnPlay: a colorless card made for the target's player (CardFactory.GetDistinctForCombat(cardPlay.Target.Player, ...)), added
        // to their hand with you as its creator. Your hand loses the card played; theirs gains the made one; the created-card event is yours.
        var gameFight = new GameFight(teammates: 1);
        gameFight.Me.PlayerCombatState!.Energy = 3;
        Enemy(gameFight);
        var card = gameFight.Add<Largesse>();
        gameFight.Add<StrikeIronclad>();
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var mateHand = start.Teammates[0].HandCount;
        var play = SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, Who.Teammate(teammateIndex: 0));
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        var after = Only(branches);
        Assert.Equal(1, after.You.HandCount);
        Assert.Equal(mateHand + 1, after.Teammates[0].HandCount);
        Assert.Equal(1, after.PlayEvents[CardEvent.Generated]);
    }

    [Fact]
    public void MourningBlowTurnsIntoTheSadnessItLeavesInYourHand()
    {
        // MourningBlow.OnPlay sets TransformIntoAfterPlay to a Sadness it makes (on the series' last play): after the play the card itself
        // becomes it (CardModel.OnPlayWrapper: CardCmd.Transform), where the card went: back into your hand (its GetResultLocationForCardPlay,
        // decision #412). A made Sadness, not one more card: your hand holds the Strike and it.
        // The made card is the event's (its class and type), so All Is Well's `card is Sadness` hears it (AllIsWellPower.AfterCardGeneratedForCombat).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<MourningBlow>();
        gameFight.Add<StrikeIronclad>();
        // A Sadness is a Status (Sadness: base(-1, CardType.Status, ...)): Smokestack's `card.Type == CardType.Status` hears it too.
        Power<AllIsWellPower>(gameFight.Me.Creature, amount: 4);
        Power<SmokestackPower>(gameFight.Me.Creature, amount: 3);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.Equal(2, after.You.HandCount);
        Assert.Equal(1, after.PlayEvents[CardEvent.Generated]);
        Assert.Equal(4, after.You.Block);
        Assert.True(after.Fired.Has(nameof(SmokestackPower)));
    }

    [Fact]
    public void BrightenUpGivesAllIsWellsBlockOnABoundCardInANearlyFullHand()
    {
        // 2.0.1's #393 and #394 (the board as the report has it): Brighten Up, Bound under Chains of Binding 3, played from a hand of 9 with
        // Ennui, every power and relic of that board. Its two Sadness join the hand (10) before its Joys overflow, and All Is Well gains its 6 on
        // each (AllIsWellPower.AfterCardGeneratedForCombat, Unpowered: no Dexterity or Frail): 12, as the game did. A player's own play is
        // played whether it's Bound or not (Chains' ShouldPlay is asked of auto-plays).
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<BrightenUp>();
        Power<AllIsWellPower>(gameFight.Me.Creature, amount: 6);
        Power<ChainsOfBindingPower>(gameFight.Me.Creature, amount: 3);
        card.AfflictInternal(ModelDb.Affliction<MegaCrit.Sts2.Core.Models.Afflictions.Bound>().ToMutable(), amount: 3);
        Power<EnnuiPower>(gameFight.Me.Creature, amount: 2);
        gameFight.Add<Sadness>();
        for (var i = 0; i < 7; i++) gameFight.Add<StrikeIronclad>();
        Power<PlatingPower>(gameFight.Me.Creature, amount: 1);
        Power<DexterityPower>(gameFight.Me.Creature, amount: 2);
        Power<AimPower>(gameFight.Me.Creature, amount: 9);
        Power<YahPower>(gameFight.Me.Creature, amount: 2);
        Power<FrailPower>(gameFight.Me.Creature, amount: 98);
        Power<WeakPower>(gameFight.Me.Creature, amount: 98);
        Power<VulnerablePower>(gameFight.Me.Creature, amount: 98);
        Power<StrengthPower>(gameFight.Me.Creature, amount: 1);
        Power<MotifPower>(gameFight.Me.Creature, amount: 1);
        Power<ThornsPower>(gameFight.Me.Creature, amount: 2);
        Power<ChoBarbsPower>(gameFight.Me.Creature, amount: 2);
        Relic<Storyteller>(gameFight); Relic<NeowsSacrifice>(gameFight); Relic<Vambrace>(gameFight); Relic<Pendulum>(gameFight);
        Relic<WhiteStar>(gameFight); Relic<MiniatureCannon>(gameFight); Relic<TouchOfOrobas>(gameFight); Relic<Pocketwatch>(gameFight);
        Relic<Gorget>(gameFight); Relic<SparklingRouge>(gameFight); Relic<TinyMailbox>(gameFight); Relic<RedMask>(gameFight);
        Relic<RippleBasin>(gameFight); Relic<IronClub>(gameFight); Relic<MiniatureTent>(gameFight); Relic<PenNib>(gameFight);
        Relic<VenerableTeaSet>(gameFight); Relic<Strawberry>(gameFight); Relic<OddlySmoothStone>(gameFight); Relic<Whetstone>(gameFight);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(12, after.You.Block);
        Assert.Equal(10, after.You.HandCount);
    }

    [Fact]
    public void FinesseDrawingFromAnEmptyDrawPileShufflesAndWhittlingKnifeGivesAim()
    {
        // 2.0.1's #523 (the board as the report has it): Finesse's draw with your draw pile empty and 15 cards in your discard pile shuffles
        // (CardPileCmd.Draw), and Whittling Knife's AfterShuffle gives its Aim, as the game did.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        Cards<Sadness>(gameFight, count: 3, PileType.Hand);
        Cards<StrikeFool>(gameFight, count: 2, PileType.Hand);
        gameFight.Add<RainShot>();
        gameFight.Add<AscendersBane>();
        var card = gameFight.Add<Finesse>();
        Cards<StrikeIronclad>(gameFight, count: 15, PileType.Discard);
        Relic<WhittlingKnife>(gameFight);
        Relic<SongBow>(gameFight); Relic<ScrollBoxes>(gameFight); Relic<LastingCandy>(gameFight); Relic<BloodVial>(gameFight);
        Power<AimPower>(gameFight.Me.Creature, amount: 3);
        Power<ShriekPower>(enemy, amount: 75);
        Power<VulnerablePower>(enemy, amount: 3);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(1, after.PlayEvents[CardEvent.Shuffled]);
        Assert.True(after.Fired.Has(nameof(WhittlingKnife)));
    }

    [Fact]
    public void MotifDrawsOnAPlayThatGainsAMelodyAndShufflesWhenTheDrawPileIsEmpty()
    {
        // 2.0.1's #602 and #607 (the board as the reports have it): Wah Sweep, the turn's first Wah, with Motif 1 and Violent Chord 7, your draw
        // pile empty and 27 cards in your discard pile. Motif draws 1 (MotifPower.AfterCardPlayed: MelodyCmd.IsFirstPlayOfMelody, v0.115.0),
        // which shuffles (CardPileCmd.Draw), and Violent Chord hits: the game drew 1 and shuffled, which 2.0.1 couldn't read.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<WahSweep>();
        gameFight.Add<DefendFool>();
        gameFight.Add<BlossomShot>();
        Cards<StrikeFool>(gameFight, count: 27, PileType.Discard);
        Power<MotifPower>(gameFight.Me.Creature, amount: 1);
        Power<ViolentChordPower>(gameFight.Me.Creature, amount: 7);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(1, after.Fired.DataOf(nameof(MotifPower)));
        Assert.Equal(1, after.PlayEvents[CardEvent.Shuffled]);
        Assert.True(after.Fired.Has(nameof(ViolentChordPower)));
        Assert.Equal(200 - 8 - 7, after.Enemies[0].Hp);
    }

    [Theory]
    [InlineData(typeof(KiWhip), 1, false)]
    [InlineData(typeof(KiHop), 1, false)]
    [InlineData(typeof(KiRest), 1, false)]
    [InlineData(typeof(KiChant), 1, false)]
    [InlineData(typeof(ChoReady), 1, false)]
    [InlineData(typeof(ChoLimbs), 1, false)]
    [InlineData(typeof(ChoFirm), 1, false)]
    [InlineData(typeof(ChoBarbs), 1, true)]
    [InlineData(typeof(ChoKi), 2, false)]
    [InlineData(typeof(WahTouch), 1, false)]
    [InlineData(typeof(WahSweep), 1, false)]
    public void MotifDrawsOnEachMelodyCardThatGainsItsMelody(Type cardClass, int draws, bool upgraded)
    {
        // 2.0.1's #603 to #606, #609 to #611, #613, #614, #620 and #621 (each a Fool's melody card, the first of its melody this turn, under Motif 1): the
        // game drew 1 for each melody the card gains (MotifPower.AfterCardPlayed, MelodyCmd.IsFirstPlayOfMelody: Cho Ki's Cho and Ki, 2), which 2.0.1
        // couldn't read and called unexplained.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = (CardModel)typeof(GameFight).GetMethod(nameof(GameFight.Add))!.MakeGenericMethod(cardClass).Invoke(gameFight, [PileType.Hand, upgraded])!;
        Cards<StrikeFool>(gameFight, count: 3, PileType.Hand);
        Cards<DefendFool>(gameFight, count: 10, PileType.Draw);
        Power<MotifPower>(gameFight.Me.Creature, amount: 1);
        var target = card.TargetType == TargetType.AnyEnemy ? enemy : null;
        foreach (var branch in PlayOut(gameFight, card, target))
        {
            Assert.Equal(draws, branch.Fired.DataOf(nameof(MotifPower)));
            Assert.Equal(0, branch.PlayEvents[CardEvent.Shuffled]);
        }
    }

    [Fact]
    public void MotifDrawsOnKiRestFromAnEmptyDrawPileByShufflingYourDiscardPile()
    {
        // 2.0.1's #622: Ki Rest under Motif 1 with your draw pile empty; the game drew 1, shuffling your discard pile in.
        var gameFight = Fight();
        Enemy(gameFight);
        var card = gameFight.Add<KiRest>();
        Cards<StrikeFool>(gameFight, count: 3, PileType.Hand);
        Cards<DefendFool>(gameFight, count: 6, PileType.Discard);
        Power<MotifPower>(gameFight.Me.Creature, amount: 1);
        foreach (var branch in PlayOut(gameFight, card))
        {
            Assert.Equal(1, branch.Fired.DataOf(nameof(MotifPower)));
            Assert.Equal(1, branch.PlayEvents[CardEvent.Shuffled]);
        }
    }

    [Fact]
    public void AngersCopyIsInYourDiscardPileWithAngerAfterItsPlay()
    {
        // Decision #814: Anger.OnPlay makes a copy of itself into your discard pile (CardPileCmd.AddGeneratedCardToCombat of CreateClone), then it goes
        // there itself: two cards in a discard pile that was empty, so a shuffle later finds both.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<Anger>();
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Draw);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.Equal(2, after.You.Draw!.DiscardCount);
        Assert.Null(after.Unmodelled);
    }

    /// <summary>The card a play makes into a pile outside your hand, as the play the adapter builds carries it (CardEventAction.PileCard).</summary>
    private static CardEventAction MadeIntoPile(GameFight gameFight, CardModel card, Creature target)
    {
        SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, ids[target]);
        return Assert.Single(play.Body.OfType<CardEventAction>(), action => action.IntoPile != null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdaptiveStrikesFreeCopyIsKnownInYourDiscardPileUnlessItsProfileCarriesACost(bool stampede)
    {
        // Decision #814: AdaptiveStrike.OnPlay makes CreateClone() (its keywords, upgrade and enchantment), sets the copy's cost to 0 (EnergyCost.SetThisCombat)
        // and adds it to your discard pile (both branches). The board reads its clone as it is, costing 2: where nothing reads a pile card's cost, that's
        // the copy, known there; where something does (Stampede picks your Attacks, so a drawn card's play is built with its cost), the clone read costs 2
        // where the copy costs 0, so it goes there as a card not read (unknown once drawn), never the clone at the wrong cost.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<AdaptiveStrike>();
        Cards<StrikeIronclad>(gameFight, count: 3, PileType.Draw);
        if (stampede) Power<StampedePower>(gameFight.Me.Creature, amount: 1);
        var made = MadeIntoPile(gameFight, card, enemy);
        Assert.Equal(SimMadeInto.Discard, made.IntoPile);
        Assert.Equal(stampede, made.PileCard == null);
        var after = Only(PlayOut(gameFight, card, enemy));
        Assert.Equal(2, after.You.Draw!.DiscardCount);
        Assert.Null(after.Unmodelled);
    }

    [Fact]
    public void AngersCopyIsKnownInYourDiscardPileEvenWhereItsProfileCarriesACost()
    {
        // Anger's copy keeps Anger's cost (no change to it in Anger.OnPlay), so with Stampede reading your Attacks' costs it's still the clone the board read.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var card = gameFight.Add<Anger>();
        Power<StampedePower>(gameFight.Me.Creature, amount: 1);
        Assert.NotNull(MadeIntoPile(gameFight, card, enemy).PileCard);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ASovereignBladeHitThatLeavesTheEelAboveItsShriekDoesntSetItOff(int teammates)
    {
        // 2.0.1's #520 (the board as the report has it, the blades forged to the 18 the game hit with): 18 through Vulnerable is 27, leaving the
        // Terror Eel at 168, above its Shriek of 154 (ShriekPower.AfterDamageReceived: CurrentHp <= Amount), so it isn't set off, alone or with a
        // teammate (the board's Shriek is already scaled for the players: PowerCmd.Apply scales it as it's applied).
        var gameFight = new GameFight(teammates: teammates);
        gameFight.Me.PlayerCombatState!.Energy = 2;
        var eel = gameFight.Combat.CreateCreature(ModelDb.Monster<TerrorEel>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(eel);
        eel.SetMaxHpInternal(308);
        eel.SetCurrentHpInternal(195);
        Power<ShriekPower>(eel, amount: 154);
        Power<WeakPower>(eel, amount: 2);
        Power<VulnerablePower>(eel, amount: 2);
        Power<VigorPower>(eel, amount: 6);
        Power<OrbitPower>(gameFight.Me.Creature, amount: 1);
        Relic<DivineRight>(gameFight); Relic<CursedPearl>(gameFight); Relic<Planisphere>(gameFight); Relic<HandDrill>(gameFight);
        Relic<FestivePopper>(gameFight); Relic<BookOfFiveRings>(gameFight);
        var card = gameFight.Add<SovereignBlade>();
        var other = gameFight.Add<SovereignBlade>();
        card.DynamicVars.Damage.BaseValue = 18;
        other.DynamicVars.Damage.BaseValue = 18;
        var branches = PlayOut(gameFight, card, eel);
        var after = Only(branches);
        Assert.Equal(168, Assert.Single(after.Enemies).Hp);
        Assert.False(after.Fired.Has(nameof(ShriekPower)));
    }

    [Fact]
    public void CelestialMightWinningTheFightOnTheObscuraKeepsItsVigor()
    {
        // 2.0.1's #547 (the board as the report has it): Celestial Might+ (4 hits of 6, Strength 1, Vigor 2) at The Obscura on 13 HP beside its Parafright
        // (Illusion, Minion). Its second hit kills The Obscura, the Parafright dies with it, and the fight ends there: Hook.AfterAttack reaches no one once
        // the fight is ending (IterateCombatHookListeners), so VigorPower.AfterAttack never takes its 2 back. No Vigor tab, Vigor kept, as the game did
        // (on 2.0.1's code too). The game's own outcome (The Obscura dead to one hit of 9) can't come from this board.
        var gameFight = Fight();
        gameFight.Me.Creature.SetMaxHpInternal(75);
        gameFight.Me.Creature.SetCurrentHpInternal(43);
        gameFight.Me.PlayerCombatState!.Energy = 2;
        Power<StrengthPower>(gameFight.Me.Creature, amount: 1);
        Power<DexterityPower>(gameFight.Me.Creature, amount: 1);
        Power<VigorPower>(gameFight.Me.Creature, amount: 2);
        var parafright = gameFight.Combat.CreateCreature(ModelDb.Monster<Parafright>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(parafright);
        Power<IllusionPower>(parafright, amount: 1);
        Power<MinionPower>(parafright, amount: 1);
        var obscura = gameFight.Combat.CreateCreature(ModelDb.Monster<TheObscura>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(obscura);
        obscura.SetCurrentHpInternal(13);
        Power<WeakPower>(obscura, amount: 3);
        var card = gameFight.Add<CelestialMight>();
        card.UpgradeInternal();
        var after = Only(PlayOut(gameFight, card, obscura));
        Assert.Equal(2, after.You.Powers[PowerId.Vigor]);
        Assert.False(after.Fired.Has(nameof(VigorPower)));
        Assert.All(after.Enemies, enemy => Assert.False(enemy.Alive));
    }

    [Fact]
    public void TimbersHitOnEveryoneIsPartOfTheSameAttack()
    {
        // Issue #232's board: Timber+ (27, then 35 to every enemy once it killed) with Vigor 8 at a Snapping Jaxfruit on 34 HP beside a Flyconid on 51. Both
        // damages are given to one AttackContext, whose disposal alone tells AfterAttack, so Vigor adds its 8 to both and goes once, after them: 43 to
        // the Flyconid, as the game did.
        var gameFight = Fight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        Power<VigorPower>(gameFight.Me.Creature, amount: 8);
        var jaxfruit = gameFight.Combat.CreateCreature(ModelDb.Monster<SnappingJaxfruit>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(jaxfruit);
        jaxfruit.SetCurrentHpInternal(34);
        var flyconid = gameFight.Combat.CreateCreature(ModelDb.Monster<Flyconid>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(flyconid);
        flyconid.SetMaxHpInternal(51);
        flyconid.SetCurrentHpInternal(51);
        var card = gameFight.Add<Timber>();
        card.UpgradeInternal();
        var after = Only(PlayOut(gameFight, card, jaxfruit));
        Assert.Equal(8, Assert.Single(after.Enemies, enemy => enemy.Alive).Hp);
        Assert.False(after.You.Powers.Has(PowerId.Vigor));
        Assert.True(after.Fired.Has(nameof(VigorPower)));
    }

    [Fact]
    public void AStrikeThatWinsTheFightByItsPrimaryLeavesKusarigamaNoTarget()
    {
        // Issue #75's board: a Strike, the turn's third Attack, kills Living Fog (2 HP) and its Gas Bomb (Minion) goes with it. The fight is ending as
        // Kusarigama's AfterCardPlayed would roll a target, so it reaches no one: no hit, and no Kusarigama tab.
        var gameFight = Fight();
        gameFight.Me.PlayerCombatState!.Energy = 2;
        AccessTools.PropertySetter(typeof(Kusarigama), "AttacksPlayedThisTurn").Invoke(Relic<Kusarigama>(gameFight), new object[] { 2 });
        var bomb = gameFight.Combat.CreateCreature(ModelDb.Monster<GasBomb>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(bomb);
        bomb.SetCurrentHpInternal(8);
        Power<MinionPower>(bomb, amount: 1);
        var fog = gameFight.Combat.CreateCreature(ModelDb.Monster<LivingFog>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(fog);
        fog.SetCurrentHpInternal(2);
        var after = Only(PlayOut(gameFight, gameFight.Add<StrikeRegent>(), fog));
        Assert.All(after.Enemies, enemy => Assert.False(enemy.Alive));
        Assert.False(after.Fired.Has(nameof(Kusarigama)));
        // At the bomb instead, the Fog stays and Kusarigama's 6 lands on it (its only target).
        bomb.SetCurrentHpInternal(3);
        fog.SetCurrentHpInternal(20);
        after = Only(PlayOut(gameFight, gameFight.Add<StrikeRegent>(), bomb));
        Assert.True(after.Fired.Has(nameof(Kusarigama)));
        Assert.Equal(14, Assert.Single(after.Enemies, enemy => enemy.Alive).Hp);
    }

    [Fact]
    public void ShivsAHelperMakesForEachTeammateJoinTheirHands()
    {
        // BladeSymphony.OnPlay: Shiv.CreateInHand(teammate.Player, ...) for each player of your side: each player's Shivs go to their own
        // hand, made by them (CreateInHand's creator ?? owner: their created-card hooks).
        var gameFight = new GameFight(teammates: 1);
        gameFight.Me.PlayerCombatState!.Energy = 3;
        Enemy(gameFight);
        var card = gameFight.Add<BladeSymphony>();
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out _);
        var mateHand = start.Teammates[0].HandCount;
        var shivs = Sts2Mods.Core.Game.Sts2State.Var(card, "Cards");
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(shivs, after.You.HandCount);
        Assert.Equal(mateHand + shivs, after.Teammates[0].HandCount);
    }

    /// <summary>Your Osty (PlayerCmd.AddPet's steps: a pet of yours on your side, with Die For You), at <paramref name="hp"/> of <paramref name="maxHp"/>.</summary>
    private static Creature Osty(GameFight gameFight, int hp, int maxHp)
    {
        var osty = gameFight.Combat.CreateCreature(ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Osty>().ToMutable(), CombatSide.Player, slot: null);
        gameFight.Me.PlayerCombatState!.AddPetInternal(osty);
        gameFight.Combat.AddCreature(osty);
        osty.SetMaxHpInternal(maxHp);
        osty.SetCurrentHpInternal(hp);
        Power<DieForYouPower>(osty, amount: 1);
        return osty;
    }

    [Fact]
    public void BodyguardsSummonRaisesOstysMaxHpAndHeals()
    {
        // Reports 20261125-014429-7e641d and 20261125-025845-b055ab: Bodyguard.OnPlay is OstyCmd.Summon(Summon), which the play's simulation
        // left out (Osty took the enemy's hit at the HP he had before it). Osty alive: CreatureCmd.GainMaxHp, its heal.
        var gameFight = Fight();
        Osty(gameFight, hp: 2, maxHp: 2);
        Enemy(gameFight);
        var card = gameFight.Add<Bodyguard>();
        var summon = Sts2Mods.Core.Game.Sts2State.Var(card, "Summon");
        Assert.True(summon > 0);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(2 + summon, after.You.OstyHp);
        Assert.Equal(2 + summon, after.You.OstyMaxHp);
    }

    [Fact]
    public void SacrificeGainsOstysMaxHpKeptBeforeItKillsHim()
    {
        // Sacrifice.OnPlay works its block out into a local (Osty's max HP × 3 while he lives) before CreatureCmd.Kill of Osty and gains it after
        // (decision #663): the amount kept at the play's start, the gain adding it. Osty 5 of 12: he dies, you gain 36.
        var gameFight = Fight();
        Osty(gameFight, hp: 5, maxHp: 12);
        Enemy(gameFight);
        var card = gameFight.Add<Sacrifice>();
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(0, after.You.OstyHp);
        Assert.Equal(36 * Sts2Mods.Core.Game.Sts2State.Var(card, "CalculationExtra", fallback: 1) + Sts2Mods.Core.Game.Sts2State.Var(card, "CalculationBase"), after.You.Block);
    }

    [Fact]
    public void SpurSummonsThenHealsOsty()
    {
        // Spur.OnPlay: OstyCmd.Summon(Summon), then CreatureCmd.Heal(base.Owner.Osty, Heal): up to his max HP.
        var gameFight = Fight();
        Osty(gameFight, hp: 1, maxHp: 10);
        Enemy(gameFight);
        var card = gameFight.Add<Spur>();
        var summon = Sts2Mods.Core.Game.Sts2State.Var(card, "Summon");
        var heal = Sts2Mods.Core.Game.Sts2State.Var(card, "Heal");
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(Math.Min(10 + summon, 1 + summon + heal), after.You.OstyHp);
    }

    [Fact]
    public void BackflipsDrawsSetOffSpeedsterOnEveryEnemy()
    {
        // 2.0.1's #573 (the board as the report has it): Backflip draws 2 with Speedster 3 on you, and SpeedsterPower.AfterCardDrawn hits
        // every enemy for 3 on each draw (not the turn's hand draw, on your side's turn): 12 in all on two enemies.
        var gameFight = Fight();
        gameFight.Me.PlayerCombatState!.Energy = 2;
        var shield = Enemy(gameFight, hp: 62);
        var turret = Enemy(gameFight, hp: 51);
        Power<RampartPower>(shield, amount: 25);
        Power<VulnerablePower>(turret, amount: 2);
        Power<SpeedsterPower>(gameFight.Me.Creature, amount: 3);
        Relic<RingOfTheSnake>(gameFight); Relic<Pomander>(gameFight); Relic<Akabeko>(gameFight); Relic<PetrifiedToad>(gameFight); Relic<Chandelier>(gameFight); Relic<SwordOfStone>(gameFight); Relic<LuckyFysh>(gameFight); Relic<PaelsHorn>(gameFight); Relic<FakeHappyFlower>(gameFight); Relic<FakeVenerableTeaSet>(gameFight); Relic<LastingCandy>(gameFight); Relic<EternalFeather>(gameFight); Relic<ArtOfWar>(gameFight); Relic<GamePiece>(gameFight); Relic<Vambrace>(gameFight); Relic<ChoicesParadox>(gameFight); Relic<GhostSeed>(gameFight);
        var card = gameFight.Add<Backflip>();
        gameFight.Add<DefendSilent>();
        gameFight.Add<Prepared>();
        Cards<StrikeSilent>(gameFight, count: 26, PileType.Draw);
        var after = Only(PlayOut(gameFight, card));
        Assert.Equal(2, after.Fired[nameof(SpeedsterPower)]);
        Assert.Equal(62 - 6, after.Enemies[0].Hp);
    }
}
