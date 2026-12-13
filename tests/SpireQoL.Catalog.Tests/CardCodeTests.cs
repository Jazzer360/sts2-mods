using SpireQoL.Procs.Programs;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Entities.Cards;
using SpireQoL.Procs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #157: a card's draws and star gains are read from its own code (CardCode, CardEnergy.CallsOf), not from lists of names,
/// so a new card, or one that differs between the game's branches, is read as it is in the installed game.
/// </summary>
[Collection(GameFightCollection.Name)]
public class CardCodeTests
{
    [Fact]
    public void DrawsAreReadFromTheCardsPlay()
    {
        GameModels.EnsureLoaded();
        // Shrug It Off draws its Cards; Dagger Throw has no Cards value and draws one; a Strike doesn't draw.
        Assert.Equal(ModelDb.Card<ShrugItOff>().DynamicVars["Cards"].IntValue, BoardCounts.CardsDrawn(ModelDb.Card<ShrugItOff>(), handCount: 5));
        Assert.Equal(1, BoardCounts.CardsDrawn(ModelDb.Card<DaggerThrow>(), handCount: 5));
        Assert.Equal(0, BoardCounts.CardsDrawn(ModelDb.Card<StrikeIronclad>(), handCount: 5));
        // Constellation makes the teammate draw, not you.
        Assert.Equal(0, BoardCounts.CardsDrawn(ModelDb.Card<Constellation>(), handCount: 5));
    }

    [Fact]
    public void EveryCardThatDrawsInItsPlayIsCounted()
    {
        // Every card whose play calls the game's draw command, apart from the ones that draw for a teammate and the ones whose count
        // the game calculates from the fight, draws at least one on the game's template card (a condition that can't be told there,
        // with no owner or fight, counts as holding).
        GameModels.EnsureLoaded();
        var notCounted = ModelDb.AllCards
            .Where(card => CardCode.Calls(card.GetType(), "CardPileCmd", "Draw"))
            .Where(card => !SpireQoL.Procs.Programs.CardEffects.DrawsForTarget(card.GetType())
                           && !card.DynamicVars.ContainsKey("CalculatedCards")) // a count from the fight: none on the template card
            .Where(card => BoardCounts.CardsDrawn(card, handCount: 5) + BoardCounts.CardsDrawn(card, handCount: 1) == 0)
            .Select(card => card.GetType().Name).ToList();
        Assert.True(notCounted.Count == 0, "draw in their play, counted as none: " + string.Join(", ", notCounted));
    }

    [Fact]
    public void StarGainsAreReadFromTheCardsPlay()
    {
        GameModels.EnsureLoaded();
        // Gather Light gains stars on every play; Knockout Blow only when its attack kills (the attack's, not the play's).
        Assert.Equal(1, BoardCounts.StarGainsOf(ModelDb.Card<GatherLight>()));
        Assert.Equal(0, BoardCounts.StarGainsOf(ModelDb.Card<KnockoutBlow>()));
        // Its gain is guarded by its attack's kill (decision #190: ConditionTranslationTests).
        Assert.Contains(SpireQoL.Procs.Programs.CardEffects.Find(SpireQoL.Procs.Programs.CardPrograms.Of(typeof(KnockoutBlow)), command => command.Command.Name == "GainStars"),
            gain => SpireQoL.Sim.PlayConditions.CodeReading(typeof(KnockoutBlow), gain.Condition).Condition is SpireQoL.Sim.AttackKilledCondition);
    }

    [Fact]
    public void MadeCardsGoWhereTheCodeSends()
    {
        // Undeath's copy goes to your discard pile (a report: the hand was counted one too many); Severance's three go one to each pile,
        // so one into your hand; Bundle of Joy's all into your hand.
        GameModels.EnsureLoaded();
        var undeath = SpireQoL.Procs.Programs.MadeCards.Summary(ModelDb.Card<Undeath>());
        Assert.Equal((1, 0), (undeath.Made, undeath.IntoYourHand));
        var severance = SpireQoL.Procs.Programs.MadeCards.Summary(ModelDb.Card<Severance>());
        Assert.Equal((3, 1), (severance.Made, severance.IntoYourHand));
        var bundle = SpireQoL.Procs.Programs.MadeCards.Summary(ModelDb.Card<BundleOfJoy>());
        Assert.True(bundle.Made > 0);
        Assert.Equal(bundle.Made, bundle.IntoYourHand);
    }

