using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card another mod adds with a tag the game's CardTag doesn't name (BaseLib's custom tags: a number like -1092492883, decision #840): the adapter reads
/// the tags it names and leaves that one out, as it does a game tag the simulator doesn't know. It was read as a SimCardTag of that number, which crashed
/// the first play's count (SimKeys.FirstThisTurn) in every simulation of the card.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ModdedTagTests
{
    /// <summary>Written for the tests, never in the game: a Strike with a tag the game doesn't name, as a modded character's cards carry.</summary>
    private sealed class ModdedTagStrike : CardModel
    {
        public override int MaxUpgradeLevel => 0;

        protected override HashSet<CardTag> CanonicalTags => new() { CardTag.Strike, (CardTag)(-1092492883) };

        public ModdedTagStrike()
            : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy)
        {
        }
    }

    [Fact]
    public void ATagTheGameDoesntNameIsLeftOut()
    {
        GameModels.EnsureLoaded();
        var card = new ModdedTagStrike();
        Assert.Equal(new[] { SimCardTag.Strike }, SimReaders.TagsOf(card));
        Assert.Equal(new[] { SimCardTag.Strike }, SimReaders.CostedFacts(card).Tags);
    }
}
