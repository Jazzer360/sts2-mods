using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A flash on a condition the reader can't translate is an unknown flash (FlashStep.Unknown), which only the play check treats as not known:
/// the rest of the hook's body still reads. No game class has one since Chemical X's X-cost test was read (decision #489), so a relic of the tests' own
/// holds it: `if (cardPlay.Card.Owner == Owner &amp;&amp; cardPlay.Card.Rarity == CardRarity.Rare) Flash();`, a test of the card's rarity the reader has no
/// fact for.
/// </summary>
public class UnknownFlashTests
{
    [Fact]
    public void AFlashOnATestNotReadIsUnknownAndTheBodyStillReads()
    {
        var reading = HookReader.Read(typeof(MegaCrit.TestRelics.RareGlint), RuntimeCode.Read);
        Assert.Contains(reading.Hooks, hook => hook.Hook == "BeforeCardPlayed" && hook.Translated);
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.BeforeCardPlayed);
        var flash = Assert.IsType<FlashStep>(Assert.Single(program.Steps));
        Assert.Contains("Rarity", flash.Unknown, StringComparison.Ordinal);
        Assert.Null(flash.When);
    }

    [Fact]
    public void ChemicalXsFlashIsReadOnTheCardsXCost()
    {
        // Chemical X's BeforeCardPlayed (decision #489): `if (cardPlay.Card.Owner != base.Owner) return; if (!CostsX && !HasStarCostX) return; Flash();`.
        var reading = HookReader.Read(typeof(ChemicalX), RuntimeCode.Read);
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.BeforeCardPlayed);
        var flash = Assert.IsType<FlashStep>(Assert.Single(program.Steps));
        Assert.Null(flash.Unknown);
        var facts = new ModelSpec(reading.Spec.Name, reading.Spec.Kind, new[] { program }).Values().OfType<HookFactValue>().Select(fact => fact.Fact).ToHashSet();
        Assert.Contains(HookFact.CardCostsX, facts);
        Assert.Contains(HookFact.CardStarCostX, facts);
        Assert.Contains(HookFact.PlayIsOwners, facts);
    }
}
