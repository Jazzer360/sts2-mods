using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The draw profiles carry each card's type where a model in the fight tests the type of the card exhausted or discarded it's told
/// (SimAdapter.AsksTakenType, decision #444), so a pick's ways tell their own card. A rule from what's asked: on the installed game, the powers and
/// relics whose code asks it are Burning Sticks' alone; one a game update adds is caught by the rule.
/// </summary>
[Collection(GameFightCollection.Name)]
public class TakenTypeTests
{
    [Fact]
    public void TheModelsThatTestATakenCardsTypeAreBurningSticksAlone()
    {
        GameModels.EnsureLoaded();
        var models = ModelDb.AllPowers.Cast<AbstractModel>().Concat(ModelDb.AllRelics);
        var asking = models.Where(model => SimAdapter.AsksTakenType(new[] { model })).Select(model => model.GetType().Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { nameof(BurningSticks) }, asking);
    }

    [Fact]
    public void TheCardsWhosePicksExhaustOrDiscardAreSeenToTakeOthers()
    {
        // The profiles carry types where a card in your hand exhausts or discards others (FillDrawPile's gate): Burning Pact's, True Grit's and Brand's
        // exhaust, Survivor's discard, Cleanse's exhaust from your draw pile.
        foreach (var type in new[] { typeof(MegaCrit.Sts2.Core.Models.Cards.BurningPact), typeof(MegaCrit.Sts2.Core.Models.Cards.TrueGrit), typeof(MegaCrit.Sts2.Core.Models.Cards.Brand), typeof(MegaCrit.Sts2.Core.Models.Cards.Cleanse) })
            Assert.True(Procs.Programs.CardEffects.ExhaustsOfOthers(type).Count > 0, type.Name);
        Assert.True(Procs.Programs.CardEffects.Discards(typeof(MegaCrit.Sts2.Core.Models.Cards.Survivor)).Count > 0);
    }
}
