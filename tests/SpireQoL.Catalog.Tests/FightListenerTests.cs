using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The fight's own listeners of Hook.AfterCreatureAddedToCombat (decision #695): the models CombatState tells after every creature's, on no creature (the
/// run's modifiers; a Dread act's dominion, beta only), read from their code as the powers they give an enemy joining the fight (SimAdapter.
/// FightListenerPowers), or not read, where what follows a creature joining stays unknown (SimSpawn.JoinUnread).
/// </summary>
public class FightListenerTests
{
    private static Type? GameType(string fullName) => typeof(AbstractModel).Assembly.GetType(fullName);

    private const string Dominions = "MegaCrit.Sts2.Core.Models.Dread.Dominions.";

    /// <summary>
    /// Each dominion's AfterCreatureAddedToCombat is DominionModel's (creature.Side == Player returns; else its own AfterEnemiesEnteredCombat of the creature,
    /// a virtual its class overrides or not), Vantom's its own (the base's, then Slippery 1): read with the call dispatched to the override. Murderous's
    /// is its own (Strength 3 on an enemy). Waterfall Giant's filters out a Minion and sets Explosive by the encounter (decision #701): its own test below.
    /// </summary>
    [Fact]
    public void TheDominionsAndMurderousAreReadAsThePowersTheyGiveAnEnemyJoining()
    {
        GameModels.EnsureLoaded();
        var murderous = GameType("MegaCrit.Sts2.Core.Models.Modifiers.Murderous")!;
        Assert.Equal(new[] { (PowerId.Strength, 3) }, Given(murderous));
        if (GameType(Dominions + "KaiserCrabDominion") == null) return; // main: no Dread
        Assert.Equal(new[] { (PowerId.Plating, 7) }, Given(GameType(Dominions + "KaiserCrabDominion")!));
        Assert.Equal(new[] { (PowerId.Strength, 3) }, Given(GameType(Dominions + "TestSubjectDominion")!));
        Assert.Equal(new[] { (PowerId.Ritual, 1) }, Given(GameType(Dominions + "CeremonialBeastDominion")!));
        Assert.Equal(new[] { (PowerId.Slippery, 1) }, Given(GameType(Dominions + "VantomDominion")!));
        foreach (var none in new[] { "AeonglassDominion", "InsatiableDominion", "KinDominion", "KnowledgeDemonDominion", "LagavulinMatriarchDominion", "QueenDominion", "SoulFyshDominion" })
            Assert.Empty(Given(GameType(Dominions + none)!)!);
    }

    /// <summary>
    /// Waterfall Giant's dominion (decision #701): Explosive on an enemy joining unless it has Minion as the hook runs (its Where over a list of one), on the
    /// room the fight is in being a CombatRoom, of GetExplosiveAmount's number of its encounter, worked out on the board: 3 with more than one monster
    /// slotted, else 4 in a weak fight, 7 in an elite one, 5 otherwise.
    /// </summary>
    [Fact]
    public void WaterfallGiantsDominionGivesExplosiveByItsEncounterToAnEnemyJoiningThatIsntAMinion()
    {
        GameModels.EnsureLoaded();
        if (GameType(Dominions + "WaterfallGiantDominion") is not { } waterfall) return; // main: no Dread
        var rule = Assert.Single(SimAdapter.FightListenerRules(waterfall)!);
        Assert.Equal(PowerId.Explosive, rule.Power);
        Assert.Equal(PowerId.Minion, rule.Without);
        Assert.IsType<HookField>(rule.Amount);
        Assert.Single(rule.OnBoard);
        var dominion = (AbstractModel)typeof(ModelDb).GetMethod(nameof(ModelDb.GetById))!.MakeGenericMethod(typeof(AbstractModel))
            .Invoke(null, new object[] { typeof(ModelDb).GetMethod(nameof(ModelDb.GetId), Type.EmptyTypes)!.MakeGenericMethod(waterfall).Invoke(null, null)! })!;
        Assert.Equal(3, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.CultistsNormal>(dominion));
        Assert.Equal(4, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.ShrinkerBeetleWeak>(dominion));
        Assert.Equal(7, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.ByrdonisElite>(dominion));
        Assert.Equal(5, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.FrogKnightNormal>(dominion));
    }

    /// <summary>
    /// The same shapes on a stand-in (decision #701: FilteredFortitude, a modifier written for the tests): a list of one filtered by a power, a ?. chain on
    /// its first creature to the room the fight is in, and an own method's number of its encounter, kept in a local on each way, read as Strength unless
    /// Minion, 2 in an elite fight, 3 in a weak one, else 1.
    /// </summary>
    [Fact]
    public void AFilteredListOfOneAndANumberOfTheFightsRoomAreReadOnAStandIn()
    {
        GameModels.EnsureLoaded();
        var rule = Assert.Single(SimAdapter.FightListenerRules(typeof(MegaCrit.TestRelics.FilteredFortitude))!);
        Assert.Equal(PowerId.Strength, rule.Power);
        Assert.Equal(PowerId.Minion, rule.Without);
        // Never made through its constructor (an AbstractModel's maps itself into ModelDb): the board reads its class alone.
        var modifier = (AbstractModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MegaCrit.TestRelics.FilteredFortitude));
        Assert.Equal(1, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.CultistsNormal>(modifier));
        Assert.Equal(3, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.ShrinkerBeetleWeak>(modifier));
        Assert.Equal(2, AmountIn<MegaCrit.Sts2.Core.Models.Encounters.ByrdonisElite>(modifier));
    }

    /// <summary>
    /// What a fight listener's rule gives an enemy joining in a fight of <typeparamref name="TEncounter"/>'s room (its monsters generated, the room pushed on
    /// the run): its amount, 0 where its tests of the room don't hold; null where the board can't tell.
    /// </summary>
    private static int? AmountIn<TEncounter>(AbstractModel listener) where TEncounter : EncounterModel
    {
        var fight = new GameFight();
        var encounter = (EncounterModel)ModelDb.Encounter<TEncounter>().ToMutable();
        encounter.GenerateMonstersWithSlots(fight.Run);
        fight.Run.PushRoom(new MegaCrit.Sts2.Core.Rooms.CombatRoom(encounter, fight.Run));
        return SimAdapter.FightListenerPowersOn(listener, fight.Combat) is { } given ? given.Sum(power => power.Amount) : null;
    }

    /// <summary>
    /// A relic's tests of the room its run is in (decision #877): Tormentous Collar's base.Owner.RunState.CurrentRoom and Booming Conch's
    /// combatState.RunState.CurrentRoom (asked through its owner's run, the fight's), each there and its RoomType Elite or not, decided on the board as the
    /// adapter reads it (SimReaders.Fields): 1 or 0, never undecided, in an elite fight and a normal one.
    /// </summary>
    [Fact]
    public void ARelicsTestsOfItsRunsRoomAreDecidedOnTheBoard()
    {
        GameModels.EnsureLoaded();
        foreach (var elite in new[] { true, false })
        {
            var fight = new GameFight();
            var encounter = elite ? (EncounterModel)ModelDb.Encounter<MegaCrit.Sts2.Core.Models.Encounters.ByrdonisElite>().ToMutable()
                : (EncounterModel)ModelDb.Encounter<MegaCrit.Sts2.Core.Models.Encounters.CultistsNormal>().ToMutable();
            encounter.GenerateMonstersWithSlots(fight.Run);
            fight.Run.PushRoom(new MegaCrit.Sts2.Core.Rooms.CombatRoom(encounter, fight.Run));
            var relics = new RelicModel[]
            {
                ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.TormentousCollar>().ToMutable(), ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.BoomingConch>().ToMutable(),
            };
            foreach (var relic in relics) fight.Me.AddRelicInternal(relic);
            var fields = SimReaders.Fields(relics);
            foreach (var relic in relics)
            {
                var read = Assert.IsType<ReadModel>(SimModels.Get(relic.GetType().Name));
                var boardTests = read.OwnFields.Where(own => own.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal)).ToList();
                Assert.Equal(2, boardTests.Count);
                foreach (var (field, key) in boardTests)
                    Assert.True(fields[key] == (field.EndsWith("!= Elite", StringComparison.Ordinal) && elite ? 0 : 1), $"{relic.GetType().Name} {field}: {fields[key]}");
            }
        }
    }

    /// <summary>
    /// The call's dispatch is found by name and parameters, so a branch's assembly read from its file (a MetadataLoadContext, which can't answer
    /// GetBaseDefinition) reads it too: Vantom's dominion's base call (DominionModel's, whose AfterEnemiesEnteredCombat it doesn't override) then its Slippery.
    /// </summary>
    [Fact]
    public void ADispatchedCallReadsOnABranchsAssemblyFile()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var vantom = code.Assembly.GetTypes().First(type => type.Name == "VantomDominion");
        var program = ProgramReader.Read(vantom, code.Read, nameof(AbstractModel.AfterCreatureAddedToCombat));
        Assert.Equal(new[] { "PowerCmd.Apply" }, program.All().OfType<CommandStep>().Select(step => step.Command.FullName));
    }

    /// <summary>
    /// A dominion's templates (decision #698) aren't hooks of the game's own: AfterEnemiesEnteredCombat is read inside the hook that calls it, AfterPlayersEnteredCombat
    /// acts before the fight. Neither is listed as a hook the simulator runs no read model of.
    /// </summary>
    [Fact]
    public void ADominionsTemplatesAreReadWhereTheyreCalledNotAsHooksOfTheirOwn()
    {
        GameModels.EnsureLoaded();
        if (GameType(Dominions + "KaiserCrabDominion") == null) return; // main: no Dread
        foreach (var (dominion, template) in new[] { ("KaiserCrabDominion", "AfterEnemiesEnteredCombat"), ("SoulFyshDominion", "AfterPlayersEnteredCombat") })
        {
            var reading = Assert.Single(HookReader.Read(GameType(Dominions + dominion)!, RuntimeCode.Read).Hooks, hook => hook.Hook == template);
            Assert.Null(reading.Gap);
            Assert.NotNull(reading.NotRun);
        }
    }

    private static (PowerId, int)[]? Given(Type type) =>
        SimAdapter.FightListenerRules(type)?.Select(rule => (rule.Power, (int)Assert.IsType<HookConstant>(rule.Amount).Value)).ToArray();

    /// <summary>
    /// Every class of the game's that CombatState tells as the fight's own listener (any model but a creature's, a card's or a potion's) and that overrides
    /// AfterCreatureAddedToCombat is read as the powers it gives an enemy joining, or reviewed here with why it isn't: a new dominion or modifier fails until
    /// one or the other.
    /// </summary>
    [Fact]
    public void EveryFightListenerOfACreatureJoiningIsReadOrReviewed()
    {
        GameModels.EnsureLoaded();
        var creatureKinds = new[] { typeof(PowerModel), typeof(RelicModel), typeof(CardModel), typeof(OrbModel), typeof(MonsterModel), typeof(AfflictionModel), typeof(EnchantmentModel), typeof(PotionModel) };
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in CoverageLedgerTypes())
        {
            if (creatureKinds.Any(kind => kind.IsAssignableFrom(type))) continue;
            if (type.GetMethod(nameof(AbstractModel.AfterCreatureAddedToCombat)) is not { } method || method.DeclaringType == typeof(AbstractModel)) continue;
            if (SimAdapter.FightListenerRules(type) == null) found.Add(type.Name);
        }
        Assert.Equal(UnreadReviewed.Keys.Order(StringComparer.Ordinal), found);
    }

    private static IEnumerable<Type> CoverageLedgerTypes() =>
        typeof(AbstractModel).Assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true, IsNested: false } && typeof(AbstractModel).IsAssignableFrom(type));

    /// <summary>The fight listeners whose AfterCreatureAddedToCombat isn't read, each with why (a creature joining is unknown wherever one is in the fight).</summary>
    private static readonly Dictionary<string, string> UnreadReviewed = new(StringComparer.Ordinal);
}
