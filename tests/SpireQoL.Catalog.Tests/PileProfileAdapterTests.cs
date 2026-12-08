using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's play from a pile (SimAdapter.FromPile: CardCmd.AutoPlay of a card in your draw, discard or exhaust pile) is from no hand: it takes no card
/// out of your hand, whatever pile the card the profile was read from was in (a profile is shared by every card of its key, and one read from your
/// hand is the one a card of yours played into a pile plays from there). Read from the game's own objects (GameFight).
/// </summary>
[Collection(GameFightCollection.Name)]
public class PileProfileAdapterTests
{
    /// <summary>
    /// Havoc plays an Ethereal Defy off your draw pile, exhausting it, while another Defy waits in your hand: that one still exhausts as your turn
    /// ends (it never left your hand), so Feel No Pain gives its block twice. The pile's play counted as an Ethereal card leaving your hand.
    /// </summary>
    [Fact]
    public void HavocsPlayOfAnEtherealCardLeavesTheOneInYourHandFading()
    {
        var fight = new GameFight();
        var havoc = fight.Add<Havoc>();
        fight.Add<Defy>();
        fight.Add<Defy>(PileType.Draw);
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        ModelDb.Power<FeelNoPainPower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 3);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(havoc, fight.Me, fight.Combat, ids, targetId: Who.None);
        var outcome = SimEngine.Run(start, play);
        Assert.Empty(outcome.UnmodelledReasons);
        // Defy's 6 from the pile, Feel No Pain's 3 as Havoc exhausts it, and 3 more as the Defy in your hand exhausts at your turn's end.
        Assert.All(outcome.Branches, branch => Assert.Equal(12, branch.BlockAtEnemyTurn));
    }

    /// <summary>
    /// A card in your hand with Havoc beside it: its profile as it lands in a pile once played (BoardIds.PlayedProfiles) plays from there as no hand
    /// card, whatever it did in your hand (no hand card, no hand delta, no Ethereal leaving, nothing it does in hand as your turn ends).
    /// </summary>
    [Fact]
    public void AHandCardsPlayFromAPileIsFromNoHand()
    {
        var fight = new GameFight();
        fight.Add<Havoc>();
        var defy = fight.Add<Defy>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var board = Assert.IsType<SimAdapter.BoardIds>(ids);
        var fromPile = board.PlayedProfiles[defy].FromPile;
        Assert.NotNull(fromPile);
        Assert.NotEmpty(fromPile!.Plays);
        Assert.All(fromPile.Plays, play =>
        {
            Assert.Equal(0, play.HandCard);
            Assert.Equal(0, play.HandDelta);
            Assert.Equal(0, play.FadingDelta);
            Assert.Null(play.KeywordFadingLeaves);
            Assert.Null(play.TurnEndLeaving);
            Assert.Equal(0, play.Card!.Card.HandId);
        });
    }

    /// <summary>
    /// Mirage's block is the Poison on the living enemies as its gain runs (decision #661: SimBlockBase.EnemiesPower, read from its multiplier's code),
    /// not a number read at the board: on a board of 3 and 5 Poison it gains 8.
    /// </summary>
    [Fact]
    public void MiragesBlockIsReadAsThePoisonOnTheLivingEnemies()
    {
        var fight = new GameFight();
        var mirage = fight.Add<Mirage>();
        foreach (var poison in new[] { 3, 5 })
        {
            var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
            fight.Combat.AddCreature(enemy);
            ModelDb.Power<PoisonPower>().ToMutable().ApplyInternal(enemy, amount: poison);
        }
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(mirage, fight.Me, fight.Combat, ids, targetId: Who.None);
        var gain = Assert.Single(play.Body.OfType<GainBlockAction>());
        Assert.Equal(SimBlockBase.EnemiesPower, gain.BaseFrom);
        Assert.Equal(PowerId.Poison, gain.SummedPower);
        Assert.Equal(1, gain.PerBlock);
        var outcome = SimEngine.Run(start, play);
        Assert.All(outcome.Branches, branch => Assert.Equal(8, branch.You.Block));
    }

    /// <summary>
    /// Body Slam's damage is your block as it hits (decision #662: SimMultiplier on SimCounted.OwnerBlock, read from its multiplier's code), its
    /// CalculationBase and CalculationExtra read from the card: with 7 block it deals 7; Bully's is its target's Vulnerable (SimCounted.TargetPower).
    /// </summary>
    [Fact]
    public void BodySlamsAndBullysDamageAreAskedAsTheyHit()
    {
        var fight = new GameFight();
        var bodySlam = fight.Add<BodySlam>();
        var bully = fight.Add<Bully>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        fight.Me.Creature.GainBlockInternal(7);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var slam = Assert.Single(SimAdapter.Play(bodySlam, fight.Me, fight.Combat, ids, targetId: ids[enemy]).Body.OfType<AttackAction>());
        Assert.Equal(SimCounted.OwnerBlock, slam.Damage.Multiplied!.Count.Counted);
        Assert.Equal(1, slam.Damage.Multiplied.Per);
        Assert.Equal(0, slam.Damage.Base);
        var outcome = SimEngine.Run(start, SimAdapter.Play(bodySlam, fight.Me, fight.Combat, ids, targetId: ids[enemy]));
        Assert.All(outcome.Branches, branch => Assert.Equal(enemy.CurrentHp - 7, branch.Enemy(ids[enemy])!.Hp));
        var bullied = Assert.Single(SimAdapter.Play(bully, fight.Me, fight.Combat, ids, targetId: ids[enemy]).Body.OfType<AttackAction>());
        Assert.Equal(SimCounted.TargetPower, bullied.Damage.Multiplied!.Count.Counted);
        Assert.Equal(PowerId.Vulnerable, bullied.Damage.Multiplied.Count.Power);
    }

    /// <summary>
    /// What each one of a calculated damage's count adds is its ExtraDamage (CalculatedDamageVar.GetExtraVar), not a CalculationExtra the card doesn't
    /// have (decision #664): Bully on a target with 2 Vulnerable deals (4 + 2 × 2) × 1.5 = 12, where 1 per Vulnerable gave 9.
    /// </summary>
    [Fact]
    public void BullysDamageAddsItsExtraDamagePerVulnerable()
    {
        var fight = new GameFight();
        var bully = fight.Add<Bully>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        ModelDb.Power<VulnerablePower>().ToMutable().ApplyInternal(enemy, amount: 2);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(bully, fight.Me, fight.Combat, ids, targetId: ids[enemy]);
        Assert.Equal(2, Assert.Single(play.Body.OfType<AttackAction>()).Damage.Multiplied!.Per);
        var outcome = SimEngine.Run(start, play);
        Assert.All(outcome.Branches, branch => Assert.Equal(enemy.CurrentHp - 12, branch.Enemy(ids[enemy])!.Hp));
    }

    /// <summary>
    /// Precise Cut's damage is 13 less 2 per card in your hand as it hits (decision #666: the multiplier's negated hand count, read on the way where
    /// the card isn't in your hand, as it plays from the play pile): with 4 other cards in hand it deals 5.
    /// </summary>
    [Fact]
    public void PreciseCutCountsYourHandAsItHits()
    {
        var fight = new GameFight();
        var preciseCut = fight.Add<PreciseCut>();
        for (var i = 0; i < 4; i++) fight.Add<StrikeIronclad>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(preciseCut, fight.Me, fight.Combat, ids, targetId: ids[enemy]);
        var attack = Assert.Single(play.Body.OfType<AttackAction>());
        Assert.Equal(SimCounted.HandCards, attack.Damage.Multiplied!.Count.Counted);
        Assert.Equal(-2, attack.Damage.Multiplied.Per);
        var outcome = SimEngine.Run(start, play);
        Assert.All(outcome.Branches, branch => Assert.Equal(enemy.CurrentHp - 5, branch.Enemy(ids[enemy])!.Hp));
    }

    /// <summary>
    /// Unleash's and Protector's damage is Osty's attack of CalculationBase + ExtraDamage × his HP (Unleash) or max HP (Protector) while he's there and
    /// alive, asked as it hits (decision #664: read from the multiplier past CalculatedDamageVar.FromOsty()): with Osty at 5 of 12, Unleash deals
    /// 6 + 5 = 11 and Protector 10 + 12 = 22.
    /// </summary>
    [Fact]
    public void UnleashAndProtectorCountOstyAsTheyHit()
    {
        var fight = new GameFight();
        var unleash = fight.Add<Unleash>();
        var protector = fight.Add<Protector>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        fight.AddOsty(hp: 5, maxHp: 12);
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        foreach (var (card, counted, calculationBase, dealt) in new (CardModel, SimCounted, int, int)[] { (unleash, SimCounted.OstyHp, 6, 11), (protector, SimCounted.OstyMaxHp, 10, 22) })
        {
            var play = SimAdapter.Play(card, fight.Me, fight.Combat, ids, targetId: ids[enemy]);
            // Inside its Osty check (Osty.CheckMissingWithAnim).
            var attack = Assert.Single(play.Body.OfType<WhenAction>().SelectMany(when => when.Then).OfType<AttackAction>());
            Assert.True(attack.ByOsty);
            Assert.Equal(counted, attack.Damage.Multiplied!.Count.Counted);
            Assert.Equal(1, attack.Damage.Multiplied.Per);
            Assert.Equal(calculationBase, attack.Damage.Base);
            var outcome = SimEngine.Run(start, play);
            Assert.Empty(outcome.UnmodelledReasons);
            Assert.All(outcome.Branches, branch => Assert.Equal(enemy.CurrentHp - dealt, branch.Enemy(ids[enemy])!.Hp));
        }
    }

    /// <summary>
    /// Rend's damage is 10 + 5 per power on its target that's a debuff at its amount and isn't temporary, asked as it hits (decision #668: its
    /// multiplier's Powers.Count(ShouldCountPower), a cached method group, read from its code): with Weak, a Strength loss and Piercing Wail (an
    /// ITemporaryPower) on its target it counts 2, the game's own Calculate as much: 20.
    /// </summary>
    [Fact]
    public void RendCountsItsTargetsLastingDebuffsAsItHits()
    {
        var fight = new GameFight();
        using var inProgress = fight.InProgress();
        var rend = fight.Add<Rend>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        ModelDb.Power<WeakPower>().ToMutable().ApplyInternal(enemy, amount: 1);
        ModelDb.Power<StrengthPower>().ToMutable().ApplyInternal(enemy, amount: -2);
        ModelDb.Power<PiercingWailPower>().ToMutable().ApplyInternal(enemy, amount: 2);
        Assert.Equal(20, ((MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar)rend.DynamicVars["CalculatedDamage"]).Calculate(enemy));
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(rend, fight.Me, fight.Combat, ids, targetId: ids[enemy]);
        var attack = Assert.Single(play.Body.OfType<AttackAction>());
        Assert.Equal(SimCounted.TargetDebuffs, attack.Damage.Multiplied!.Count.Counted);
        Assert.Equal(5, attack.Damage.Multiplied.Per);
        Assert.Equal(10, attack.Damage.Base);
        var outcome = SimEngine.Run(start, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(outcome.Branches, branch => Assert.Equal(enemy.CurrentHp - 20, branch.Enemy(ids[enemy])!.Hp));
    }
}
