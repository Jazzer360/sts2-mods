using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The history ledger (decision #191): every question a card, relic or power asks of the game's log of the fight is read from its code on
/// both branches and translated into a query the ledger counts, or is a gap of a reviewed kind (HistoryQueryReader.GapKinds); a question of
/// a shape the reader doesn't know fails here. The adapter's seed of each query is the game's own answer to the code's own question, on a
/// fight built from the game's objects.
/// </summary>
public class HistoryQuestionTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryQuestionToTheLogIsAQueryOrAReviewedGap(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var unknown = new List<string>();
        var gapsUsed = new HashSet<string>();
        var translated = 0;
        // Each model's questions read in parallel (the reader keeps no state between reads), then counted in the models' order.
        foreach (var (type, questions) in code.Models().AsParallel().AsOrdered().Select(type => (type, ProgramReader.HistoryQueries(type, code.Read).ToList())).ToList())
            foreach (var (method, query) in questions)
            {
                var reading = HistoryQueryReader.Read((QueryValue)query, code.EnumName);
                if (reading.Query != null || reading.Sum != null) translated++;
                else if (reading.Gap is { } gap && HistoryQueryReader.GapKinds.ContainsKey(gap)) gapsUsed.Add(gap);
                else unknown.Add($"{type.Name} {method}: {reading.Gap} ({reading.Why})");
            }
        Assert.True(unknown.Count == 0, "Questions to the fight's log of no reviewed kind:\n" + string.Join("\n", unknown));
        Assert.True(translated > 20, $"only {translated} questions read");
        if (branch == "beta")
            Assert.Empty(HistoryQueryReader.GapKinds.Keys.Except(gapsUsed)); // a reviewed kind nothing asks any more
    }

    /// <summary>A model, the method its question is in, and the query it reads as.</summary>
    private static readonly (string Model, string Method, string Query, bool Any)[] Known =
    {
        ("ForgottenRitual", "get_WasCardExhaustedThisTurn", "history:CardExhausted/turn/Owner", true),
        ("EvilEye", "get_WasCardExhaustedThisTurn", "history:CardExhausted/turn/Owner", true),
        ("Spite", "MoveNext", "history:DamageReceived/turn/Owner/Unblocked", true),
        ("DeathsDoor", "get_WasDoomAppliedThisTurn", "history:PowerReceived/turn/Owner/power DoomPower", true),
        ("Flatten", "get_HasOstyAttackedThisTurn", "history:CreatureAttacked/turn/OwnersOsty", true),
        ("Rattle", "b__", "history:CreatureAttacked/turn/OwnersOsty", false),
        ("Murder", "b__", "history:CardDrawn/fight/Owner", false),
        ("Finisher", "b__", "Finished:Attack", false),
        ("FeralPower", "AfterApplied", "history:CardPlayStarted/turn/Owner/ZeroEnergy/type Attack", false),
        ("EchoFormPower", "ModifyCardPlayCount", "history:CardPlayStarted/turn/Owner/FirstInSeries", false),
        ("Voltaic", "b__", "history:OrbChanneled/fight/Owner/orb Lightning", false),
        ("Anguish", "b__", "history:CardGenerated/fight/Owner/card Sadness", false),
        ("Midnight", "AfterCardEnteredCombat", "history:CardExhausted/fight/Anyone", false),
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void KnownQuestionsReadAsTheirQueries(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var models = code.Models().GroupBy(type => type.Name).ToDictionary(group => group.Key, group => group.First());
        var checkedModels = 0;
        foreach (var (model, method, expected, any) in Known)
        {
            if (!models.TryGetValue(model, out var type)) continue; // a model only the other branch has
            var readings = ProgramReader.HistoryQueries(type, code.Read).Where(found => found.Method.Contains(method, StringComparison.Ordinal))
                .Select(found => HistoryQueryReader.Read((QueryValue)found.Query, code.EnumName)).ToList();
            if (readings.Count == 0 && branch == "main") continue; // main asks nothing there (its Forgotten Ritual gains energy on every play)
            var reading = Assert.Single(readings.Where(candidate => candidate.Query?.Key == expected).DistinctBy(candidate => candidate.Query));
            Assert.Equal(any, reading.AsksAny);
            checkedModels++;
        }
        Assert.True(checkedModels > 5);
    }

    /// <summary>
    /// Helix Drill's multiplier on each branch (decision #674): the energy its owner spent this turn, a sum the ledger keeps, read through the way its card
    /// isn't in a pile (never, for a card the simulator reads) and lowered while its own play is in progress: beta by that play's energy spent (its
    /// started play with no finished entry, Resources.EnergySpent), main by its cost while it's in the play pile.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void HelixDrillsMultiplierIsTheEnergySpentLessItsOwnPlays(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var type = code.Cards().Single(card => card.Name == "HelixDrill");
        var multiplier = ProgramReader.CalculatedMultipliers(type, code.Read)["CalculatedHits"];
        var (questions, factor, less) = HistoryLedger.Linear(multiplier, code.EnumName) ?? throw new Xunit.Sdk.XunitException("not read: " + multiplier);
        var (question, any) = Assert.Single(questions);
        Assert.False(any);
        Assert.Equal(1m, factor);
        Assert.Equal(new HistoryQuery(HistoryKind.EnergySpent, HistoryScope.ThisTurn, HistoryWhose.Owner) { SumsAmount = true }, HistoryQueryReader.Read(question, code.EnumName).Query);
        Assert.Equal(branch == "main" ? OwnPlayEnergy.Cost : OwnPlayEnergy.Spent, less);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EachModelsQuestionsAreItsGameCodes(string branch)
    {
        // A model that reads the ledger declares its questions; each is one its game class's code asks, read and translated from that code on each
        // branch. Every model that asks one is read from its code now (Feral the last: decision #455), its questions its code's, read; a hand-written
        // model asking one again is held to its code here.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var models = code.Models().GroupBy(type => type.Name).ToDictionary(group => group.Key, group => group.First());
        foreach (var name in SimModels.Names)
        {
            if (SimModels.Get(name) is not { History.Count: > 0 } model || !models.TryGetValue(name, out var type)) continue;
            var asked = ProgramReader.HistoryQueries(type, code.Read).SelectMany(found => HistoryQueryReader.Read((QueryValue)found.Query, code.EnumName).Counted).ToList();
            foreach (var query in model.History) Assert.True(asked.Contains(query), $"{name} asks {query}; its code asks {string.Join(", ", asked)}");
        }
    }

}

/// <summary>The history ledger's seed (decision #191): the adapter's seed of each query is the game's own answer to the code's own question, on a fight built from the game's objects (the questions themselves: HistoryQuestionTests, which read code only and so run beside the other scans).</summary>
[Collection(GameFightCollection.Name)]
public class HistoryLedgerTests
{
    // ---- the seed: the game's own answer

    private static CardPlay PlayOf(CardModel card, Player player, int energy = 1, int index = 0, bool auto = false) => new()
    {
        Card = card, Player = player, Target = null, ResultPile = PileType.Discard, IsAutoPlay = auto, PlayIndex = index, PlayCount = index + 1,
        Resources = new ResourceInfo { EnergySpent = energy, EnergyValue = energy, StarsSpent = 0, StarValue = 0 },
    };

    /// <summary>
    /// Rhythm Strike's and Melodic Shot's hits, Harmonic Shield's block gains and Steady Cadence's draw (decision #759, v0.115.0): their multiplier,
    /// MelodyCmd.MelodyCount(card.Owner), is a count the simulator keeps (the owner's melodies: SimCounted.OwnerMelodies), on the turn counts the adapter reads from the fight's log as MelodyCmd.Walk does: two Wah
    /// plays, your Lose All Melodies, a Ki play this turn, a Cho play last turn, a teammate's Cho play: the Ki alone held, the game's Calculate its base plus 1 (KeptCountCheckTests reviews them here: its board holds no melody).
    /// Before: v0.114.0 counted the turn's Wah, Cho and Ki plays with no reset (decision #671's logged amount).
    /// </summary>
    [Fact]
    public void TheMelodiesHeldAreAKeptCountOfTheGamesOwn()
    {
        var gameFight = new GameFight(teammates: 1);
        var me = gameFight.Me;
        var mate = gameFight.Teammates[0];
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var wahCard = gameFight.Add<WahTouch>();
        var kiCard = gameFight.Add<KiChant>();
        var choCard = gameFight.Add<ChoFirm>();
        var theirs = gameFight.AddFor<ChoFirm>(mate, PileType.Hand);
        var round = combat.RoundNumber;
        var side = combat.CurrentSide;
        var players = combat.Players;
        var history = CombatManager.Instance.History;
        var entries = GameFight.Log;
        entries.Clear();
        try
        {
            using var inProgress = gameFight.InProgress();
            entries.Add(new CardPlayStartedEntry(PlayOf(choCard, me), round - 1, side, history, players));
            entries.Add(new CardPlayStartedEntry(PlayOf(wahCard, me), round, side, history, players));
            entries.Add(new CardPlayStartedEntry(PlayOf(wahCard, me), round, side, history, players));
            entries.Add(new MelodiesLostEntry(me, round, side, history, players));
            entries.Add(new CardPlayStartedEntry(PlayOf(kiCard, me), round, side, history, players));
            entries.Add(new CardPlayStartedEntry(PlayOf(theirs, mate), round, side, history, players));
            var turn = SimReaders.Turn(me, combat);
            Assert.Equal((false, false, true), (SimKeys.HoldsMelody(turn, SimCardTag.Wah), SimKeys.HoldsMelody(turn, SimCardTag.Cho), SimKeys.HoldsMelody(turn, SimCardTag.Ki)));
            Assert.Equal(MegaCrit.Sts2.Core.Commands.MelodyCmd.MelodyCount(me), SimKeys.MelodyCount(turn));
            foreach (var (card, key) in new (CardModel, string)[] { (gameFight.Add<RhythmStrike>(), "CalculatedHits"), (gameFight.Add<MelodicShot>(), "CalculatedHits"), (gameFight.Add<HarmonicShield>(), "CalculatedBlockGains"), (gameFight.Add<SteadyCadence>(), "CalculatedCards") })
            {
                var calculated = (MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar)card.DynamicVars[key];
                var kept = CardEffects.KeptCountOf(card.GetType(), key);
                Assert.NotNull(kept);
                Assert.Equal((SimCounted.OwnerMelodies, (SimCardTag?)null, 1m), (kept.Count.Counted, kept.Count.Melody, kept.Per));
                Assert.Equal(calculated.Calculate(enemy), card.DynamicVars.CalculationBase.BaseValue + card.DynamicVars.CalculationExtra.BaseValue * SimKeys.MelodyCount(turn));
            }
        }
        finally
        {
            entries.Clear();
        }
    }

    /// <summary>
    /// Which completion of the three melodies (decision #763: MelodyCmd.AllMelodiesCompletion, what Lullaby and Conductor's Baton pay once each for) is the
    /// game's own on the turn counts the adapter reads from the fight's log: for the player now (SimKeys.MelodyCompletion(turn)) and for each play as it
    /// starts, its own tags counted (SimKeys.MelodyCompletion(turn before it, its card): the engine's SimCardPlay.MelodyCompletion). The log: a Cho last
    /// turn, then Wah, Cho, Ki (the first completion), a Wah held through it, Lose All Melodies, a teammate's Ki, Wah, Cho, Lose All Melodies again,
    /// Ki, Wah, Cho (the third). Then Lullaby's AfterApplied marks the completion it's applied in as paid, and the adapter reads its set and Conductor's
    /// Baton's as the bits the simulator keeps them in.
    /// </summary>
    [Fact]
    public async Task TheMelodyCompletionIsTheGamesOwn()
    {
        var gameFight = new GameFight(teammates: 1);
        var me = gameFight.Me;
        var mate = gameFight.Teammates[0];
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var wahCard = gameFight.Add<WahTouch>();
        var kiCard = gameFight.Add<KiChant>();
        var choCard = gameFight.Add<ChoFirm>();
        var theirs = gameFight.AddFor<KiChant>(mate, PileType.Hand);
        var (round, side, players, history, entries) = (combat.RoundNumber, combat.CurrentSide, combat.Players, CombatManager.Instance.History, GameFight.Log);
        entries.Clear();
        try
        {
            using var inProgress = gameFight.InProgress();
            entries.Add(new CardPlayStartedEntry(PlayOf(choCard, me), round - 1, side, history, players));
            var completions = new List<int?>();
            void Plays(CardModel card)
            {
                var before = SimReaders.Turn(me, combat);
                var play = PlayOf(card, me);
                entries.Add(new CardPlayStartedEntry(play, round, side, history, players));
                Assert.Equal(MegaCrit.Sts2.Core.Commands.MelodyCmd.AllMelodiesCompletion(play), SimKeys.MelodyCompletion(before, SimReaders.CostedFacts(card)));
                Assert.Equal(MegaCrit.Sts2.Core.Commands.MelodyCmd.AllMelodiesCompletion(me), SimKeys.MelodyCompletion(SimReaders.Turn(me, combat)));
                completions.Add(SimKeys.MelodyCompletion(SimReaders.Turn(me, combat)));
            }
            void Lost()
            {
                entries.Add(new MelodiesLostEntry(me, round, side, history, players));
                Assert.Equal(MegaCrit.Sts2.Core.Commands.MelodyCmd.AllMelodiesCompletion(me), SimKeys.MelodyCompletion(SimReaders.Turn(me, combat)));
            }
            Plays(wahCard);
            Plays(choCard);
            Plays(kiCard);
            Plays(wahCard);
            Lost();
            entries.Add(new CardPlayStartedEntry(PlayOf(theirs, mate), round, side, history, players));
            Plays(wahCard);
            Plays(choCard);
            Lost();
            Plays(kiCard);
            Plays(wahCard);
            Plays(choCard);
            Assert.Equal(new int?[] { null, null, 0, 0, null, null, null, null, 2 }, completions);
            Assert.Equal(2, SimReaders.Turn(me, combat)[SimKeys.MelodiesLost]);

            var lullaby = (LullabyPower)ModelDb.Power<LullabyPower>().ToMutable();
            lullaby.ApplyInternal(me.Creature, amount: 5);
            await lullaby.AfterApplied(applier: null, cardSource: null);
            var baton = (MegaCrit.Sts2.Core.Models.Relics.ConductorsBaton)ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.ConductorsBaton>().ToMutable();
            me.AddRelicInternal(baton);
            var triggered = (HashSet<int>)typeof(MegaCrit.Sts2.Core.Models.Relics.ConductorsBaton).GetField("_triggeredCompletions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(baton)!;
            triggered.Add(0);
            triggered.Add(2);
            var start = SimAdapter.Build(me, combat, out _);
            Assert.Equal(1 << 2, start.You.Fields["LullabyPower.Data.paidCompletions"]);
            Assert.Equal(0b101, start.You.Fields["ConductorsBaton._triggeredCompletions"]);
        }
        finally
        {
            entries.Clear();
        }
    }

    /// <summary>
    /// Radiate's hits (decision #673): its multiplier, the stars its owner gained this turn (Sum of StarsModifiedEntry.Amount where e.Amount &gt; 0), is a
    /// logged amount of one question summing the entries' amounts, its count on the board the game's own: gains of 2 and 1 this turn, a spend of 1, a
    /// gain of 3 last turn, a teammate's gain of 2: 3 stars, the game's Calculate 0 + 3.
    /// </summary>
    [Fact]
    public void TheStarsGainedThisTurnAreALoggedAmountOfTheGamesSum()
    {
        var gameFight = new GameFight(teammates: 1);
        var me = gameFight.Me;
        var mate = gameFight.Teammates[0];
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var (round, side, players, history, entries) = (combat.RoundNumber, combat.CurrentSide, combat.Players, CombatManager.Instance.History, GameFight.Log);
        entries.Clear();
        try
        {
            using var inProgress = gameFight.InProgress();
            entries.Add(new StarsModifiedEntry(2, me, round, side, history, players));
            entries.Add(new StarsModifiedEntry(-1, me, round, side, history, players));
            entries.Add(new StarsModifiedEntry(1, me, round, side, history, players));
            entries.Add(new StarsModifiedEntry(3, me, round - 1, side, history, players));
            entries.Add(new StarsModifiedEntry(2, mate, round, side, history, players));
            var card = gameFight.Add<Radiate>();
            var calculated = (MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar)card.DynamicVars["CalculatedHits"];
            var logged = HistoryLedger.LoggedOf(card, "CalculatedHits", combat);
            Assert.NotNull(logged);
            Assert.Equal(new HistoryQuery(HistoryKind.StarsModified, HistoryScope.ThisTurn, HistoryWhose.Owner) { Details = HistoryDetail.AmountAboveZero, SumsAmount = true }, logged.Query);
            Assert.False(logged.Any);
            Assert.Null(logged.Also);
            Assert.Equal(3, logged.AtStart);
            Assert.Equal(1m, logged.Per);
            Assert.Equal(calculated.Calculate(enemy), logged.AtStart);
        }
        finally
        {
            entries.Clear();
        }
    }

    /// <summary>
    /// Helix Drill's hits (decision #674): its multiplier, the energy its owner spent this turn (Sum of EnergySpentEntry.Amount) less its own play's while
    /// that play is in progress, is a logged amount of one question summing the entries' amounts, lowered by its own play's energy spent (beta), its count
    /// on the board the game's own: spends of 2 and 1 this turn, 3 last turn, a teammate's 2: 3 energy, the game's Calculate 0 + 3. With a play of it
    /// started that spent 1 and hasn't finished, the game's Calculate takes that 1 away, what the simulator takes away for its own play; once it's
    /// finished, nothing.
    /// </summary>
    [Fact]
    public void TheEnergySpentThisTurnIsALoggedAmountOfTheGamesSumLessItsOwnPlays()
    {
        var gameFight = new GameFight(teammates: 1);
        var me = gameFight.Me;
        var mate = gameFight.Teammates[0];
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var (round, side, players, history, entries) = (combat.RoundNumber, combat.CurrentSide, combat.Players, CombatManager.Instance.History, GameFight.Log);
        entries.Clear();
        try
        {
            using var inProgress = gameFight.InProgress();
            entries.Add(new EnergySpentEntry(2, me, round, side, history, players));
            entries.Add(new EnergySpentEntry(1, me, round, side, history, players));
            entries.Add(new EnergySpentEntry(3, me, round - 1, side, history, players));
            entries.Add(new EnergySpentEntry(2, mate, round, side, history, players));
            var card = gameFight.Add<HelixDrill>();
            var calculated = (MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar)card.DynamicVars["CalculatedHits"];
            var logged = HistoryLedger.LoggedOf(card, "CalculatedHits", combat);
            Assert.NotNull(logged);
            Assert.Equal(new HistoryQuery(HistoryKind.EnergySpent, HistoryScope.ThisTurn, HistoryWhose.Owner) { SumsAmount = true }, logged.Query);
            Assert.Equal(OwnPlayEnergy.Spent, logged.LessOwnPlay);
            Assert.False(logged.Any);
            Assert.Null(logged.Also);
            Assert.Equal(3, logged.AtStart);
            Assert.Equal(1m, logged.Per);
            Assert.Equal(calculated.Calculate(enemy), logged.AtStart);
            // Its own play in progress, having spent 1: the game's count leaves that out.
            var play = PlayOf(card, me, energy: 1);
            entries.Add(new CardPlayStartedEntry(play, round, side, history, players));
            Assert.Equal(calculated.Calculate(enemy), logged.AtStart - 1);
            entries.Add(new CardPlayFinishedEntry(play, round, side, history, players));
            Assert.Equal(calculated.Calculate(enemy), logged.AtStart);
        }
        finally
        {
            entries.Clear();
        }
    }

    [Fact]
    public void TheSeedIsTheGamesOwnAnswerToEachQuestion()
    {
        var gameFight = new GameFight(teammates: 1);
        var me = gameFight.Me;
        var mate = gameFight.Teammates[0];
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var strike = gameFight.Add<StrikeIronclad>();
        var defend = gameFight.Add<DefendIronclad>();
        var dazed = gameFight.Add<Dazed>();
        var sadness = gameFight.Add<Sadness>(PileType.Discard);
        var theirs = gameFight.AddFor<StrikeIronclad>(mate, PileType.Hand);
        var doom = (PowerModel)ModelDb.Power<DoomPower>().ToMutable();
        doom.ApplyInternal(enemy, amount: 3);
        var strength = (PowerModel)ModelDb.Power<StrengthPower>().ToMutable();
        strength.ApplyInternal(me.Creature, amount: 1);
        var lightning = ModelDb.Orb<LightningOrb>().ToMutable();
        lightning.Owner = me;
        var round = combat.RoundNumber;
        var side = combat.CurrentSide;
        var players = combat.Players;
        var history = CombatManager.Instance.History;
        var entries = GameFight.Log;
        entries.Clear();
        try
        {
            void Now(CombatHistoryEntry entry) => entries.Add(entry);
            // Plays: an Attack for 0 and its replay, a Skill for 1, an auto-played Dazed (Ethereal), one earlier this fight, a teammate's.
            foreach (var play in new[] { PlayOf(strike, me, energy: 0), PlayOf(strike, me, energy: 0, index: 1), PlayOf(defend, me), PlayOf(dazed, me, energy: 0, auto: true), PlayOf(theirs, mate) })
            {
                Now(new CardPlayStartedEntry(play, round, side, history, players));
                Now(new CardPlayFinishedEntry(play, round, side, history, players));
            }
            entries.Add(new CardPlayFinishedEntry(PlayOf(defend, me), round - 1, side, history, players));
            // Exhausts, draws (the turn's hand draw and a card's), made cards, yours and a teammate's, this turn and before.
            Now(new CardExhaustedEntry(defend, round, side, history, players));
            entries.Add(new CardExhaustedEntry(strike, round - 1, side, history, players));
            Now(new CardExhaustedEntry(theirs, round, side, history, players));
            Now(new CardDrawnEntry(dazed, round, side, fromHandDraw: false, history, players));
            Now(new CardDrawnEntry(strike, round, side, fromHandDraw: true, history, players));
            Now(new CardDrawnEntry(theirs, round, side, fromHandDraw: false, history, players));
            Now(new CardGeneratedEntry(sadness, me, round, side, history, players));
            Now(new CardGeneratedEntry(dazed, me, round, side, history, players));
            Now(new CardGeneratedEntry(theirs, mate, round, side, history, players));
            // Damage you took through your block, damage your block stopped, an earlier turn's, the enemy's from your attack.
            Now(new DamageReceivedEntry(new DamageResult(me.Creature, ValueProp.Move) { UnblockedDamage = 4 }, me.Creature, enemy, null, round, side, history, players));
            Now(new DamageReceivedEntry(new DamageResult(me.Creature, ValueProp.Move) { UnblockedDamage = 0, BlockedDamage = 5 }, me.Creature, enemy, null, round, side, history, players));
            entries.Add(new DamageReceivedEntry(new DamageResult(me.Creature, ValueProp.Move) { UnblockedDamage = 3 }, me.Creature, enemy, null, round - 1, side, history, players));
            Now(new DamageReceivedEntry(new DamageResult(enemy, ValueProp.Move) { UnblockedDamage = 6 }, enemy, me.Creature, strike, round, side, history, players));
            // Powers applied: Doom by you, Strength by you, Doom by a teammate. Attacks, a Lightning channelled.
            Now(new PowerReceivedEntry(doom, 3, me.Creature, round, side, history, players));
            Now(new PowerReceivedEntry(strength, 1, me.Creature, round, side, history, players));
            Now(new PowerReceivedEntry(doom, 2, mate.Creature, round, side, history, players));
            Now(new CreatureAttackedEntry(me.Creature, Array.Empty<DamageResult>(), round, side, history, players));
            Now(new OrbChanneledEntry(lightning, round, side, history, players));
            // Block: your Defend's play gaining block twice and another's once, an unpowered gain of no play, a teammate's play's, an earlier turn's.
            var twice = PlayOf(defend, me);
            Now(new BlockGainedEntry(5, ValueProp.Move, twice, me.Creature, round, side, history, players));
            Now(new BlockGainedEntry(3, ValueProp.Move, twice, me.Creature, round, side, history, players));
            Now(new BlockGainedEntry(5, ValueProp.Move, PlayOf(defend, me), me.Creature, round, side, history, players));
            Now(new BlockGainedEntry(4, ValueProp.Unpowered, null, me.Creature, round, side, history, players));
            Now(new BlockGainedEntry(6, ValueProp.Move, PlayOf(theirs, mate), mate.Creature, round, side, history, players));
            entries.Add(new BlockGainedEntry(5, ValueProp.Move, PlayOf(defend, me), me.Creature, round - 1, side, history, players));
            // Stars: gains of 2 and 1 and a spend of 1 this turn, a gain of 3 earlier, a teammate's gain (a sum of the amounts: decision #673).
            Now(new StarsModifiedEntry(2, me, round, side, history, players));
            Now(new StarsModifiedEntry(-1, me, round, side, history, players));
            Now(new StarsModifiedEntry(1, me, round, side, history, players));
            entries.Add(new StarsModifiedEntry(3, me, round - 1, side, history, players));
            Now(new StarsModifiedEntry(2, mate, round, side, history, players));
            // Energy: spends of 2 and 1 this turn, 3 earlier, a teammate's (a sum of the amounts: decision #674).
            Now(new EnergySpentEntry(2, me, round, side, history, players));
            Now(new EnergySpentEntry(1, me, round, side, history, players));
            entries.Add(new EnergySpentEntry(3, me, round - 1, side, history, players));
            Now(new EnergySpentEntry(2, mate, round, side, history, players));

            var compared = 0;
            var counted = 0;
            var mismatches = new List<string>();
            foreach (var type in typeof(CardModel).Assembly.GetTypes().Where(type => type.Namespace is "MegaCrit.Sts2.Core.Models.Cards" or "MegaCrit.Sts2.Core.Models.Powers" or "MegaCrit.Sts2.Core.Models.Relics" && !type.IsNested && !type.IsAbstract))
                foreach (var (method, found) in ProgramReader.HistoryQueries(type, RuntimeCode.Read))
                {
                    if (HistoryQueryReader.Read((QueryValue)found).Query is not { } query) continue;
                    // The code's own question, its own lambda, evaluated on this fight: "this" a model of its kind owned by you, a calculated
                    // value's card your Strike.
                    object self = typeof(PowerModel).IsAssignableFrom(type) ? strength : strike;
                    var board = new ProgramBoard(strike) { Self = self };
                    // No play under way (cardPlay: none), as when the adapter seeds the board.
                    var answer = ProgramEvaluator.Value(found, board, ModelProgram.Empty, new Dictionary<string, object?> { ["card"] = strike, ["cardPlay"] = null });
                    var expected = answer switch { bool any => any ? 1 : 0, decimal count => (int)count, int count => count, _ => (int?)null };
                    var turn = NamedSet<string>.Empty;
                    var fight = HistoryLedger.Seed(new[] { query }, me, combat, ref turn);
                    var seeded = (query.Scope == HistoryScope.ThisTurn ? turn : fight)[query.Key];
                    if (expected == null) mismatches.Add($"{type.Name} {method}: the game's answer couldn't be read ({found})");
                    else if ((answer is bool ? Math.Min(1, seeded) : seeded) != expected) mismatches.Add($"{type.Name} {method}: seeded {seeded}, the game's {expected} ({query})");
                    compared++;
                    if (expected > 0) counted++;
                }
            Assert.True(mismatches.Count == 0, string.Join("\n", mismatches));
            Assert.True(compared > 20, $"only {compared} compared");
            Assert.True(counted > 15, $"only {counted} questions the fight has entries for"); // the fight answers most of them with entries, not 0
        }
        finally
        {
            entries.Clear();
        }
    }

    [Fact]
    public void ALastPlayerTurnQuestionIsSeededWithTheTurnBeforeAndTheTurnSoFar()
    {
        // Emotion Chip's question (decision #590): its owner's hits not fully blocked in their last player turn (e.HappenedLastPlayerTurn(base.Owner), the
        // entry's turn number for them one before theirs now). The seed is the game's own answer to its code's question, and the player turn going on is
        // seeded too (the simulator counts it forward and it becomes the answer as their next turn starts).
        var gameFight = new GameFight();
        var me = gameFight.Me;
        var combat = gameFight.Combat;
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        combat.AddCreature(enemy);
        var (round, side, players, history, entries) = (combat.RoundNumber, combat.CurrentSide, combat.Players, CombatManager.Instance.History, GameFight.Log);
        entries.Clear();
        try
        {
            DamageReceivedEntry Hit(int lost, bool fullyBlocked) =>
                new(new DamageResult(me.Creature, ValueProp.Move) { UnblockedDamage = lost, BlockedDamage = 3, WasFullyBlocked = fullyBlocked }, me.Creature, enemy, null, round, side, history, players);
            // A hit through the block, one with no HP lost that the block didn't take whole (Buffer's), one the block took whole: then the turn moves on.
            entries.Add(Hit(lost: 4, fullyBlocked: false));
            entries.Add(Hit(lost: 0, fullyBlocked: false));
            entries.Add(Hit(lost: 0, fullyBlocked: true));
            me.PlayerCombatState!.IncrementTurnNumber();
            entries.Add(Hit(lost: 2, fullyBlocked: false));
            var question = Assert.Single(ProgramReader.HistoryQueries(typeof(MegaCrit.Sts2.Core.Models.Relics.EmotionChip), RuntimeCode.Read)).Query;
            var query = HistoryQueryReader.Read((QueryValue)question).Query;
            Assert.Equal(new HistoryQuery(HistoryKind.DamageReceived, HistoryScope.LastPlayerTurn, HistoryWhose.Owner) { Details = HistoryDetail.NotFullyBlocked }, query);
            // The code's own question on this fight, "this" a model owned by you (as the seed test asks every question).
            var strike = gameFight.Add<StrikeIronclad>();
            var answer = ProgramEvaluator.Value(question, new ProgramBoard(strike) { Self = strike }, ModelProgram.Empty, new Dictionary<string, object?> { ["card"] = strike, ["cardPlay"] = null });
            Assert.Equal(true, answer);
            var turn = NamedSet<string>.Empty;
            var fight = HistoryLedger.Seed(new[] { query! }, me, combat, ref turn);
            Assert.Equal(2, fight[query!.Key]);
            Assert.Equal(1, fight[query.ThisPlayerTurnKey]);
        }
        finally
        {
            entries.Clear();
        }
    }
}
