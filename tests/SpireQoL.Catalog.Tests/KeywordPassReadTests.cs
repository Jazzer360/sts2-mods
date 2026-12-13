using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's keyword pass read from its code (decision #481): HexPower.TryModifyKeywordsInCombat, `return keywords.Add(CardKeyword.Ethereal)` on its owner's
/// Hexed cards and false otherwise, read as the keyword each way adds (SimKeyword), so Hex reads whole; the adapter holds a Hexed card of yours Ethereal
/// only through it by its facts (SimPlayer.KeywordFading), for the simulation to ask the pass again as your turn ends.
/// </summary>
[Collection(GameFightCollection.Name)]
public class KeywordPassReadTests
{
    [Fact]
    public void HexReadsWhole()
    {
        GameModels.EnsureLoaded();
        var reading = HookReader.Read(typeof(HexPower), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var pass = reading.Spec.Hooks.Single(program => program.Hook == HookName.TryModifyKeywordsInCombat);
        Assert.NotNull(pass.Returns);
    }

    [Fact]
    public void PhantomBladesPassReadsItsTagTest()
    {
        // Its pass reads whole (decision #491): its test of the costed card's Shiv tag (SimReaders.CostedFacts reads a card's tags), Retain added.
        GameModels.EnsureLoaded();
        var reading = HookReader.Read(typeof(PhantomBladesPower), RuntimeCode.Read);
        Assert.DoesNotContain(reading.Gaps, gap => gap.Contains("TryModifyKeywordsInCombat", StringComparison.Ordinal));
        var pass = reading.Spec.Hooks.Single(program => program.Hook == HookName.TryModifyKeywordsInCombat);
        var tag = Assert.Single(new ModelSpec(reading.Spec.Name, reading.Spec.Kind, new[] { pass }).Values().OfType<HookFactValue>(), fact => fact.Fact == HookFact.CardTag);
        Assert.Equal(nameof(SimCardTag.Shiv), tag.Of);
    }

    [Fact]
    public void AHexedCardOfYoursIsHeldByItsFacts()
    {
        // Hex on you from an enemy, a Strike Hexed in your hand: Ethereal only through Hex's pass, held by its facts; its pass on the board gives Ethereal.
        var fight = new GameFight();
        var strike = fight.Add<StrikeIronclad>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        var hex = (HexPower)ModelDb.Power<HexPower>().ToMutable();
        hex.ApplyInternal(fight.Me.Creature, amount: 2);
        hex.Applier = enemy;
        strike.AfflictInternal(ModelDb.Affliction<MegaCrit.Sts2.Core.Models.Afflictions.Hexed>().ToMutable(), amount: 2);
        Assert.True(SimAdapter.EtherealOnlyFromKeywordPasses(strike, fight.Combat));
        var start = SimAdapter.Build(fight.Me, fight.Combat, out _);
        var held = Assert.Single(start.You.KeywordFading);
        Assert.Equal(SimAffliction.Hexed, held.Affliction);
        Assert.Equal(1, start.You.Fading);
        Assert.True(SimEngine.KeywordAdded(start, Who.You, held, SimKeyword.Ethereal));
    }

    [Fact]
    public void AHexedCardPlayedCarriesThatItsEtherealIsHexs()
    {
        // Decision #819: the card played says its Ethereal is Hex's alone (SimCard.EtherealByPasses), so a copy a hook makes of it (Juggling's, Burning
        // Sticks') joins your hand Ethereal only while Hex stays; made Ethereal of its own too (CardCmd.ApplyKeyword, as Music Box makes its copy), it isn't.
        var fight = new GameFight();
        var strike = fight.Add<StrikeIronclad>();
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        var hex = (HexPower)ModelDb.Power<HexPower>().ToMutable();
        hex.ApplyInternal(fight.Me.Creature, amount: 2);
        hex.Applier = enemy;
        strike.AfflictInternal(ModelDb.Affliction<MegaCrit.Sts2.Core.Models.Afflictions.Hexed>().ToMutable(), amount: 2);
        SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var hexed = SimAdapter.Play(strike, fight.Me, fight.Combat, ids, ids[enemy]).Card!.Card;
        Assert.True(hexed.Ethereal);
        Assert.True(hexed.EtherealByPasses);
        MegaCrit.Sts2.Core.Commands.CardCmd.ApplyKeyword(strike, MegaCrit.Sts2.Core.Entities.Cards.CardKeyword.Ethereal);
        var own = SimAdapter.Play(strike, fight.Me, fight.Combat, ids, ids[enemy]).Card!.Card;
        Assert.True(own.Ethereal);
        Assert.False(own.EtherealByPasses);
    }
}
