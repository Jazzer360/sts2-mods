using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's own energy (decision #117): the reading of every PlayerCmd.GainEnergy in a card's code, and the scan that every card in
/// the installed game that gains energy is read plainly, read from its class's code (decision #529), has a rule (CardEnergy.Rules) or a reviewed reason, so the simulator never
/// misses energy a card gives back (the Pael's Tears tab and the energy check after each play depend on it).
/// </summary>
public class CardEnergyTests
{
    private static IEnumerable<Type> CardTypes()
    {
        // The game's cards (ModelDb.AllCards), not its test mocks.
        GameModels.EnsureLoaded();
        return ModelDb.AllCards.Select(card => card.GetType()).Distinct();
    }

    private static Type Card(string name) => CardTypes().Single(type => type.Name == name);

    [Fact]
    public void APlainGainIsReadFromTheCardsCode()
    {
        // In OnPlay, on every way through it, its energy value, to its owner.
        foreach (var name in new[] { "Production", "Turbo", "Supercritical", "Bloodletting", "Offering" })
            Assert.True(CardEnergy.IsPlain(Card(name)), name);
    }

    [Fact]
    public void ConditionalOrRedirectedGainsAreNotPlain()
    {
        Assert.Contains(CardEnergy.CallsOf(Card("Sunder")), call => call is { Method: "OnPlay", Certain: false });         // inside if (killed)
        Assert.Contains(CardEnergy.CallsOf(Card("Restlessness")), call => call is { Method: "OnPlay", Certain: false });   // only card in hand
        Assert.Contains(CardEnergy.CallsOf(Card("BelieveInYou")), call => call is { ToOwner: false });                    // to the target
        Assert.Contains(CardEnergy.CallsOf(Card("DoubleEnergy")), call => call is { FromEnergyVar: false });              // your energy
        Assert.Contains(CardEnergy.CallsOf(Card("DrumOfBattle")), call => call.Method != "OnPlay");                      // when exhausted
        foreach (var name in new[] { "Sunder", "Restlessness", "BelieveInYou", "DoubleEnergy", "DrumOfBattle", "EpicRetrieval" })
            Assert.False(CardEnergy.IsPlain(Card(name)), name);
    }

    [Fact]
    public void EveryCardThatLosesYouEnergyIsCounted()
    {
        // A loss in a hook of the card's own (Void's as it's drawn) is a step of its class read from its code (decision #500: a LoseEnergyStep of a card
        // listener); one in its OnPlay is a step of its program (SimAdapter.Steps). Any other would be simulated by no one.
        var read = InstalledCode.Specs.Where(spec => spec.Kind == ModelKind.Card && spec.Unread == null && spec.Steps().OfType<LoseEnergyStep>().Any()).Select(spec => spec.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Void", read);
        var others = CardTypes()
            .Where(type => CardEnergy.CallsOf(type, "LoseEnergy").Any(call => call.Method != "OnPlay") && !read.Contains(type.Name))
            .Select(type => $"{type.Name}: {string.Join("; ", CardEnergy.CallsOf(type, "LoseEnergy"))}").ToList();
        Assert.True(others.Count == 0, "Cards that lose you energy in a hook of their own not read from their code (not simulated):\n" + string.Join("\n", others));
    }

    [Fact]
    public void EveryCardThatGainsEnergyIsCounted()
    {
        // A gain in OnPlay or a helper it calls (Mad Science's ExecuteRider) is a step of the card's program, translated for every card
        // (decision #193: SimAdapter.EnergyFrom; the step scan holds every command step to a translation). A gain in a hook of the card's own
        // (After..., Before...) isn't its play: a step of its class read from its code (decision #529: a GainEnergyStep of a card listener, Epic
        // Retrieval's), a rule or a reviewed reason.
        var read = InstalledCode.Specs.Where(spec => spec.Kind == ModelKind.Card && spec.Unread == null && spec.Steps().OfType<GainEnergyStep>().Any()).Select(spec => spec.Name).ToHashSet(StringComparer.Ordinal);
        if (InstalledCode.Specs.Any(spec => spec.Name == "EpicRetrieval")) Assert.Contains("EpicRetrieval", read);
        var missing = CardTypes()
            .Where(type => CardEnergy.CallsOf(type).Any(call => call.Method.StartsWith("After", StringComparison.Ordinal) || call.Method.StartsWith("Before", StringComparison.Ordinal)))
            .Where(type => !CardEnergy.Rules.ContainsKey(type.Name) && !CardEnergy.Reviewed.ContainsKey(type.Name) && !read.Contains(type.Name))
            .Select(type => $"{type.Name}: {string.Join("; ", CardEnergy.CallsOf(type))}")
            .ToList();
        Assert.True(missing.Count == 0, "Cards that gain energy with no rule or reviewed reason (CardEnergy):\n" + string.Join("\n", missing));
    }

    [Fact]
    public void EveryRuleAndReviewIsAboutACardThatStillGainsEnergy()
    {
        var gaining = CardTypes().Where(type => CardEnergy.CallsOf(type).Count > 0).Select(type => type.Name).ToHashSet();
        foreach (var name in CardEnergy.Rules.Keys.Concat(CardEnergy.Reviewed.Keys))
            Assert.True(gaining.Contains(name), $"{name} is in CardEnergy but no longer gains energy in its code");
        // A rule for a plain card would count its energy twice.
        foreach (var name in CardEnergy.Rules.Keys)
            Assert.False(CardEnergy.IsPlain(Card(name)), $"{name} has a rule but reads plainly");
    }
}
