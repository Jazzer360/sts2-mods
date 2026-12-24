using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What a projection's skipped commands set off (decision #867), read from the game's code: the hooks each command tells (CardCmd.Exhaust awaits
/// Hook.AfterCardExhausted, which calls every listener's AfterCardExhausted), and each listener of them with what its own code there does. The simulator
/// tests' copy (tests/SpireQoL.Sim.Tests/ReadModels/skip-listeners.json) is the installed game's (SPIREQOL_UPDATE_SNAPSHOT=1 regenerates it).
/// </summary>
public class SkipListeningTests
{
    private static string ListeningFile => Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Sim.Tests", "ReadModels", "skip-listeners.json");

    private static SkipListening Listening(BranchCode code) => code.Reading("skip listening", branch => ReadModels.Listening(branch.Assembly.GetTypes(), branch.Read));

    [Fact]
    public void AnExhaustTellsItsListenersFromItsCode()
    {
        var game = typeof(CharonsAshes).Assembly;
        var exhaust = new CodeMember(CodeMemberKind.Method, "CardCmd", "Exhaust") { Namespace = "MegaCrit.Sts2.Core.Commands", ParameterCount = 4 };
        var told = ReadModels.HooksTold(game, exhaust, RuntimeCode.Read);
        Assert.NotNull(told);
        Assert.Contains("AfterCardExhausted", told!);
        // Its CardPileCmd.Add to the exhaust pile, read in turn.
        Assert.Contains("AfterCardChangedPiles", told!);
    }

    /// <summary>
    /// CharonsAshes.AfterCardExhausted deals damage to every enemy when its owner's card is exhausted (CreatureCmd.Damage: what a projection follows, a
    /// hit's hooks); FeelNoPainPower.AfterCardExhausted gains block (CreatureCmd.GainBlock: what it doesn't), which tells AfterBlockGained in turn, where
    /// JuggernautPower deals damage.
    /// </summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void EachListenersAnswerIsReadFromItsCode(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var listening = Listening(BranchCode.Of(path));
        var charons = Assert.Single(listening.Listeners, listener => listener.Name == nameof(CharonsAshes) && listener.Hook == "AfterCardExhausted");
        Assert.True(charons.Follows);
        Assert.True(charons.OwnersOnly, "its card.Owner == base.Owner");
        var feelNoPain = Assert.Single(listening.Listeners, listener => listener.Name == nameof(FeelNoPainPower) && listener.Hook == "AfterCardExhausted");
        Assert.False(feelNoPain.Follows);
        Assert.Contains("AfterBlockGained", feelNoPain.Tells!);
        // Its creature == base.Owner (decision #911); Necro Mastery's is about its owner's pet (creature.PetOwner), so it isn't its owner's alone.
        Assert.Contains(listening.Listeners, listener => listener.Name == nameof(JuggernautPower) && listener.Hook == "AfterBlockGained" && listener is { Follows: true, OwnersOnly: true });
        Assert.Contains(listening.Listeners, listener => listener.Name == nameof(BurrowedPower) && listener.Hook == "AfterBlockBroken" && listener.OwnersOnly);
        Assert.DoesNotContain(listening.Listeners, listener => listener.Name is nameof(NecroMasteryPower) or nameof(HandDrill) && listener.OwnersOnly);
        // Whose events each one's own commands set off: Feel No Pain's block its owner's; Beacon of Hope's block and Hammer Time's Forge other players'; Rampart's
        // block its owner's or an enemy's (CombatState.Enemies).
        Assert.Equal(SkipAbout.ItsOwner, feelNoPain.About);
        foreach (var others in new[] { nameof(BeaconOfHopePower), nameof(HammerTimePower) })
            Assert.Equal(SkipAbout.Anyone, Assert.Single(listening.Listeners, listener => listener.Name == others).About);
        var starts = BranchCode.Of(path).Reading("turn-start gaps", branchCode => ReadModels.TurnStartGaps(branchCode.Assembly.GetTypes(), branchCode.Read));
        Assert.Equal(SkipAbout.ItsOwnerOrEnemies, Assert.Single(starts, gap => gap.Name == nameof(RampartPower)).About);
        // A temporary power's AfterPowerAmountChanged acts only on its own change (power == this).
        Assert.Contains(listening.Listeners, listener => listener.Name == nameof(AnticipatePower) && listener.Hook == "AfterPowerAmountChanged" && listener.OnlyItsOwn);
        // A relic acting only on a card moved into its owner's deck (card.Pile.Type == PileType.Deck, under an early return or not: decision #878).
        foreach (var deckOnly in new[] { nameof(BookOfFiveRings), nameof(LuckyFysh), nameof(BingBong), nameof(DarkstonePeriapt) })
            Assert.Contains(listening.Listeners, listener => listener.Name == deckOnly && listener.Hook == "AfterCardChangedPiles" && listener.OnlyIntoTheDeck && listener.OwnersOnly);
        Assert.DoesNotContain(listening.Listeners, listener => listener.Name == nameof(SpeedsterPower) && listener.OnlyIntoTheDeck);
        // The players' hand's draw (CombatManager.SetupPlayerTurn's CardPileCmd.Draw) tells the draw's listeners.
        Assert.Contains("AfterCardDrawn", listening.DrawTells);
        Assert.DoesNotContain(SkipListening.NotRead, listening.DrawTells);
    }

    /// <summary>
    /// Every body a projection goes past that tells a power's hook (a read model's skipped step, a turn's-start or turn's-end gap gone past, a listener's
    /// answer) has the power that hook is about read (its PowerTold, decision #882): never SkipListening.AnyPower, a command whose power isn't its teller's
    /// own. A command that acts on another power fails here until the class it acts on is read from it. Hibernate's decrement of itself and Artifact's
    /// are their own; a body that tells no power's hook has none.
    /// </summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void EveryPowerHookASkippedBodyTellsHasItsPowerRead(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var powerHooks = ReadModels.PowerHooks(code.Assembly);
        Assert.Contains(nameof(HookName.AfterPowerAmountChanged), powerHooks);
        var bodies = new[]
        {
            HookProgramJson.Write(code.Specs()),
            HookProgramJson.WriteTurnStartGaps(code.Reading("turn-start gaps", branchCode => ReadModels.TurnStartGaps(branchCode.Assembly.GetTypes(), branchCode.Read))),
            HookProgramJson.WriteTurnEndGaps(code.Reading("turn-end gaps", branchCode => ReadModels.TurnEndGaps(branchCode.Assembly.GetTypes(), branchCode.Read))),
            HookProgramJson.WriteSkipListening(Listening(code)),
        };
        var unread = new List<string>();
        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        void Walk(System.Text.Json.Nodes.JsonNode? node, string within)
        {
            switch (node)
            {
                case System.Text.Json.Nodes.JsonArray array:
                    foreach (var item in array) Walk(item, within);
                    break;
                case System.Text.Json.Nodes.JsonObject body:
                    var name = body["Name"]?.GetValueKind() == System.Text.Json.JsonValueKind.String ? body["Name"]!.GetValue<string>() : within;
                    if (body["Tells"] is System.Text.Json.Nodes.JsonArray tells && tells.Any(hook => powerHooks.Contains(hook!.GetValue<string>())))
                    {
                        var told = body["PowerTold"]?.GetValue<string>();
                        if (told is null or SkipListening.AnyPower) unread.Add($"{name}: tells {string.Join(", ", tells.Select(hook => hook!.GetValue<string>()).Where(powerHooks.Contains))}, about {told ?? "no power read"}");
                        else read[name] = told;
                    }
                    else Assert.Null(body["PowerTold"]);
                    foreach (var (_, child) in body) Walk(child, name);
                    break;
            }
        }
        foreach (var json in bodies) Walk(System.Text.Json.Nodes.JsonNode.Parse(json), within: "");
        Assert.True(unread.Count == 0, "Bodies a projection goes past that tell a power's hook about a power not read (read the class each command acts on):\n" + string.Join("\n", unread));
        Assert.Equal(nameof(ArtifactPower), read[nameof(ArtifactPower)]);
        Assert.Equal(nameof(HibernatePower), read[nameof(HibernatePower)]);
    }

    /// <summary>
    /// CardPileCmd.Add tells AfterCardEnteredCombat only under `oldPile == null` (a card with no pile: made for the fight), read from its code
    /// (decision #884): the hand's draw, whose cards all come from the draw pile (CardPileCmd.Draw takes no card and gets its cards from a pile's
    /// Cards), doesn't tell it; a command given cards (CardPileCmd.Add, CardCmd.Exhaust) or making them (CardPileCmd.AddGeneratedCardsToCombat)
    /// still may. Both branches.
    /// </summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void OnlyACardNewToTheFightTellsItEnteredTheFight(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var listening = Listening(code);
        Assert.Contains("AfterCardDrawn", listening.DrawTells);
        Assert.DoesNotContain("AfterCardEnteredCombat", listening.DrawTells);
        var commands = code.Assembly.GetTypes().Single(type => type is { Name: "CardPileCmd", IsNested: false });
        var add = commands.GetMethods().First(method => method.Name == "Add" && method.GetParameters()[0].ParameterType.Name == "CardModel");
        var made = commands.GetMethods().First(method => method.Name == "AddGeneratedCardsToCombat");
        var exhaust = code.Assembly.GetTypes().Single(type => type is { Name: "CardCmd", IsNested: false }).GetMethods().First(method => method.Name == "Exhaust");
        foreach (var command in new[] { add, made, exhaust })
            Assert.Contains("AfterCardEnteredCombat", ReadModels.HooksTold(code.Assembly, command, code.Read)!);
        var draw = commands.GetMethods().First(method => method.Name == "Draw" && method.GetParameters().Length == 4);
        Assert.DoesNotContain("AfterCardEnteredCombat", ReadModels.HooksTold(code.Assembly, draw, code.Read)!);
    }

    /// <summary>
    /// A body a projection goes past is told apart by the cards it moves and the piles it names (decision #905), read from its code on both branches:
    /// Aggression's turn's-start code (cards of its owner's discard pile put into their hand) tells no listener a card entered the fight, and neither it
    /// nor Toasty Mittens' exhaust moves a card into the deck; a made card (AddGeneratedCardsToCombat) does enter it.
    /// </summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void ABodyGonePastTellsOnlyWhatItsCardsAndPilesDo(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var types = code.Assembly.GetTypes();
        var aggression = Assert.Single(ReadModels.TurnStartGaps(types, code.Read), gap => gap.Name == nameof(AggressionPower));
        Assert.Contains("AfterCardChangedPiles", aggression.Tells!);
        Assert.DoesNotContain("AfterCardEnteredCombat", aggression.Tells!);
        Assert.True(aggression.NotIntoTheDeck);
        var toasty = HookReader.Read(types.Single(type => type.Name == nameof(ToastyMittens)), code.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.AfterPlayerTurnStart)
            .Steps.OfType<Sim.UnknownStep>().Single();
        Assert.True(toasty.NotIntoTheDeck);
        var command = types.Single(type => type is { Name: "CardPileCmd", IsNested: false }).GetMethods().First(method => method.Name == "AddGeneratedCardsToCombat");
        Assert.Contains("AfterCardEnteredCombat", ReadModels.HooksTold(code.Assembly, command, code.Read)!);
    }

    /// <summary>Every member reviewed as giving only a card already in a pile (ReadModels.CardsFromAPileReviewed, decision #884) is still the game's, on both branches.</summary>
    [Theory]
    [MemberData(nameof(HookProgramTests.Branches), MemberType = typeof(HookProgramTests))]
    public void EveryMemberReviewedAsGivingAPilesCardIsTheGames(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile here (docs/DEVELOPMENT.md "Decompiled game source")
        var types = BranchCode.Of(path).Assembly.GetTypes();
        foreach (var reviewed in ReadModels.CardsFromAPileReviewed.Keys)
        {
            var dot = reviewed.IndexOf('.');
            Assert.True(types.Any(type => type.Name == reviewed[..dot] && type.GetMember(reviewed[(dot + 1)..], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly).Length > 0), $"{reviewed} isn't the game's any more: remove its review");
        }
    }

    /// <summary>Toasty Mittens' pick (decision #866) is gone past by a projection, with what its commands set off.</summary>
    [Fact]
    public void ASkippedBodyKeepsWhatItsCommandsSetOff()
    {
        var toasty = HookReader.Read(typeof(ToastyMittens), RuntimeCode.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.AfterPlayerTurnStart);
        var skipped = toasty.Steps.OfType<Sim.UnknownStep>().Single();
        Assert.True(skipped.ForecastIgnores);
        Assert.Contains("AfterCardExhausted", skipped.Tells!);
    }

    /// <summary>
    /// What a projection now follows as your turn starts instead of going past it (decision #870), read from each one's code: Infinite Blades' Shivs
    /// (Shiv.CreateInHand, another model's helper the reader follows into: a counter loop filling a list with CreateCard&lt;Shiv&gt;, then
    /// AddGeneratedCardsToCombat of it into the hand, the Shiv's tag read from its CanonicalTags), and Energy Next Turn's energy for the hook's player its
    /// code tested is its owner. Ennui's Sadness and Star Next Turn's stars read the same way, but stay gone past for the owner's call (what they set off can
    /// add a ? to the Intent Forecast): still a skipped step, with what its commands tell.
    /// </summary>
    [Fact]
    public void WhatATurnStartMakesOrGivesIsRead()
    {
        var blades = HookReader.Read(typeof(InfiniteBladesPower), RuntimeCode.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.BeforeHandDraw);
        Assert.Empty(blades.Steps.OfType<Sim.UnknownStep>());
        var shivs = blades.Steps.OfType<MakeIntoHandStep>().Single();
        Assert.Equal("Shiv", shivs.Card);
        Assert.Equal(new[] { SimCardTag.Shiv }, shivs.Tags);
        Assert.True(shivs.ByOwner);
        Assert.Equal(new HookFactValue(HookFact.Amount), shivs.Count);
        var energy = HookReader.Read(typeof(EnergyNextTurnPower), RuntimeCode.Read).Spec.Hooks.Single(hook => hook.Hook == HookName.AfterEnergyReset);
        Assert.Single(energy.Steps.OfType<GainEnergyStep>());
        var ennui = HookReader.Read(typeof(EnnuiPower), RuntimeCode.Read);
        Assert.StartsWith("held: ", ennui.Hooks.Single(hook => hook.Hook == nameof(HookName.BeforeHandDraw)).Unknown);
        Assert.Contains("AfterCardGeneratedForCombat", ennui.Spec.Hooks.Single(hook => hook.Hook == HookName.BeforeHandDraw).Steps.OfType<Sim.UnknownStep>().Single().Tells!);
        var stars = HookReader.Read(typeof(StarNextTurnPower), RuntimeCode.Read);
        Assert.StartsWith("held: ", stars.Hooks.Single(hook => hook.Hook == nameof(HookName.AfterEnergyReset)).Unknown);
        Assert.Contains("AfterStarsGained", stars.Spec.Hooks.Single(hook => hook.Hook == HookName.AfterEnergyReset).Steps.OfType<Sim.UnknownStep>().Single().Tells!);
    }

    /// <summary>
    /// Speedster deals its damage only for a draw that isn't the hand's (SpeedsterPower.AfterCardDrawn's !fromHandDraw: decision #871), so the hand's draw a
    /// projection leaves out doesn't set it off; Cacophony counts every draw.
    /// </summary>
    [Fact]
    public void AListenerThatSkipsTheHandsDrawSaysSo()
    {
        var listening = ReadModels.Listening(CoverageLedger.ModelTypes(), RuntimeCode.Read);
        Assert.True(Assert.Single(listening.Listeners, listener => listener.Name == nameof(SpeedsterPower)).NotOnTheHandDraw);
        Assert.False(Assert.Single(listening.Listeners, listener => listener.Name == nameof(CacophonyPower)).NotOnTheHandDraw);
    }

    /// <summary>
    /// Cacophony's draws to its hit are read from its code (decision #874): CacophonyPower.AfterCardDrawn lowers its Cards by one, then deals damage only
    /// where Cards.IntValue &lt;= 0 (resetting it to 33), so its read model counts that field down; a hand's draw it can't reach 0 in is followed. Speedster's
    /// draw hook acts on every draw it hears (no count): not a countdown.
    /// </summary>
    [Fact]
    public void CacophonysDrawsToItsHitAreReadFromItsCode()
    {
        var specs = ReadModels.Specs(new[] { typeof(CacophonyPower), typeof(SpeedsterPower) }, RuntimeCode.Read);
        var cacophony = new ReadModel(specs.Single(spec => spec.Name == nameof(CacophonyPower)));
        var counted = cacophony.CountdownOf(HookName.AfterCardDrawn);
        Assert.NotNull(counted);
        Assert.Equal(HookField.VarPrefix + "Cards", counted!.Field);
        Assert.Equal(33m, counted.Canonical);
        Assert.Null(new ReadModel(specs.Single(spec => spec.Name == nameof(SpeedsterPower))).CountdownOf(HookName.AfterCardDrawn));
    }

    /// <summary>
    /// Ennui's BeforeHandDraw reads (its Cards' Sadnesses into its owner's hand) but is held gone past for the owner's call (decision #870); the Cards its
    /// card's IncrementSadnessAmount sets, which that body reads, are still kept as its state (decision #876), from its canonical 0. Beta only (main has no
    /// Ennui).
    /// </summary>
    [Fact]
    public void EnnuisHeldBodyKeepsTheCardsItReads()
    {
        if (typeof(CacophonyPower).Assembly.GetType(typeof(CacophonyPower).Namespace + "." + PowerId.Ennui.Name) is not { } ennuiType) return;
        var spec = ReadModels.Specs(new[] { ennuiType }, RuntimeCode.Read).Single();
        var held = Assert.IsType<SpireQoL.Sim.UnknownStep>(Assert.Single(spec.Of(HookName.BeforeHandDraw)!.Steps));
        Assert.Contains("held:", held.Why, StringComparison.Ordinal);
        var kept = Assert.IsType<HookField>(Assert.Single(held.Keeps!));
        Assert.Equal(HookField.VarPrefix + "Cards", kept.Field);
        Assert.Equal(0m, kept.Canonical);
        Assert.Contains(HookField.VarPrefix + "Cards", spec.Fields());
    }

    /// <summary>
    /// The simulator asks only the board's powers, relics and monsters whether they hear what a projection goes past (SimEngine.SkipHeard). Every other
    /// model of the installed game that does (a card in a pile, a potion, an orb, an enchantment, an affliction, a modifier) and whose code there may
    /// change what a projection follows is reviewed (ReadModels.OtherListenersReviewed, decision #872); a new one fails here until it's reviewed or modelled.
    /// </summary>
    [Fact]
    public void NoOtherModelHearsWhatAProjectionGoesPastUnreviewed()
    {
        var found = ReadModels.OtherListeners(CoverageLedger.ModelTypes(), RuntimeCode.Read).Select(listener => $"{listener.Name}.{listener.Hook}").ToList();
        var unreviewed = found.Where(key => !ReadModels.OtherListenersReviewed.ContainsKey(key)).ToList();
        Assert.True(unreviewed.Count == 0, "Models outside the board's powers, relics and monsters that hear what a projection goes past (review each from its code):\n" + string.Join("\n", unreviewed));
        var stale = ReadModels.OtherListenersReviewed.Keys.Where(key => !found.Contains(key)).ToList();
        Assert.True(stale.Count == 0, "Reviewed listeners the game's code no longer has (remove them):\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheSimulatorTestsListeningIsTheInstalledGamesCode()
    {
        var actual = HookProgramJson.WriteSkipListening(ReadModels.Listening(CoverageLedger.ModelTypes(), RuntimeCode.Read));
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1")
        {
            File.WriteAllText(ListeningFile, actual.ReplaceLineEndings("\n") + "\n");
            return;
        }
        Assert.True(File.Exists(ListeningFile), $"missing {ListeningFile}: generate it with SPIREQOL_UPDATE_SNAPSHOT=1");
        Assert.True(File.ReadAllText(ListeningFile).ReplaceLineEndings("\n").TrimEnd() == actual.ReplaceLineEndings("\n").TrimEnd(),
            $"{ListeningFile} isn't what the installed game's code reads: regenerate it with SPIREQOL_UPDATE_SNAPSHOT=1 and explain the change");
    }
}
