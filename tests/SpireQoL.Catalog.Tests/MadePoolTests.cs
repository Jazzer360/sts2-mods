using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #682: a made card whose class its code doesn't name (a roll, a pick among rolled cards, a copy of a card your pick took) carries the pool
/// it's drawn from, read from the code that makes it (MadePools), so the ledger settles a question every card of the pool answers the same way
/// (Anguish's Sadness made: no character's or colorless pool holds one).
/// </summary>
public class MadePoolTests
{
    private static readonly HistoryQuery SadnessMade = new(HistoryKind.CardGenerated, HistoryScope.ThisFight, HistoryWhose.Owner) { Card = new CardId(nameof(Sadness)) };

    /// <summary>Every card's and potion's make on a branch, its program read from that branch's assembly.</summary>
    private static IEnumerable<(Type Type, MadeCards.Make Make)> Makes(string branch)
    {
        var code = BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath);
        var cardBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.CardModel")!;
        var potionBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.PotionModel")!;
        foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && (cardBase.IsAssignableFrom(type) || potionBase.IsAssignableFrom(type))))
        {
            var program = potionBase.IsAssignableFrom(type) ? PotionPrograms.AsPlay(ProgramReader.Read(type, code.Read, "OnUse")) : ProgramReader.Read(type, code.Read);
            foreach (var make in MadeCards.Of(program, type)) yield return (type, make);
        }
    }

    private static string PoolOf(string branch, string card) => Assert.Single(Makes(branch), made => made.Type.Name == card).Make.Pool?.ToString() ?? "not read";

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void EachPoolShapeIsReadFromItsCode(string branch)
    {
        // A character's pool (Stoke's roll, Discovery's pick of three from it), a named one (Quasar's pick from the colorless pool, Bundle of Joy's roll),
        // one filtered by type (Infernal Blade's Attacks, Abundance's pick of Powers), every character's (The Lovers'; Splash's Attacks), a list the code
        // fills with rolls (Orobic Acid's three), a copy of a card your pick from your hand took (Dual Wield's Attack or Power; Heirloom Hammer's filter isn't
        // a type: any card).
        Assert.Equal("YourCharacter", PoolOf(branch, nameof(Stoke)));
        Assert.Equal("YourCharacter", PoolOf(branch, nameof(Discovery)));
        Assert.Equal("Named ColorlessCardPool", PoolOf(branch, nameof(Quasar)));
        Assert.Equal("Named ColorlessCardPool", PoolOf(branch, nameof(BundleOfJoy)));
        Assert.Equal("YourCharacter of Attack", PoolOf(branch, nameof(InfernalBlade)));
        Assert.Equal("YourCharacter of Power", PoolOf(branch, nameof(Abundance)));
        Assert.Equal("EveryCharacter of Attack", PoolOf(branch, nameof(Splash)));
        Assert.Equal("EveryCharacter of Attack + EveryCharacter of Skill + EveryCharacter of Power", PoolOf(branch, "OrobicAcid"));
        Assert.Equal("AnyCard of Attack/Power", PoolOf(branch, nameof(DualWield)));
        Assert.Equal("AnyCard", PoolOf(branch, nameof(HeirloomHammer)));
        if (branch == "beta") Assert.Equal("EveryCharacter", PoolOf(branch, "TheLovers"));
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void EveryMadeCardOfAClassItsCodeDoesntNameHasItsPoolRead(string branch)
    {
        // Every make whose class isn't named, on both branches, has its pool read; the game's own test cards (Mocks) aside.
        var unnamed = Makes(branch).Where(made => made.Make.By == MadeCards.Way.Added && made.Make.Card == null && made.Type.Namespace?.EndsWith(".Mocks", StringComparison.Ordinal) != true).ToList();
        Assert.True(unnamed.Count > 20, $"only {unnamed.Count} makes of an unnamed class");
        var unread = unnamed.Where(made => made.Make.Pool == null).Select(made => made.Type.Name).ToList();
        Assert.True(unread.Count == 0, "pools not read: " + string.Join(", ", unread));
    }

    [Fact]
    public void APoolsCardsAreTheGamesOwnAndSettleWhatTheyAllAnswer()
    {
        // In the installed game: Quasar's colorless pool and Infernal Blade's Attacks hold no Sadness (Anguish counts none); every card Infernal Blade can make is
        // an Attack; Dual Wield's copy is an Attack or a Power, never a Sadness; Heirloom Hammer's copy of any card might be one (unknown, as before).
        GameModels.EnsureLoaded();
        SimCardPool Pool(CardModel card) => Assert.IsType<SimCardPool>(SimAdapter.MadePoolOf(Assert.Single(MadeCards.Of(card.GetType()), make => make.Card == null).Pool, card));
        var quasar = Pool(ModelDb.Card<Quasar>());
        Assert.Equal(ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.ColorlessCardPool>().AllCards.Select(card => card.GetType().Name).Order(StringComparer.Ordinal), quasar.Cards.Select(card => card.Name));
        Assert.False(quasar.Passes(SadnessMade));
        var infernalBlade = Pool(ModelDb.Card<InfernalBlade>());
        Assert.False(infernalBlade.Passes(SadnessMade));
        Assert.True(infernalBlade.Passes(SadnessMade with { Card = null, CardType = SimCardType.Attack }));
        Assert.Contains(infernalBlade.Cards, card => card.Name == nameof(Bash));
        Assert.False(Pool(ModelDb.Card<DualWield>()).Passes(SadnessMade));
        Assert.Null(Pool(ModelDb.Card<HeirloomHammer>()).Passes(SadnessMade));
        // A pool of the colorless cards' types differs: a question by type there stays unknown.
        Assert.Null(quasar.Passes(SadnessMade with { Card = null, CardType = SimCardType.Attack }));
    }

    [Theory]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Powers.SmokestackPower))]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Powers.TrashToTreasurePower))]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Powers.AllIsWellPower))]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Relics.Fertilizer))]
    public void TheGamesCreatedCardHooksAskARolledCardsPool(string listener)
    {
        // Decision #685: the game's created-card hooks that test the card made (card.Type == CardType.Status: Smokestack, Trash to Treasure; card is Sadness:
        // All Is Well, Fertilizer), read from the installed game's code, hear a card rolled from a pool as every card of the pool answers: Quasar's colorless
        // pick and Infernal Blade's Attacks hold no Status and no Sadness, so none acts and nothing is unknown; with no pool read, the hook's answer is unknown.
        GameModels.EnsureLoaded();
        var model = Assert.IsType<ReadModel>(SimModels.Get(listener));
        SimState Heard(SimCardPool? pool)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 60 } } };
            if (listener == nameof(MegaCrit.Sts2.Core.Models.Relics.Fertilizer)) state.You.Relics = state.You.Relics.With(RelicId.Fertilizer, 1);
            else state.You.Powers = state.You.Powers.With(listener switch
            {
                nameof(MegaCrit.Sts2.Core.Models.Powers.SmokestackPower) => PowerId.Smokestack,
                nameof(MegaCrit.Sts2.Core.Models.Powers.TrashToTreasurePower) => PowerId.TrashToTreasure,
                _ => PowerId.AllIsWell,
            }, 3);
            state.EventPool = pool;
            return Assert.Single(model.AfterCardEvent(state, Who.You, CardEvent.Generated, Who.You));
        }
        foreach (var card in new CardModel[] { ModelDb.Card<Quasar>(), ModelDb.Card<InfernalBlade>() })
        {
            var heard = Heard(SimAdapter.MadePoolOf(Assert.Single(MadeCards.Of(card.GetType()), make => make.Card == null).Pool, card));
            Assert.Null(heard.Unmodelled);
            Assert.Equal(60, heard.Enemies[0].Hp);
            Assert.Equal(0, heard.You.Block);
            Assert.Empty(heard.You.Orbs);
        }
        Assert.NotNull(Heard(pool: null).Unmodelled);
    }

    [Fact]
    public void EveryRolledCardButACopyOfAnyCardSettlesAnguishsSadness()
    {
        // What the pools settle (decision #682): of every card's and potion's make of an unnamed class in the installed game, each one that can't be a Sadness
        // (a roll from a character's, the colorless or the Fool's pool; a pick among those; a copy of an Attack or a Power) settles Anguish's count; only
        // Heirloom Hammer's copy of any colorless card (a Sadness in your hand is one) stays unknown.
        GameModels.EnsureLoaded();
        var unsettled = new List<string>();
        var settled = 0;
        foreach (var model in ModelDb.AllCards.Cast<AbstractModel>().Concat(ModelDb.AllPotions))
            foreach (var make in MadeCards.Of(model.GetType()).Where(make => make.By == MadeCards.Way.Added && make.Card == null))
            {
                if (SimAdapter.MadePoolOf(make.Pool, model)?.Passes(SadnessMade) == false) settled++;
                else unsettled.Add(model.GetType().Name);
            }
        Assert.Equal(new[] { nameof(HeirloomHammer) }, unsettled);
        Assert.True(settled > 20, $"only {settled} settled");
    }
}
