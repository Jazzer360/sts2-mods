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
    /// is its own (Strength 3 on an enemy). Waterfall Giant's filters out a Minion and sets Explosive by the encounter: not read.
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
        Assert.Null(SimAdapter.FightListenerPowers(GameType(Dominions + "WaterfallGiantDominion")!));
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
        SimAdapter.FightListenerPowers(type)?.Items.Select(entry => (entry.Name, entry.Amount)).ToArray();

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
            if (SimAdapter.FightListenerPowers(type) == null) found.Add(type.Name);
        }
        Assert.Equal(UnreadReviewed.Keys.Where(name => GameType(Dominions + name) != null || name != "WaterfallGiantDominion").Order(StringComparer.Ordinal), found);
    }

    private static IEnumerable<Type> CoverageLedgerTypes() =>
        typeof(AbstractModel).Assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true, IsNested: false } && typeof(AbstractModel).IsAssignableFrom(type));

    /// <summary>The fight listeners whose AfterCreatureAddedToCombat isn't read, each with why (a creature joining is unknown wherever one is in the fight).</summary>
    private static readonly Dictionary<string, string> UnreadReviewed = new(StringComparer.Ordinal)
    {
        ["WaterfallGiantDominion"] = "Explosive on an enemy joining that has no Minion yet (its own Minion lands before the hook; a move's Minion after it), of an amount by its encounter's slots, weakness and room type: a filter over the joining creature and a value of the encounter the reader doesn't read (TRACKER §21)",
    };
}
