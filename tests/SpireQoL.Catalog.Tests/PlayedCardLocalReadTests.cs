using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The card played is read through a local the code keeps it in (decision #754): ChainsOfBindingPower.BeforeCardPlayed's
/// <c>CardModel card = cardPlay.Card</c>, then its tests of that card (IsDupe, its owner's creature, its affliction), read as the card played's, as
/// <c>cardPlay.Card</c> itself is. Its other hook (AfterCardDrawn's Bound on the drawn card) is still a gap, so nothing runs from it yet.
/// </summary>
public class PlayedCardLocalReadTests
{
    [Fact]
    public void ChainsOfBindingsBeforeCardPlayedReadsItsTestsOfTheCardPlayed()
    {
        var path = BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var reading = code.HookReading(code.Assembly.GetType("MegaCrit.Sts2.Core.Models.Powers.ChainsOfBindingPower", throwOnError: true)!);
        Assert.True(Assert.Single(reading.Hooks, hook => hook.Hook == nameof(HookName.BeforeCardPlayed)).Read);
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.BeforeCardPlayed);
        var store = Assert.IsType<StoreFieldStep>(Assert.Single(program.Steps));
        Assert.EndsWith("boundCardPlayed", store.Field, StringComparison.Ordinal);
        var facts = new ModelSpec("BeforeCardPlayed alone", ModelKind.Power, new[] { program }).Values().OfType<HookFactValue>().ToList();
        Assert.Contains(facts, fact => fact.Fact == HookFact.CardDupe);
        Assert.Contains(facts, fact => fact.Fact == HookFact.PlayIsOwners);
        Assert.Contains(facts, fact => fact.Fact == HookFact.CardAffliction && fact.Of == nameof(SimAffliction.Bound));
        // The rest of the class: still stopped at its drawn card's Bound.
        Assert.Contains(reading.Gaps, gap => gap.StartsWith("AfterCardDrawn", StringComparison.Ordinal));
    }
}