    [Fact]
    public void EveryMadeCardsPileIsRead()
    {
        // Every card's and potion's make, on both branches, has its pile read from the code (MadeCards.Make.Pile), a game helper's too (Shiv.CreateInHand's
        // PileType.Hand, its parameters bound to what the call passes), and its creator a value of the code, not the two ways of a `??` (decision #648:
        // Shiv.CreateInHand's creator ?? owner with its creator left out is the owner). A make whose pile isn't read goes into no hand (MadeCards.IntoHand).
        var unread = new List<string>();
        var made = 0;
        foreach (var (branch, path) in new[] { ("beta", BranchCode.BetaPath), ("main", BranchCode.MainPath) })
        {
            var code = BranchCode.Of(path);
            var cardBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.CardModel")!;
            var potionBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.PotionModel")!;
            foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && (cardBase.IsAssignableFrom(type) || potionBase.IsAssignableFrom(type))))
            {
                var program = potionBase.IsAssignableFrom(type) ? PotionPrograms.AsPlay(ProgramReader.Read(type, code.Read, "OnUse")) : ProgramReader.Read(type, code.Read);
                foreach (var make in MadeCards.Of(program, type).Where(make => make.By != MadeCards.Way.AfterPlay))
                {
                    made++;
                    if (make.Pile == null) unread.Add($"{branch} {type.Name}: its pile");
                    if (make.Pile is not (null or MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand) && make.Position == null) unread.Add($"{branch} {type.Name}: its position in the {make.Pile} pile");
                    if (make.Creator is WaysValue ways) unread.Add($"{branch} {type.Name}: its creator {ways}");
                }
            }
        }
        Assert.True(made > 100, $"only {made} makes read");
        Assert.True(unread.Count == 0, "makes not read whole: " + string.Join(", ", unread));
    }

    [Fact]
    public void AMakeIntoAPileOutsideTheHandHasItsPlaceAndItsCardRead()
    {
        // Decision #814: Anger copies itself to the bottom of your discard pile, Overclock's Burn goes there too, Dirge's Souls go to random spots in your
        // draw pile, and Severance makes one Soul into each of your three piles.
        static IEnumerable<(PileType? Pile, CardPilePosition? Position, string? Card, bool Cloned)> Read(Type card) =>
            MadeCards.Of(card).Where(make => make.By != MadeCards.Way.AfterPlay).Select(make => (make.Pile, make.Position, make.Card, make.Cloned));
        Assert.Equal(new[] { ((PileType?)PileType.Discard, (CardPilePosition?)CardPilePosition.Bottom, (string?)nameof(Anger), true) }, Read(typeof(Anger)));
        Assert.Equal(new[] { ((PileType?)PileType.Discard, (CardPilePosition?)CardPilePosition.Bottom, (string?)nameof(Burn), false) }, Read(typeof(Overclock)));
        Assert.Equal(new[] { ((PileType?)PileType.Draw, (CardPilePosition?)CardPilePosition.Random, (string?)nameof(Soul), false) }, Read(typeof(Dirge)));
        Assert.Equal(new[]
        {
            ((PileType?)PileType.Draw, (CardPilePosition?)CardPilePosition.Random, (string?)nameof(Soul), false),
            (PileType.Discard, CardPilePosition.Bottom, nameof(Soul), false),
            (PileType.Hand, CardPilePosition.Bottom, nameof(Soul), false),
        }, Read(typeof(Severance)));
    }

    [Fact]
    public void AHelpersCreatorLeftOutIsItsOwner()
    {
        // Blade Dance calls Shiv.CreateInHand(Owner, count, CombatState), whose creator ?? owner is its owner: the play's owner makes its Shivs.
        var make = Assert.Single(MadeCards.Of(typeof(BladeDance)));
        Assert.Equal(MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, make.Pile);
        Assert.True(StepValues.IsOwner(make.Creator), $"its creator: {make.Creator}");
    }
}
