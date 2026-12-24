using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card made into the fight is afflicted as it enters it (decision #739): CardPileCmd.Add of a card in no pile into a combat pile runs
/// Hook.AfterCardEnteredCombat, and a listener whose hook only afflicts the entering card (HexPower's Hexed, GalvanicPower's Galvanized, VitalSparkPower's
/// Tainted...) afflicts it where its tests hold. The adapter builds each made card's profile as it enters (SimAdapter.AsItEntersTheFight), its tests read
/// from the listener's code (HookReader.EnteringAfflictionOf) and CardCmd.Afflict's own asked of the affliction (CanAfflict), so a Shiv Blade Dance
/// makes with Hex on you is Ethereal through Hex's pass, and exhausts as your turn ends.
/// </summary>
[Collection(GameFightCollection.Name)]
public class EnteringAfflictionTests
{
    public static TheoryData<string> Branches() => new() { "beta", "main" };

    /// <summary>
    /// Listeners whose AfterCardEnteredCombat afflicts the entering card with a test the reading doesn't follow, and why the made card is left unread
    /// there (SimDrawCard.Unread). Each must give an affliction no keyword pass reads (only what a pick of the card asks is unknown, not its Ethereal).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> UnreadReviewed = new Dictionary<string, string>
    {
        [nameof(SmoggyPower)] = "its test asks the fight's log whether its owner played a Skill this turn; a Skill of yours made into the fight with it on is unread for a pick of it (Smog only keeps a card from auto-playing: ShouldPlay)",
    };

    [Fact]
    public void AShivMadeWithHexOnYouIsEtherealThroughHexsPass()
    {
        // Hex on you from an enemy; Blade Dance in hand. Each Shiv it makes enters the fight Hexed, so Ethereal through Hex's keyword pass: it joins your
        // hand as one that exhausts as your turn ends (Fading), held by its facts for the pass to be asked again then (KeywordFading).
        var fight = new GameFight();
        fight.Me.PlayerCombatState!.Energy = 3;
        var enemy = fight.Combat.CreateCreature(ModelDb.Monster<Seapunk>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(enemy);
        var hex = (HexPower)ModelDb.Power<HexPower>().ToMutable();
        hex.ApplyInternal(fight.Me.Creature, amount: 1);
        hex.Applier = enemy;
        var bladeDance = fight.Add<BladeDance>();
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        Assert.True(start.You.MadeCards!.TryGetValue(nameof(Shiv), out var shiv));
        Assert.True(shiv!.Fading);
        Assert.Equal(SimAffliction.Hexed, shiv.KeywordFading?.Affliction);
        // And a card made with no profile read takes it too (decision #740): Hex afflicts any card of yours with none.
        Assert.Equal(SimAffliction.Hexed, start.You.MadeAfflicted);
        var play = SimAdapter.Play(bladeDance, fight.Me, fight.Combat, ids, targetId: Who.None);
        SimEngine.ApplyPlayTo(start, play, out var branches, out _);
        var branch = Assert.Single(branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(3, branch.You.Fading);
        Assert.Equal(3, branch.You.KeywordFading.Count);
    }

    [Fact]
    public void AShivMadeWithoutHexIsAsBefore()
    {
        // No listener afflicts it: the made profile is the canonical card's, not Ethereal.
        var fight = new GameFight();
        fight.Add<BladeDance>();
        var start = SimAdapter.Build(fight.Me, fight.Combat, out _);
        Assert.True(start.You.MadeCards!.TryGetValue(nameof(Shiv), out var shiv));
        Assert.False(shiv!.Fading);
        Assert.Null(shiv.Unread);
        Assert.Equal(SimAffliction.None, start.You.MadeAfflicted);
    }

    [Fact]
    public void ABasicStrikeMadeIntoTheFightWithGhostSeedIsEthereal()
    {
        // GhostSeed.AfterCardEnteredCombat: a Basic Strike or Defend of its owner's gets Ethereal as it enters (CardCmd.ApplyKeyword of the card), run on a copy
        // (decision #903); any other card, and a clone, stay as they are.
        var fight = new GameFight();
        fight.Me.AddRelicInternal(ModelDb.Relic<GhostSeed>().ToMutable());
        var (strike, unread) = SimAdapter.AsItEntersTheFight(ModelDb.Card<StrikeIronclad>(), fight.Me, fight.Combat);
        Assert.Null(unread);
        Assert.Contains(CardKeyword.Ethereal, strike.Keywords);
        Assert.DoesNotContain(CardKeyword.Ethereal, ModelDb.Card<StrikeIronclad>().Keywords);
        var shiv = ModelDb.Card<Shiv>();
        Assert.Same(shiv, SimAdapter.AsItEntersTheFight(shiv, fight.Me, fight.Combat).Card);
    }

    [Fact]
    public void ASovereignBladeMadeIntoTheFightHasSwordSagesReplays()
    {
        // SwordSagePower.AfterCardEnteredCombat: its amount onto the BaseReplayCount of a Sovereign Blade of its owner's that isn't a clone (decision #903).
        var fight = new GameFight();
        ModelDb.Power<SwordSagePower>().ToMutable().ApplyInternal(fight.Me.Creature, amount: 2);
        var blade = ModelDb.Card<SovereignBlade>();
        var (made, unread) = SimAdapter.AsItEntersTheFight(blade, fight.Me, fight.Combat);
        Assert.Null(unread);
        Assert.Equal(blade.BaseReplayCount + 2, made.BaseReplayCount);
        Assert.Equal(blade.BaseReplayCount, SimAdapter.AsItEntersTheFight(blade, fight.Me, fight.Combat, cloned: true).Card.BaseReplayCount);
    }

    [Fact]
    public void HexsGalvanicsAndVitalSparksTestsAreRead()
    {
        GameModels.EnsureLoaded();
        var hex = HookReader.EnteringAfflictionOf(typeof(HexPower), RuntimeCode.Read)!;
        Assert.Equal("Hexed", hex.Affliction);
        Assert.Empty(hex.UnreadTests);
        Assert.Contains(new EnteringTest(EnteringTestKind.OwnersCard, Holds: true), hex.Tests);
        Assert.Contains(new EnteringTest(EnteringTestKind.NoAffliction, Holds: true), hex.Tests);
        var galvanic = HookReader.EnteringAfflictionOf(typeof(GalvanicPower), RuntimeCode.Read)!;
        Assert.Equal("Galvanized", galvanic.Affliction);
        Assert.Empty(galvanic.UnreadTests);
        Assert.Contains(new EnteringTest(EnteringTestKind.CardType, Holds: true, CardType: nameof(CardType.Power)), galvanic.Tests);
        Assert.DoesNotContain(galvanic.Tests, test => test.Kind == EnteringTestKind.OwnersCard);
        var vitalSpark = HookReader.EnteringAfflictionOf(typeof(VitalSparkPower), RuntimeCode.Read)!;
        Assert.Equal("Tainted", vitalSpark.Affliction);
        Assert.Contains(new EnteringTest(EnteringTestKind.CardType, Holds: true, CardType: nameof(CardType.Skill)), vitalSpark.Tests);
        // Smoggy's question to the fight's log isn't followed: unread beside its read tests.
        var smoggy = HookReader.EnteringAfflictionOf(typeof(SmoggyPower), RuntimeCode.Read)!;
        Assert.NotEmpty(smoggy.UnreadTests);
        Assert.Contains(new EnteringTest(EnteringTestKind.CardType, Holds: true, CardType: nameof(CardType.Skill)), smoggy.Tests);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryAfflictionACardGetsAsItEntersTheFightIsRead(string branch)
    {
        // Every class of the game whose AfterCardEnteredCombat afflicts the card entering the fight: its affliction and tests are read, so a made card's
        // profile has it (SimAdapter.AsItEntersTheFight); one with a test not followed is reviewed here, and gives an affliction no keyword pass reads.
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        var afflicting = new List<string>();
        foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true))
        {
            if (type.GetMethod("AfterCardEnteredCombat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly) == null) continue;
            // Any CardCmd.Afflict in it: the reading must take it whole.
            ModelProgram program;
            try { program = ProgramReader.Read(type, code.Read, "AfterCardEnteredCombat"); }
            catch (InvalidOperationException) { continue; }
            if (!program.All().OfType<CommandStep>().Any(command => command.Command.FullName == "CardCmd.Afflict")) continue;
            afflicting.Add(type.Name);
            var read = HookReader.EnteringAfflictionOf(type, code.Read);
            Assert.True(read != null, $"{branch}: {type.Name}'s AfterCardEnteredCombat afflicts a card, but not as the entering-card reading takes it");
            Assert.NotEmpty(read!.Affliction);
            Assert.True(read.UnreadTests.Count == 0 || UnreadReviewed.ContainsKey(type.Name),
                $"{branch}: {type.Name}'s test of the entering card isn't read ({string.Join(", ", read.UnreadTests)}): follow it, or review why the card is left unread");
            if (read.UnreadTests.Count > 0)
                Assert.False(KeywordPassAsks(code, read.Affliction), $"{branch}: {type.Name} is reviewed as unread, but a keyword pass asks for {read.Affliction}");
        }
        Assert.Contains(nameof(HexPower), afflicting);
    }

    /// <summary>Some class's TryModifyKeywordsInCombat tests a card's affliction being this class (Hex's `card.Affliction is Hexed`).</summary>
    private static bool KeywordPassAsks(BranchCode code, string affliction) =>
        code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true)
            .Select(type => type.GetMethod("TryModifyKeywordsInCombat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
            .OfType<System.Reflection.MethodInfo>()
            .Any(method => code.Read(method).Any(instruction => instruction.ToString().Contains(affliction, StringComparison.Ordinal)));
}
