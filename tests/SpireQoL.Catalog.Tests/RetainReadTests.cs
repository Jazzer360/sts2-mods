using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What the simulation reads of a card's Retain and of a class giving its owner's cards Retain (decision #709), from the game's own models and code: the
/// hand's flush as the turn ends keeps only the cards with Retain, and a card joining the hand counts as one that may by what's read here.
/// </summary>
[Collection(GameFightCollection.Name)]
public class RetainReadTests
{
    [Fact]
    public void ACardWhoseUpgradeAddsRetainIsReadAsOne()
    {
        // Dredge's and Scrawl's OnUpgrade add Retain (CardModel.AddKeyword): read from their upgraded copy (SimAdapter.RetainsOnceUpgraded), cards that keep
        // none until upgraded. True Grit's upgrade adds none.
        GameModels.EnsureLoaded();
        Assert.True(SimAdapter.RetainsOnceUpgraded(ModelDb.Card<Dredge>()));
        Assert.True(SimAdapter.RetainsOnceUpgraded(ModelDb.Card<Scrawl>()));
        Assert.False(SimAdapter.RetainsOnceUpgraded(ModelDb.Card<TrueGrit>()));
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void PhantomBladesIsReadAsGivingItsOwnersCardsRetain(string branch)
    {
        // Beta: its keyword pass adds Retain to its owner's Shivs (TryModifyKeywordsInCombat's returns); main: ApplyKeyword on them as it's applied and as one
        // enters the fight (HookReader: ModelSpec.GivesRetain). Either way the simulation reads it as giving Retain; a power that gives none doesn't.
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var specs = BranchCode.Of(path).Specs();
        Assert.True(new ReadModel(specs.Single(spec => spec.Name == nameof(PhantomBladesPower))).GivesRetain);
        Assert.False(new ReadModel(specs.Single(spec => spec.Name == nameof(NoDrawPower))).GivesRetain);
    }
}
