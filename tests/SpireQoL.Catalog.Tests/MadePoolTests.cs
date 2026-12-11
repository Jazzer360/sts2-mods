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

    /// <summary>Every relic's and power's make in its own methods' code on a branch (the game's test mocks aside), with the method it's in.</summary>
    private static IEnumerable<(Type Type, string Method, MadeCards.Make Make)> RelicAndPowerMakes(string branch)
    {
        var code = BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath);
        var bases = new[] { "RelicModel", "PowerModel" }.Select(name => code.Assembly.GetType("MegaCrit.Sts2.Core.Models." + name)!).ToList();
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && bases.Any(model => model.IsAssignableFrom(type)) && type.Namespace?.EndsWith(".Mocks", StringComparison.Ordinal) != true)
                     .OrderBy(type => type.Name, StringComparer.Ordinal))
            foreach (var method in type.GetMethods(own).Where(method => method.IsVirtual && !method.Attributes.HasFlag(System.Reflection.MethodAttributes.NewSlot)).Select(method => method.Name).Distinct().Order(StringComparer.Ordinal))
            {
                ModelProgram program;
                try
                {
                    program = ProgramReader.Read(type, code.Read, method);
                }
                catch (Exception)
                {
                    continue; // a method that isn't code the reader follows (an override that only returns a value)
                }
                foreach (var make in MadeCards.Of(program, type)) yield return (type, method, make);
            }
    }

    /// <summary>
    /// The relic and power makes of a class their code doesn't name whose pool isn't read, and why (decision #686): a copy of a card the fight knows (its class
    /// is that card's, never a roll's), a card its code names through a value, or a roll whose pool isn't read yet (a TRACKER item).
    /// </summary>
    private static readonly Dictionary<string, string> PoolNotRead = new(StringComparer.Ordinal)
    {
        [nameof(MegaCrit.Sts2.Core.Models.Relics.BurningSticks)] = "a copy of the card exhausted (card.CreateClone()): its class is that card's",
        [nameof(MegaCrit.Sts2.Core.Models.Relics.MusicBox)] = "a copy of the card played (cardPlay.Card.CreateClone()): its class is that card's",
        [nameof(MegaCrit.Sts2.Core.Models.Powers.JugglingPower)] = "a copy of the card played: its class is that card's",
        [nameof(MegaCrit.Sts2.Core.Models.Powers.NightmarePower)] = "a copy of the card its play picked (its data's selectedCard().CreateClone()): its class is that card's",
        [nameof(MegaCrit.Sts2.Core.Models.Relics.FuneraryMask)] = "a Soul (CombatState.CreateCard(ModelDb.Card<Soul>(), owner)): its class named through a value, not a type argument",
    };

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void EveryRelicAndPowerMakeOfAnUnnamedClassHasItsPoolRead(string branch)
    {
        // Decision #686: a scan of every relic's and power's make (CardPileCmd.AddGeneratedCardToCombat, AddGeneratedCardsToCombat, AddToCombatAndPreview) whose
        // class its code doesn't name: each has its pool read from its code with the shapes a card's make has (decision #682), or a reviewed reason it isn't read.
        // A new one in a game update fails here until it's read or reviewed.
        var makes = RelicAndPowerMakes(branch).Where(made => made.Make.By == MadeCards.Way.Added && made.Make.Card == null).ToList();
        var unread = makes.Where(made => made.Make.Pool == null && !PoolNotRead.ContainsKey(made.Type.Name)).Select(made => $"{made.Type.Name}.{made.Method}").ToList();
        Assert.True(unread.Count == 0, "relic and power makes whose pool isn't read: " + string.Join(", ", unread));
        var read = makes.Where(made => made.Make.Pool != null).ToDictionary(made => made.Type.Name, made => made.Make.Pool!.ToString());
        // A character's pool (Big Hat's Ethereal cards, Vexing Puzzlebox's, Choices Paradox's pick among them), one filtered by type (Calamity's Attacks, Creative
        // AI's Powers, Crossbow's Attacks), every character's (Ocarina's), the colorless pool (Orange Dough's, Spectrum Shift's, Toolbox's pick). Hello World's
        // player is the hook's (player == base.Owner.Player tested first), read as any character's: a pool that holds every card it can give; its filter of the
        // commons is read (decision #689). Mythic Form's (beta) is a random pick of a static list, TarotCards.All (decision #692). Call of the Void's is an array it
        // fills element by element with rolls of its character's cards but Basic and Ancient (decision #696), read as a list's fills.
        Assert.Equal(new Dictionary<string, string>
        {
            ["BigHat"] = "YourCharacter", ["CalamityPower"] = "YourCharacter of Attack", ["CallOfTheVoidPower"] = "YourCharacter rarity None/Common/Uncommon/Rare/Event/Token/Status/Curse/Quest",
            ["ChoicesParadox"] = "YourCharacter", ["CreativeAiPower"] = "EveryCharacter of Power",
            ["Crossbow"] = "YourCharacter of Attack", ["HelloWorldPower"] = "YourCharacter rarity Common", ["Ocarina"] = "EveryCharacter", ["OrangeDough"] = "Named ColorlessCardPool",
            ["MythicFormPower"] = "Listed TarotCards.All", ["SpectrumShiftPower"] = "Named ColorlessCardPool", ["Toolbox"] = "Named ColorlessCardPool", ["VexingPuzzlebox"] = "YourCharacter",
        }.Where(entry => branch == "beta" || entry.Key is not ("Ocarina" or "MythicFormPower")).ToDictionary(), read);
        // Each reviewed one is still made and still unread (a reason that no longer applies is dropped).
        Assert.All(PoolNotRead.Keys, name => Assert.Contains(makes, made => made.Type.Name == name && made.Make.Pool == null));
    }

    /// <summary>
    /// A relic whose code is read, never run: arrays it makes empty and fills element by element, then makes into its owner's hand (decision #696). Its
    /// rolls take no random generator (null): what's read is the code, and the mod never names the game's.
    /// </summary>
    private sealed class ArrayFillingRelic : MegaCrit.Sts2.Core.Models.RelicModel
    {
        public override MegaCrit.Sts2.Core.Entities.Relics.RelicRarity Rarity => MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Common;

        private IEnumerable<CardModel> Attacks() => Owner.Character.CardPool.GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint)
            .Where(card => card.Type == MegaCrit.Sts2.Core.Entities.Cards.CardType.Attack);

        /// <summary>Two rolls of its character's Attacks, one an element, kept across the await in the state machine's field.</summary>
        public async Task FillsWithRolls()
        {
            var cards = new CardModel[2];
            for (var i = 0; i < cards.Length; i++) cards[i] = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(Owner, Attacks(), 1, null!).First();
            await MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardsToCombat(cards, MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, Owner);
        }

        /// <summary>
        /// A roll of the colorless pool, set as a value too (Call of the Void's ApplyKeyword(array[i] = card, Ethereal), its keywords a params array's
        /// initializer), and one of its character's Attacks, in a local.
        /// </summary>
        public Task FillsWithTwoPools()
        {
            var cards = new CardModel[2];
            MegaCrit.Sts2.Core.Commands.CardCmd.ApplyKeyword(cards[0] = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(Owner, ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.ColorlessCardPool>().AllCards, 1, null!).First(),
                MegaCrit.Sts2.Core.Entities.Cards.CardKeyword.Ethereal);
            cards[1] = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(Owner, Attacks(), 1, null!).First();
            return MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardsToCombat(cards, MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, Owner);
        }

        /// <summary>A roll and a card of its owner's hand (not a roll: no pool read for it), so the array's pool can't be read.</summary>
        public Task FillsWithACardOfTheHand()
        {
            var cards = new CardModel[2];
            cards[0] = MegaCrit.Sts2.Core.Factories.CardFactory.GetDistinctForCombat(Owner, Attacks(), 1, null!).First();
            cards[1] = MegaCrit.Sts2.Core.Entities.Cards.PileTypeExtensions.GetPile(MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, Owner).Cards[0];
            return MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardsToCombat(cards, MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, Owner);
        }

        /// <summary>An array never filled: nothing read.</summary>
        public Task MakesAnEmptyArray() => MegaCrit.Sts2.Core.Commands.CardPileCmd.AddGeneratedCardsToCombat(new CardModel[2], MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, Owner);
    }

    [Fact]
    public void AnArrayFilledElementByElementHasThePoolOfItsFills()
    {
        // Decision #696: an item set into an array the code made empty is a step on it (ProgramReader.ArraySet: its index and item), and the make of the array
        // has the pool its items' rolls are read from, as a list's fills are; an item the make can't read (a card of the hand), or none, leaves it unread, so
        // the relic and power make scan fails a new one until it's read or reviewed.
        static MadeCards.Make Made(string method) => Assert.Single(MadeCards.Of(ProgramReader.Read(typeof(ArrayFillingRelic), RuntimeCode.Read, method), typeof(ArrayFillingRelic)));
        var program = ProgramReader.Read(typeof(ArrayFillingRelic), RuntimeCode.Read, nameof(ArrayFillingRelic.FillsWithRolls));
        var set = Assert.Single(program.All().OfType<DataStep>(), step => step.Operation == ProgramReader.ArraySet);
        Assert.StartsWith(ProgramReader.LocalPrefix, set.Data, StringComparison.Ordinal);
        Assert.Equal(2, set.Values.Count);
        Assert.Equal("YourCharacter of Attack", Made(nameof(ArrayFillingRelic.FillsWithRolls)).Pool?.ToString());
        Assert.Equal("Named ColorlessCardPool + YourCharacter of Attack", Made(nameof(ArrayFillingRelic.FillsWithTwoPools)).Pool?.ToString());
        Assert.Null(Made(nameof(ArrayFillingRelic.FillsWithACardOfTheHand)).Pool);
        Assert.Null(Made(nameof(ArrayFillingRelic.MakesAnEmptyArray)).Pool);
        // An array initializer's items are its value's, no step (ApplyKeyword's params array of keywords).
        var twoPools = ProgramReader.Read(typeof(ArrayFillingRelic), RuntimeCode.Read, nameof(ArrayFillingRelic.FillsWithTwoPools));
        Assert.Equal(2, twoPools.All().OfType<DataStep>().Count(step => step.Operation == ProgramReader.ArraySet));
        Assert.Contains(twoPools.All().OfType<CommandStep>(), step => step.Command.FullName == "CardCmd.ApplyKeyword" && step.Values.Count == 2 && step.Values[1] is ArrayValue { Items.Count: 1 });
    }

    [Fact]
    public void TheReadModelsRollsCarryTheGamesPools()
    {
        // Decision #686: in the installed game, Spectrum Shift's and Orange Dough's rolls into your hand are the colorless pool's cards, Calamity's every
        // character's Attacks (the read model is every owner's), Hello World's every character's commons (decision #689): none a Status or a Sadness.
        GameModels.EnsureLoaded();
        SimCardPool Rolled(string model) => Assert.IsType<SimCardPool>(Assert.Single(Assert.IsType<ReadModel>(SimModels.Get(model)).Spec.Hooks.SelectMany(hook => hook.Steps).OfType<MakeRandomInHandStep>()).Cards?.Value);
        var colorless = ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.ColorlessCardPool>().AllCards.Select(card => card.GetType().Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(colorless, Rolled(nameof(MegaCrit.Sts2.Core.Models.Powers.SpectrumShiftPower)).Cards.Select(card => card.Name));
        Assert.Equal(colorless, Rolled(nameof(MegaCrit.Sts2.Core.Models.Relics.OrangeDough)).Cards.Select(card => card.Name));
        var calamity = Rolled(nameof(MegaCrit.Sts2.Core.Models.Powers.CalamityPower));
        Assert.All(calamity.Cards, card => Assert.Equal(SimCardType.Attack, card.Type));
        Assert.Contains(calamity.Cards, card => card.Name == nameof(Bash));
        var helloWorld = Rolled(nameof(MegaCrit.Sts2.Core.Models.Powers.HelloWorldPower));
        foreach (var pool in new[] { calamity, helloWorld })
        {
            Assert.False(pool.Passes(SadnessMade));
            Assert.False(pool.Passes(SadnessMade with { Card = null, CardType = SimCardType.Status }));
        }
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void CreativeAisRollIsReadFromItsCode(string branch)
    {
        // Decision #688: Creative AI's BeforeHandDraw makes, Amount times, the first of a roll of one Power of its owner's character's pool into their hand, where
        // it isn't null (FirstOrDefault, if (cardModel != null)): read on both branches as a repeat of one card made that may find none, of its pool's Powers.
        var spec = Assert.Single(BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath).Specs(), spec => spec.Name == nameof(MegaCrit.Sts2.Core.Models.Powers.CreativeAiPower));
        var hook = Assert.Single(spec.Hooks, hook => hook.Hook == HookName.BeforeHandDraw);
        var repeat = Assert.IsType<RepeatStep>(Assert.Single(hook.Steps));
        Assert.Equal(HookFact.Amount, Assert.IsType<HookFactValue>(repeat.Times).Fact);
        var made = Assert.IsType<MakeRandomInHandStep>(Assert.Single(repeat.Steps));
        Assert.True(made.UpToPool);
        Assert.Equal(1m, Assert.IsType<HookConstant>(made.Count).Value);
        Assert.Equal(SimCardType.Power, made.Type);
        Assert.Equal("EveryCharacter of Power", made.Pool);
        Assert.Null(made.When); // its null test is the step's own; only its owner's hand draw, tested around the loop, runs it
    }

    [Fact]
    public void ARollThatMayFindNoCardKnowsTheFewestCardsItsPoolKeeps()
    {
        // Decision #688: in the installed game, Creative AI's pool (any character's Powers) keeps at least one card in every run (no epoch revealed, single-player or
        // multiplayer), so its roll always makes its card; each character's own Powers are fewer than the pool's every card. A pool whose filter isn't read whole
        // (a keyword's test left out, as Big Hat's) can't say: 0.
        GameModels.EnsureLoaded();
        var creativeAi = Assert.IsType<ReadModel>(SimModels.Get(nameof(MegaCrit.Sts2.Core.Models.Powers.CreativeAiPower)));
        var made = Assert.IsType<MakeRandomInHandStep>(Assert.Single(Assert.IsType<RepeatStep>(Assert.Single(creativeAi.Spec.Hooks.Single().Steps)).Steps));
        var pool = Assert.IsType<SimCardPool>(made.Cards?.Value);
        Assert.All(pool.Cards, card => Assert.Equal(SimCardType.Power, card.Type));
        Assert.InRange(pool.Least, 1, pool.Cards.Count - 1);
        foreach (var character in ModelDb.AllCharacters)
        {
            var powers = MegaCrit.Sts2.Core.Factories.CardFactory.FilterForCombat(character.CardPool.GetUnlockedCards(MegaCrit.Sts2.Core.Unlocks.UnlockState.none,
                MegaCrit.Sts2.Core.Entities.Cards.CardMultiplayerConstraint.SingleplayerOnly)).Count(card => card.Type == MegaCrit.Sts2.Core.Entities.Cards.CardType.Power);
            Assert.True(powers >= pool.Least, $"{character.GetType().Name}: {powers} Powers in every run, fewer than {pool.Least}");
        }
        var notWhole = new MadePools.Shape(new[] { new MadePools.Part(MadePools.From.Named, "ColorlessCardPool", Types: null) { Whole = false } });
        Assert.Equal(0, Assert.IsType<SimCardPool>(SimAdapter.MadePoolOf(notWhole, model: null)).Least);
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void CrossbowsRollIsReadFromItsCode(string branch)
    {
        // Decision #690: Crossbow's AfterSideTurnStart lists its owner's character's Attacks, returns where the list is empty (readOnlyList.Count == 0), then makes
        // a roll of one distinct card of it, each free this turn (a loop of SetToFreeThisTurn), into its owner's hand: read on both branches as a test that its
        // pool holds a card and a make of one Attack up to its pool, free this turn.
        var spec = Assert.Single(BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath).Specs(), spec => spec.Name == nameof(MegaCrit.Sts2.Core.Models.Relics.Crossbow));
        var hook = Assert.Single(spec.Hooks, hook => hook.Hook == HookName.AfterSideTurnStart);
        var made = Assert.Single(hook.Steps.OfType<MakeRandomInHandStep>());
        Assert.True(made.UpToPool);
        Assert.True(made.FreeThisTurn);
        Assert.Equal(1m, Assert.IsType<HookConstant>(made.Count).Value);
        Assert.Equal(SimCardType.Attack, made.Type);
        Assert.Equal("YourCharacter of Attack", made.Pool);
        Assert.Contains(Parts(made.When), value => value is HookPoolHolds { Pool: "YourCharacter of Attack" });
    }

    /// <summary>A value and every value inside it (a condition's tests).</summary>
    private static IEnumerable<HookValue> Parts(HookValue? value) => value switch
    {
        null => Array.Empty<HookValue>(),
        HookMath math => new[] { value }.Concat(Parts(math.Left)).Concat(Parts(math.Right)),
        HookTest test => new[] { value }.Concat(Parts(test.Test)),
        HookNot not => new[] { value }.Concat(Parts(not.Inner)),
        HookBound bound => new[] { value }.Concat(Parts(bound.Value)),
        _ => new[] { value },
    };

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void CallOfTheVoidsRollIsReadFromItsCode(string branch)
    {
        // Decision #691: Call of the Void's BeforeHandDraw lists its owner's character's cards but Basic and Ancient, and where the list holds one fills an array of
        // its Amount with the first card of a roll of one of them each round, given Ethereal, then makes the array into its owner's hand: read on both branches as
        // its Amount rounds of one Ethereal card made up to its pool, behind a test that the pool holds a card. Its rarity filter is read (every rarity but those).
        var spec = Assert.Single(BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath).Specs(), spec => spec.Name == nameof(MegaCrit.Sts2.Core.Models.Powers.CallOfTheVoidPower));
        var hook = Assert.Single(spec.Hooks, hook => hook.Hook == HookName.BeforeHandDraw);
        var repeat = Assert.Single(hook.Steps.OfType<RepeatStep>());
        Assert.Equal(HookFact.Amount, Assert.IsType<HookFactValue>(repeat.Times).Fact);
        Assert.Contains(Parts(repeat.When), value => value is HookPoolHolds);
        var made = Assert.IsType<MakeRandomInHandStep>(Assert.Single(repeat.Steps));
        Assert.True(made.UpToPool);
        Assert.True(made.Ethereal);
        Assert.Equal(1m, Assert.IsType<HookConstant>(made.Count).Value);
        Assert.StartsWith("YourCharacter rarity ", made.Pool, StringComparison.Ordinal);
        Assert.DoesNotContain("Basic", made.Pool, StringComparison.Ordinal);
        Assert.DoesNotContain("Ancient", made.Pool, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void TheFirstTurnRollsAreReadFromTheirCode(string branch)
    {
        // Decision #697: three relics act as your first turn starts (TurnNumber == 1), the same on beta and main. Toolbox: your pick on a choose-a-card screen you
        // can't skip among a roll of its Cards colorless cards, made into your hand where it isn't null (only an empty roll gives none): one card of the colorless
        // pool, the fewer of 1 and its Cards, its null test the step's own. Choices Paradox: where its roll of its Cards of your character's cards holds one, Retain
        // on each (no step: only the hand's flush reads it), then your pick of exactly one on a grid, each card picked made into your hand. Vexing Puzzlebox: the
        // first card of a roll of one of your character's cards, made free this turn, then made into your hand.
        var specs = BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath).Specs();
        MakeRandomInHandStep Made(string relic, HookName hook)
        {
            var steps = Assert.Single(Assert.Single(specs, spec => spec.Name == relic).Hooks, reading => reading.Hook == hook).Steps;
            Assert.All(steps, step => Assert.True(step is MakeRandomInHandStep or FlashStep, $"{relic}: {step.GetType().Name}"));
            var made = Assert.Single(steps.OfType<MakeRandomInHandStep>());
            Assert.True(made.UpToPool);
            Assert.Contains(Parts(made.When), value => value is HookFactValue { Fact: HookFact.TurnNumber });
            return made;
        }
        static void PickedOfCards(MakeRandomInHandStep made, HookValue picked)
        {
            var count = Assert.IsType<HookMath>(made.Count);
            Assert.Equal(HookOperation.Min, count.Operation);
            Assert.Equal(picked, count.Left);
            Assert.Equal("Cards", Assert.IsType<HookVar>(count.Right).Key);
        }
        var toolbox = Made(nameof(MegaCrit.Sts2.Core.Models.Relics.Toolbox), HookName.BeforeHandDraw);
        PickedOfCards(toolbox, new HookConstant(1m));
        Assert.Equal("Named ColorlessCardPool", toolbox.Pool);
        Assert.False(toolbox.FreeThisTurn);
        var choicesParadox = Made(nameof(MegaCrit.Sts2.Core.Models.Relics.ChoicesParadox), HookName.AfterPlayerTurnStart);
        PickedOfCards(choicesParadox, new HookConstant(1m));
        Assert.Equal("YourCharacter", choicesParadox.Pool);
        Assert.Contains(Parts(choicesParadox.When), value => value is HookPoolHolds { Pool: "YourCharacter" });
        var vexingPuzzlebox = Made(nameof(MegaCrit.Sts2.Core.Models.Relics.VexingPuzzlebox), HookName.AfterPlayerTurnStart);
        Assert.Equal(1m, Assert.IsType<HookConstant>(vexingPuzzlebox.Count).Value);
        Assert.Equal("YourCharacter", vexingPuzzlebox.Pool);
        Assert.True(vexingPuzzlebox.FreeThisTurn);
    }

    [Theory]
    [InlineData(typeof(MegaCrit.TestRelics.SkippableToolbox))]
    [InlineData(typeof(MegaCrit.TestRelics.HandToolbox))]
    public void APickThatIsntOfARollOrMayBeSkippedStaysAGap(Type relic)
    {
        // Decision #697: Toolbox's pick is read because its screen can't be skipped and it offers a roll. One you may skip (whether you take a card is your pick)
        // or among cards of your hand (not a roll's) isn't read: its hook is unknown where it runs, at the pick.
        var reading = HookReader.Read(relic, RuntimeCode.Read).Hooks.Single(hook => hook.Hook == nameof(HookName.BeforeHandDraw));
        Assert.False(reading.Translated);
        Assert.Contains("a pick", reading.Gap ?? reading.Unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void CallOfTheVoidsPoolKeepsACardInEveryRun()
    {
        // Decision #691: in the installed game, Call of the Void's pool (any character's cards but Basic and Ancient) keeps cards in every run: each round makes its card.
        GameModels.EnsureLoaded();
        var read = Assert.IsType<ReadModel>(SimModels.Get(nameof(MegaCrit.Sts2.Core.Models.Powers.CallOfTheVoidPower)));
        var made = Assert.IsType<MakeRandomInHandStep>(Assert.Single(read.Spec.Hooks.SelectMany(hook => hook.Steps).OfType<RepeatStep>().Single().Steps));
        var pool = Assert.IsType<SimCardPool>(made.Cards?.Value);
        Assert.InRange(pool.Least, 1, pool.Cards.Count);
        Assert.DoesNotContain(pool.Cards, card => ModelDb.AllCards.First(each => each.GetType().Name == card.Name).Rarity is MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Basic or MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Ancient);
    }

    [Fact]
    public void MythicFormsPickIsReadFromItsCode()
    {
        // Decision #692: Mythic Form's BeforeHandDraw (beta only) makes, Amount times, a card of a random pick of the Tarot cards the run allows
        // (Rng.NextItem(TarotCards.All.Where(c => c.IsAllowedInRun(...)))) into its owner's hand where the pick found one: read as a repeat of one card made
        // up to its list, no condition left but its owner's hand draw. In the installed game (beta) the list keeps cards in every run, every one a Tarot card.
        var spec = Assert.Single(BranchCode.Of(BranchCode.BetaPath).Specs(), spec => spec.Name == "MythicFormPower");
        var repeat = Assert.Single(Assert.Single(spec.Hooks, hook => hook.Hook == HookName.BeforeHandDraw).Steps.OfType<RepeatStep>());
        Assert.Equal(HookFact.Amount, Assert.IsType<HookFactValue>(repeat.Times).Fact);
        var made = Assert.IsType<MakeRandomInHandStep>(Assert.Single(repeat.Steps));
        Assert.True(made.UpToPool);
        Assert.Equal("Listed TarotCards.All", made.Pool);
        Assert.Null(made.When);
        GameModels.EnsureLoaded();
        var read = Assert.IsType<ReadModel>(SimModels.Get("MythicFormPower"));
        var pool = Assert.IsType<SimCardPool>(Assert.IsType<MakeRandomInHandStep>(Assert.Single(read.Spec.Hooks.SelectMany(hook => hook.Steps).OfType<RepeatStep>().Single().Steps)).Cards?.Value);
        Assert.Equal(MegaCrit.Sts2.Core.Entities.Cards.TarotCards.All.Select(card => card.GetType().Name).Distinct().Order(StringComparer.Ordinal), pool.Cards.Select(card => card.Name));
        Assert.InRange(pool.Least, 1, pool.Cards.Count);
    }

    [Fact]
    public void AReadModelsRollOfYourCharactersPoolIsTheOwnersCharacters()
    {
        // Decision #694: a read model serves every owner, so its roll of "your character's" pool is every character's where the owner isn't known, and the
        // owner's character's own where the simulation knows it (SimPlayer.Character). In the installed game, Crossbow's Attacks for each character: only that
        // character's cards, its fewest in any run its own (at least every character's fewest); a character's name the game doesn't have: every character's.
        GameModels.EnsureLoaded();
        var crossbow = Assert.IsType<ReadModel>(SimModels.Get(nameof(MegaCrit.Sts2.Core.Models.Relics.Crossbow)));
        var source = Assert.IsType<SimPoolSource>(Assert.Single(crossbow.Spec.Hooks.SelectMany(hook => hook.Steps).OfType<MakeRandomInHandStep>()).Cards);
        var everyOwner = Assert.IsType<SimCardPool>(source.Value);
        foreach (var character in ModelDb.AllCharacters)
        {
            var name = character.GetType().Name;
            var owners = Assert.IsType<SimCardPool>(source.For(name));
            var own = character.CardPool.AllCards.Select(card => card.GetType().Name).ToHashSet();
            Assert.All(owners.Cards, card => Assert.Contains(card.Name, own));
            Assert.All(owners.Cards, card => Assert.Equal(SimCardType.Attack, card.Type));
            Assert.True(owners.Cards.Count < everyOwner.Cards.Count, $"{name}: its Attacks are every character's");
            Assert.InRange(owners.Least, Math.Max(1, everyOwner.Least), owners.Cards.Count);
        }
        Assert.Same(everyOwner, source.For(character: "NoSuchCharacter"));
    }

    [Fact]
    public void CrossbowsPoolKeepsAnAttackInEveryRun()
    {
        // Decision #690: in the installed game, Crossbow's pool (any character's Attacks, the read model being every owner's) keeps an Attack in every run, so
        // its test that the pool holds one holds and its roll of one makes its card.
        GameModels.EnsureLoaded();
        var crossbow = Assert.IsType<ReadModel>(SimModels.Get(nameof(MegaCrit.Sts2.Core.Models.Relics.Crossbow)));
        var made = Assert.Single(crossbow.Spec.Hooks.SelectMany(hook => hook.Steps).OfType<MakeRandomInHandStep>());
        Assert.InRange(Assert.IsType<SimCardPool>(made.Cards?.Value).Least, 1, int.MaxValue);
        Assert.InRange(Assert.IsType<SimCardPool>(Parts(made.When).OfType<HookPoolHolds>().Single().Cards?.Value).Least, 1, int.MaxValue);
    }

    [Theory]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Powers.SpectrumShiftPower), "Named ColorlessCardPool")]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Powers.HelloWorldPower), "YourCharacter rarity Common")]
    [InlineData(nameof(MegaCrit.Sts2.Core.Models.Relics.OrangeDough), "Named ColorlessCardPool")]
    public void ARollOfDistinctCardsGivesNoMoreThanItsPoolKeeps(string model, string pool)
    {
        // Decision #689: GetDistinctForCombat's TakeRandom(count) gives no more cards than its pool holds, so Spectrum Shift's, Hello World's and Orange Dough's
        // rolls are made up to their pool (UpToPool): their count where the pool's fewest cards in any run hold it. Hello World's rarity filter is read
        // (c.Rarity == Common), so its pool is every character's commons and its fewest cards are told: each character keeps at least that many in every run.
        GameModels.EnsureLoaded();
        var read = Assert.IsType<ReadModel>(SimModels.Get(model));
        var made = Assert.Single(read.Spec.Hooks.SelectMany(hook => hook.Steps).OfType<MakeRandomInHandStep>());
        Assert.True(made.UpToPool);
        Assert.Equal(pool, made.Pool);
        var cards = Assert.IsType<SimCardPool>(made.Cards?.Value);
        Assert.InRange(cards.Least, 2, cards.Cards.Count);
        if (model != nameof(MegaCrit.Sts2.Core.Models.Powers.HelloWorldPower)) return;
        Assert.All(cards.Cards, card => Assert.Equal(MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Common, ModelDb.AllCards.First(each => each.GetType().Name == card.Name).Rarity));
        foreach (var character in ModelDb.AllCharacters)
        {
            var commons = MegaCrit.Sts2.Core.Factories.CardFactory.FilterForCombat(character.CardPool.GetUnlockedCards(MegaCrit.Sts2.Core.Unlocks.UnlockState.none,
                MegaCrit.Sts2.Core.Entities.Cards.CardMultiplayerConstraint.SingleplayerOnly)).Count(card => card.Rarity == MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Common);
            Assert.True(commons >= cards.Least, $"{character.GetType().Name}: {commons} commons in every run, fewer than {cards.Least}");
        }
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
