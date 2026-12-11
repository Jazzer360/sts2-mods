using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Runs;
using SpireQoL.Features;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Run Reminders reads which cards an event option can give from its program (docs/CARD_ODDS.md, decisions #353, #357): each reward's pools, filter,
/// odds and count from its step's values. Read against every event and relic in the installed game: rewards whose pool isn't in their code are the
/// reviewed ones, the known filters are found, and the code makes no reward the program doesn't hold but the reviewed ones.
/// </summary>
[Collection(GameFightCollection.Name)]
public class OptionCardsTests
{
    private static IEnumerable<Type> Events() => typeof(EventModel).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && !type.IsNested && typeof(EventModel).IsAssignableFrom(type) && type.Namespace?.EndsWith(".Mocks", StringComparison.Ordinal) != true);

    private static Dictionary<string, Type> Relics() => typeof(RelicModel).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(RelicModel).IsAssignableFrom(type)).ToDictionary(type => type.Name);

    /// <summary>The card readings of every option of an event (a relic: its obtaining's).</summary>
    private static List<RunReminders.OptionCards> Read(Type model)
    {
        GameModels.EnsureLoaded();
        if (typeof(RelicModel).IsAssignableFrom(model)) return new List<RunReminders.OptionCards> { RunReminders.CardsFrom(OptionReader.Game.ReadObtained(model)) };
        return OptionReader.Game.Options(model).Select(option => RunReminders.CardsFrom(OptionReader.Game.Read(option.Handler, option.Relic))).ToList();
    }

    private static (int Fixed, int Rewards, int Filters, bool Transform, int PoolFromOption, int OtherCharacterPools) Summary(Type model) =>
        Read(model).Select(cards => cards.Summary).Aggregate((0, 0, 0, false, 0, 0), (sum, each) =>
            (sum.Item1 + each.Fixed, sum.Item2 + each.Rewards, sum.Item3 + each.Filters, sum.Item4 || each.Transform, sum.Item5 + each.PoolFromOption, sum.Item6 + each.OtherCharacterPools));

    private static List<(string Maker, string Count, string Loop)> RewardsRead(Type model) => Read(model).SelectMany(cards => cards.RewardsRead).ToList();

    [Fact]
    public void OnlyReviewedEventsTakeTheirPoolFromTheOption()
    {
        // A reward with a pool its code is given (not one it names) takes the CardPoolModel the option's delegate holds. That's how Colorful
        // Philosophers passes each character's pool; a new event doing it needs a look (does its delegate hold the pool?).
        var reviewed = new[] { "ColorfulPhilosophers" };
        var found = Events().Where(type => Summary(type).PoolFromOption > 0).Select(type => type.Name).OrderBy(name => name).ToList();
        Assert.Equal(reviewed, found);
    }

    /// <summary>
    /// Options and relics whose code makes a CardCreationOptions the program holds no step for (decision #357), and why: their cards are unknown (the
    /// relics keep their icons) rather than a list that misses some.
    /// </summary>
    private static readonly Dictionary<string, string> UnreadReviewed = new()
    {
        // None today: Scroll Boxes' bundles are read from its helper's program (decision #624).
    };

    [Fact]
    public void TheProgramHoldsEveryRewardTheCodeMakes()
    {
        // The code read as before (every CardCreationOptions its factory or constructor makes) is the check on the program's rewards: a reward made a new
        // way (into a list, through a helper the reader doesn't follow) shows here, not as a card list that misses its cards.
        GameModels.EnsureLoaded();
        var unread = new List<string>();
        foreach (var eventType in Events())
            foreach (var (handler, relic) in OptionReader.Game.Options(eventType))
                if (RunReminders.CardsFrom(OptionReader.Game.Read(handler, relic)).RewardsUnread && !(relic != null && UnreadReviewed.ContainsKey(relic.Name)))
                    unread.Add(eventType.Name + "." + handler.Name + (relic != null ? " [" + relic.Name + "]" : ""));
        foreach (var (name, relic) in Relics())
            if (relic.GetMethod("AfterObtained", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) != null
                && RunReminders.CardsFrom(OptionReader.Game.ReadObtained(relic)).RewardsUnread != UnreadReviewed.ContainsKey(name))
                unread.Add("relic " + name + (UnreadReviewed.ContainsKey(name) ? ": reviewed, but the program holds its rewards now (take it out)" : ""));
        Assert.True(unread.Count == 0, "the code makes card rewards the program doesn't hold:\n" + string.Join("\n", unread));
    }

    [Fact]
    public void KnownEventsAreReadAsTheyAre()
    {
        var byName = Events().ToDictionary(type => type.Name);
        // Study (Powers) and Touch Core (a cost filter): two rewards from your pool, each with its filter.
        var automaton = Summary(byName["InfestedAutomaton"]);
        Assert.Equal(2, automaton.Rewards);
        Assert.Equal(2, automaton.Filters);
        // Gorge: commons from your pool.
        Assert.True(Summary(byName["RoomFullOfCheese"]).Filters >= 1);
        // Colorful Philosophers: a common, an uncommon and a rare reward from the pool the option passes in (each filter given to the options' constructor).
        var philosophers = Summary(byName["ColorfulPhilosophers"]);
        Assert.Equal(3, philosophers.Rewards);
        Assert.Equal(3, philosophers.Filters);
        // Wuppy in Trouble: an Injury, a fixed card.
        Assert.True(Summary(byName["WuppyInTrouble"]).Fixed >= 1);
        // Some event transforms a card at random.
        Assert.Contains(Events(), type => Summary(type).Transform);
    }

    [Fact]
    public void RewardCountsAndOddsAreRead()
    {
        // What the odds need: how each reward's options are built and how many cards it offers, read from the program's values.
        var byName = Events().ToDictionary(type => type.Name);
        var relics = Relics();
        var uniform = "new:" + (int)MegaCrit.Sts2.Core.Runs.CardRarityOddsType.Uniform;
        Assert.Equal(new[] { (uniform, "Cards", ""), (uniform, "Cards", ""), (uniform, "Cards", "") }, RewardsRead(byName["ColorfulPhilosophers"]));
        Assert.All(RewardsRead(byName["InfestedAutomaton"]), makerCount => Assert.Equal(("ForNonCombatWithDefaultOdds", "1", ""), makerCount));
        Assert.Equal(new[] { ("ForNonCombatWithUniformOdds", "8", "") }, RewardsRead(byName["RoomFullOfCheese"]));
        Assert.All(RewardsRead(relics["SeaGlass"]), makerCount => Assert.Equal(("ForNonCombatWithUniformOdds", "Cards/3", ""), makerCount));
        // Glass Eye: one reward in a loop over its rarities, a pass per value, the rarities read from the program (decision #638: the compiler's for over
        // the array, its bound [2, 2, 3, 3, 4].Length(); failing when the card reading took only a foreach's items and the IL walk's arrays were gone).
        Assert.Equal(new[] { ("ForNonCombatWithUniformOdds", "3", "Common,Common,Uncommon,Uncommon,Rare") }, RewardsRead(relics["GlassEye"]));
    }

    /// <summary>
    /// Kaleidoscope's rewards (decision #619): each card is CreateForReward(owner, 1, new CardCreationOptions([pool], ...)) in a foreach over a roll's pick of
    /// three of the other characters' pools (Take(StableShuffle(CharacterCardPools.Where(p => p != your pool)), 3)), added to the list each CardReward is made
    /// from. Read as a reward per pool any pick could hold: its cards are every card a reward from another character's pool can offer, none of yours; which
    /// pools come up is the roll's, so the odds and the Inspect groups stay unknown.
    /// </summary>
    [Fact]
    public void KaleidoscopesCardsAreEveryOtherCharactersRewardCards()
    {
        var kaleidoscope = Relics()["Kaleidoscope"];
        var regular = "new:" + (int)MegaCrit.Sts2.Core.Runs.CardRarityOddsType.RegularEncounter;
        var read = Assert.Single(RewardsRead(kaleidoscope));
        Assert.Equal((regular, "1"), (read.Maker, read.Count));
        Assert.StartsWith("a pool a roll picks of ", read.Loop, StringComparison.Ordinal);
        var me = OptionCardsSnapshotTests.Ironclad();
        var cards = RunReminders.CardsFrom(OptionReader.Game.ReadObtained(kaleidoscope))
            .For(target: null, ModelDb.AllRelics.First(relic => relic.GetType() == kaleidoscope), Array.Empty<object>());
        Assert.False(cards.RewardsUnread);
        var candidates = cards.Candidates(me);
        Assert.NotNull(candidates);
        var others = me.UnlockState.CharacterCardPools.Where(pool => pool != me.Character.CardPool).ToList();
        Assert.NotEmpty(others);
        Assert.DoesNotContain(candidates!, card => card.Pool == me.Character.CardPool);
        foreach (var pool in others) Assert.Contains(candidates!, card => card.Pool == pool);
        Assert.Null(cards.Chance(me, card => card.Type == MegaCrit.Sts2.Core.Entities.Cards.CardType.Attack));
        Assert.Null(cards.Groups(me));
    }

    /// <summary>
    /// Scroll Boxes' bundles (decision #624): AfterObtained loops over GenerateRandomBundles(Owner, rng), a static helper of its own whose program is read
    /// for the option: each bundle's cards drawn (rng.NextItem) from the possible cards of two ForNonCombatWithUniformOdds options over your pool (its commons,
    /// its uncommons, through Hook.ModifyCardRewardCreationOptions), and three Claws on a condition (your character is the Defect, and a 1% roll). The
    /// cards are every card a bundle could hold for your character, Claw only for the Defect; which ones a roll picks is never read, so the odds and the
    /// Inspect groups stay unknown (and a card no bundle can hold is a sure no).
    /// </summary>
    [Fact]
    public void ScrollBoxesCardsAreItsBundlesCardsForYourCharacter()
    {
        var scrollBoxes = Relics()["ScrollBoxes"];
        var uniform = "ForNonCombatWithUniformOdds";
        Assert.Equal(new[] { (uniform, "?", ""), (uniform, "?", "") }, RewardsRead(scrollBoxes));
        var cards = RunReminders.CardsFrom(OptionReader.Game.ReadObtained(scrollBoxes))
            .For(target: null, ModelDb.AllRelics.First(relic => relic.GetType() == scrollBoxes), Array.Empty<object>());
        Assert.False(cards.RewardsUnread);
        var ironclad = OptionCardsSnapshotTests.Ironclad();
        var candidates = cards.Candidates(ironclad);
        Assert.NotNull(candidates);
        var pool = ironclad.Character.CardPool.GetUnlockedCards(ironclad.UnlockState, ironclad.RunState.CardMultiplayerConstraint).ToList();
        var bundled = pool.Where(card => card.Rarity is CardRarity.Common or CardRarity.Uncommon).ToList();
        Assert.Equal(bundled.Select(card => card.Id).OrderBy(id => id.ToString()), candidates!.Select(card => card.Id).OrderBy(id => id.ToString()));
        Assert.DoesNotContain(candidates!, card => card is Claw);
        // An Attack can come, how likely isn't read; a Rare never comes.
        Assert.Null(cards.Chance(ironclad, card => card.Type == CardType.Attack));
        Assert.Equal((0d, 0d), cards.Chance(ironclad, card => card.Rarity == CardRarity.Rare));
        Assert.Null(cards.Groups(ironclad));
        // The Defect: the Claws can come too, never surely (a roll's).
        var defect = OptionCardsSnapshotTests.Ironclad();
        typeof(Player).GetField("<Character>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(defect, ModelDb.Character<Defect>());
        var defectCards = cards.Candidates(defect);
        Assert.NotNull(defectCards);
        Assert.Contains(defectCards!, card => card is Claw);
        Assert.DoesNotContain(defectCards!, card => card.Pool == ironclad.Character.CardPool);
        Assert.Null(cards.Chance(defect, card => card is Claw));
    }

    /// <summary>
    /// Large Capsule's Strike and Defend (decision #775): GetStrikeForCharacter returns First(character.CardPool.AllCards, c =&gt; c.Rarity == Basic &amp;&amp;
    /// c.Tags.Contains(Strike)), the Defend the same, so the cards it gives are your character's Basic Strike and Defend, certain, and no other card of
    /// your pool; its test-mode way (the test character's Ironclad cards) is no player's. Failing when a First of a pool was read as the pool, or the
    /// test-mode way as cards it gives.
    /// </summary>
    [Fact]
    public void LargeCapsuleGivesYourCharactersBasicStrikeAndDefend()
    {
        var capsule = Relics()["LargeCapsule"];
        var cards = RunReminders.CardsFrom(OptionReader.Game.ReadObtained(capsule))
            .For(target: null, ModelDb.AllRelics.First(relic => relic.GetType() == capsule), Array.Empty<object>());
        foreach (var character in new CharacterModel[] { ModelDb.Character<Ironclad>(), ModelDb.Character<Silent>(), ModelDb.Character<Defect>(), ModelDb.Character<Necrobinder>(), ModelDb.Character<Regent>() })
        {
            var me = OptionCardsSnapshotTests.Ironclad();
            typeof(Player).GetField("<Character>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(me, character);
            var basics = character.CardPool.AllCards.Where(card => card.Rarity == CardRarity.Basic && (card.Tags.Contains(CardTag.Strike) || card.Tags.Contains(CardTag.Defend)))
                .GroupBy(card => card.Tags.Contains(CardTag.Strike)).Select(group => group.First()).ToList();
            Assert.Equal(2, basics.Count);
            var candidates = cards.Candidates(me);
            Assert.NotNull(candidates);
            Assert.Equal(basics.Select(card => card.Id).OrderBy(id => id.ToString()), candidates!.Select(card => card.Id).OrderBy(id => id.ToString()));
            Assert.Equal((1d, 1d), cards.Chance(me, card => card.Tags.Contains(CardTag.Strike)));
            Assert.Equal((0d, 0d), cards.Chance(me, card => card.Rarity == CardRarity.Rare));
        }
    }

    /// <summary>
    /// Archaic Tooth's cards (decision #775): it transforms the starter card TranscendenceUpgrades is keyed by into the card it holds for it
    /// (TryGetValue's out value), Doubt where none is; the keys are only looked up (ContainsKey, TryGetValue's test), so they're no card it gives.
    /// </summary>
    [Fact]
    public void ArchaicToothGivesItsDictionarysValuesNotItsKeys()
    {
        var tooth = Relics()["ArchaicTooth"];
        var cards = RunReminders.CardsFrom(OptionReader.Game.ReadObtained(tooth))
            .For(target: null, ModelDb.AllRelics.First(relic => relic.GetType() == tooth), Array.Empty<object>());
        var upgrades = (System.Collections.IDictionary)tooth.GetProperty("TranscendenceUpgrades", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var keys = upgrades.Keys.Cast<ModelId>().ToList();
        var values = upgrades.Values.Cast<CardModel>().Select(card => card.Id).Append(ModelDb.Card<Doubt>().Id).ToList();
        var candidates = cards.Candidates(OptionCardsSnapshotTests.Ironclad());
        Assert.NotNull(candidates);
        Assert.Equal(values.OrderBy(id => id.ToString()), candidates!.Select(card => card.Id).OrderBy(id => id.ToString()));
        Assert.DoesNotContain(candidates!, card => keys.Contains(card.Id));
    }

    /// <summary>
    /// What a card reward can offer (decision #625), read from CardFactory.CreateForReward: with uniform odds, its filter's cards (no Basic, no Ancient); with a
    /// rarity roll, the rarities the roll lands on and its wrapping reaches (Common, Uncommon, Rare). Card candidates keep only those (Brain Leech's Share
    /// Knowledge, a regular reward from your pool, listed your Basic cards).
    /// </summary>
    [Fact]
    public void ARewardOffersOnlyTheCardsItsOddsCanPick()
    {
        GameModels.EnsureLoaded();
        CardModel OfRarity(CardRarity rarity) => ModelDb.AllCards.First(card => card.Rarity == rarity);
        var uniform = CardRarityOddsType.Uniform;
        var regular = CardRarityOddsType.RegularEncounter;
        foreach (var rarity in new[] { CardRarity.Common, CardRarity.Uncommon, CardRarity.Rare })
        {
            Assert.True(RunReminders.OptionCards.Offered(OfRarity(rarity), uniform), rarity + " uniform");
            Assert.True(RunReminders.OptionCards.Offered(OfRarity(rarity), regular), rarity + " regular");
            Assert.True(RunReminders.OptionCards.Offered(OfRarity(rarity), CardRarityOddsType.BossEncounter), rarity + " boss");
        }
        foreach (var rarity in new[] { CardRarity.Basic, CardRarity.Ancient })
        {
            Assert.False(RunReminders.OptionCards.Offered(OfRarity(rarity), uniform), rarity + " uniform");
            Assert.False(RunReminders.OptionCards.Offered(OfRarity(rarity), regular), rarity + " regular");
        }
        // Uniform odds keep what their filter keeps (an Event card); a roll only lands on Common, Uncommon or Rare.
        Assert.True(RunReminders.OptionCards.Offered(OfRarity(CardRarity.Event), uniform));
        Assert.False(RunReminders.OptionCards.Offered(OfRarity(CardRarity.Event), regular));
        var share = Events().Single(type => type.Name == "BrainLeech");
        var option = OptionReader.Game.Options(share).Single(each => each.Handler.Name == "ShareKnowledge");
        var me = OptionCardsSnapshotTests.Ironclad();
        var candidates = RunReminders.CardsFrom(OptionReader.Game.Read(option.Handler, option.Relic)).For(target: null, relic: null, Array.Empty<object>()).Candidates(me);
        Assert.NotNull(candidates);
        Assert.DoesNotContain(candidates!, card => card.Rarity is CardRarity.Basic or CardRarity.Ancient);
    }

    [Fact]
    public void ChangesToCardsAreRead()
    {
        var relics = Relics();
        // Tezcatara's Nutritious Soup enchants your Strikes with Tezcatara's Ember (Mystic Lighter).
        Assert.Equal("TezcatarasEmber", Read(relics["NutritiousSoup"])[0].ChangesRead.Enchantments);
        // Astrolabe upgrades the cards it transforms into: the eggs have nothing to do, Miniature Cannon applies.
        var astrolabe = Read(relics["Astrolabe"])[0].ChangesRead;
        Assert.True(astrolabe.GivesUpgraded);
        Assert.False(astrolabe.UpgradesDeck);
        // Dusty Tome upgrades the card it makes (the one its hover tip shows), not a card of yours.
        var tome = Read(relics["DustyTome"])[0].ChangesRead;
        Assert.True(tome.GivesUpgraded);
        Assert.False(tome.UpgradesDeck);
        // Inspect lists a transform's pool only when you pick the card: Astrolabe yes, Pandora's Box (all Strikes and Defends) no.
        Assert.True(Read(relics["Astrolabe"])[0].PicksTransform);
        Assert.False(Read(relics["PandorasBox"])[0].PicksTransform);
    }

    [Fact]
    public void AnUpgradeOfYourCardsReachesOnlyTheCardsItTakes()
    {
        // Miniature Cannon on an option that upgrades your cards (decision #358): War Paint upgrades your Skills (its code's c.Type == Skill), so it never
        // reaches the Strikes and the Bash of a new Ironclad; Whetstone upgrades your Attacks; a pick from your deck (Aroma of Chaos) takes any upgradable card.
        GameModels.EnsureLoaded();
        var me = OptionCardsSnapshotTests.Ironclad();
        var cannon = SpireQoL.Data.CardAffinity.For("MiniatureCannon")!;
        var relics = Relics();
        var warPaint = Read(relics["WarPaint"])[0];
        Assert.Contains(warPaint.UpgradeTakes, take => take.Contains("Skill", StringComparison.Ordinal));
        Assert.False(warPaint.ChangeReaches(me, cannon));
        Assert.True(Read(relics["Whetstone"])[0].ChangeReaches(me, cannon));
        var aroma = RunReminders.CardsFrom(OptionReader.Game.Read(OptionReader.Game.Options(Events().Single(type => type.Name == "AromaOfChaos"))
            .Single(option => option.Handler.Name == "MaintainControl").Handler));
        Assert.Equal(new[] { "any" }, aroma.UpgradeTakes);
        Assert.True(aroma.ChangeReaches(me, cannon));
    }

    [Fact]
    public void AncientRelicsAreReadAsTheyAre()
    {
        // An ancient's relic option is read through its AfterObtained (and the lambdas it uses).
        var relics = Relics();
        // Pandora's Box: your Strikes and Defends transformed at random (CreateRandomCardForTransform in a lambda).
        Assert.True(Summary(relics["PandorasBox"]).Transform);
        // Sea Glass: commons, uncommons and rares of another character's pool (its own Character, not yours).
        var seaGlass = Summary(relics["SeaGlass"]);
        Assert.Equal(3, seaGlass.Rewards);
        Assert.Equal(3, seaGlass.OtherCharacterPools);
        // Glass Eye: a reward per rarity from your pool, the rarity a loop's value its filter reads.
        var glassEye = Summary(relics["GlassEye"]);
        Assert.True(glassEye.Rewards >= 1);
        Assert.Equal(0, glassEye.OtherCharacterPools);
    }
}
