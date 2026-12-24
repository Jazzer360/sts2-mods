using System.Text;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Sim;
using Xunit;
using static SpireQoL.Catalog.Tests.PlayedBoard;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The simulator held to the game's own code (decision #919, PlayedBoard): each card, potion, power and relic of the game on a co-op board, played by the game and
/// by the simulator, and boards whose effects cross players. A board the simulator gets wrong fails, unless it's reviewed here with why; one it doesn't know, or
/// that can't be played on this board, is a line of Snapshots/played-turns.txt (SPIREQOL_UPDATE_SNAPSHOT=1 regenerates it), so a new `?` shows in review.
/// </summary>
[Collection(GameFightCollection.Name)]
public class PlayedTurnTests
{
    /// <summary>The boards the simulator differs on, by how their name starts, each with why it isn't a prediction gone wrong or what it waits on.</summary>
    private static readonly Dictionary<string, string> Reviewed = new()
    {
        ["SandpitPower 3 on "] = "put on by itself: in a fight The Insatiable's Sandpit is aimed at a player (its Target), which its count waits on",
        ["UnderworldPower 3 on enemy"] = "a player's power: nothing gives it to an enemy",
        ["TheBall"] = "the card moves itself into a teammate's draw pile after its play, which their count doesn't follow (TRACKER)",
    };

    private readonly List<string> _wrong = new();
    private readonly SortedDictionary<string, List<string>> _notHeld = new(StringComparer.Ordinal);

    private void Check(int teammates, IReadOnlyList<Part> parts, Act act, bool shown = false)
    {
        var (verdict, detail) = Try(teammates, parts, act, shown);
        var name = string.Join(" + ", parts.Select(part => part.Name).Append(act.Name)) + (shown ? ", shown" : "");
        if (verdict == Verdict.Wrong && !Reviewed.Keys.Any(start => name.StartsWith(start, StringComparison.Ordinal))) _wrong.Add($"{name} {detail}");
        if (verdict is not (Verdict.Unknown or Verdict.Failed)) return;
        var why = $"{(verdict == Verdict.Unknown ? "unknown" : "not played")}: {detail}";
        if (!_notHeld.TryGetValue(why, out var boards)) _notHeld[why] = boards = new List<string>();
        boards.Add(name);
    }

    [Fact]
    public void EveryCardPotionPowerAndRelicDoesWhatTheSimulatorSays()
    {
        GameModels.EnsureLoaded();
        foreach (var card in Playable)
            foreach (var act in CardActs(card)) Check(teammates: 1, [], act);
        foreach (var potion in Real(ModelDb.AllPotions).Where(SimAdapter.Usable))
            foreach (var act in PotionActs(potion))
            {
                Check(teammates: 1, [], act);
                Check(teammates: 1, [], act, shown: true);
            }
        foreach (var power in Real(ModelDb.AllPowers))
            foreach (var who in new[] { "me", "mate", "enemy" }) Check(teammates: 1, [Power(power, who)], Strike);
        foreach (var relic in Real(ModelDb.AllRelics))
            foreach (var who in new[] { "me", "mate" }) Check(teammates: 1, [Relic(relic, who)], Strike);
        // A teammate's end-of-turn pick (Simpleton's, any card but a Power's kind too) from a hand holding each card, as it's shown: their hand left out, what
        // the game did is among the outcomes (decisions #892, #922, #923).
        foreach (var card in Playable)
            Check(teammates: 1, [Card(card, "mate"), Power(ModelDb.Power<SimpletonPower>(), "mate", amount: 2)], Nothing, shown: true);
        Assert.True(_wrong.Count == 0, $"the game did something else on {_wrong.Count} boards:\n{string.Join("\n", _wrong.Take(20))}");
        MatchesSnapshot();
    }

    private void MatchesSnapshot()
    {
        var text = new StringBuilder();
        text.Append("# The boards PlayedTurnTests plays by the game's own code that the simulator says nothing certain of, or that can't be played there\n");
        text.Append("# (SPIREQOL_UPDATE_SNAPSHOT=1 regenerates). By reason: the boards. A new one is a prediction that shows a `?` it didn't.\n\n");
        foreach (var (why, boards) in _notHeld) text.Append($"{why}\n  {string.Join("; ", boards)}\n");
        var path = Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Catalog.Tests", "Snapshots", "played-turns.txt");
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1") File.WriteAllText(path, text.ToString());
        var expected = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n') : Array.Empty<string>();
        var actual = text.ToString().Split('\n');
        Assert.True(expected.SequenceEqual(actual), "played-turns.txt changed:\n" + string.Join("\n", actual.Except(expected).Select(line => "+ " + line).Concat(expected.Except(actual).Select(line => "- " + line)).Take(30)));
    }

    // ---- boards of several effects, each one the simulator had wrong (decisions #916 to #925) or that crosses players

    public static TheoryData<string> Boards() => new(CrossingBoards().Select(board => board.Name).ToArray());

    private static IEnumerable<(string Name, int Teammates, Part[] Parts, Act[] Acts)> CrossingBoards()
    {
        GameModels.EnsureLoaded();
        static Act[] Acts(string card, bool upgraded = false) => CardActs(Playable.First(model => model.GetType().Name == card), upgraded).ToArray();
        static Act[] Potion(string potion) => Real(ModelDb.AllPotions).Where(model => model.GetType().Name == potion).SelectMany(PotionActs).ToArray();
        static Part On<T>(string who, int amount = 3) where T : PowerModel => Power(ModelDb.Power<T>(), who, amount);
        static Part Holds(string card, string who, int count = 1) => Card(Playable.First(model => model.GetType().Name == card), who, count: count);
        Act[] end = [Nothing, Strike];

        // Beacon of Hope gives your teammates half the block you gain, Cloak Clasp gains it at the turn's end by your hand: each way round, and for a teammate's.
        foreach (var beacon in new[] { "me", "mate", "mate2" })
            foreach (var clasp in new[] { "me", "mate" })
                yield return ($"Beacon of Hope on {beacon}, Cloak Clasp of {clasp}", 2, [On<BeaconOfHopePower>(beacon, amount: 1), Relic(ModelDb.Relic<CloakClasp>(), clasp)], end);
        yield return ("Beacon of Hope on two of you", 2, [On<BeaconOfHopePower>("me", amount: 1), On<BeaconOfHopePower>("mate", amount: 1), Relic(ModelDb.Relic<CloakClasp>(), "me")], [.. end, .. Acts("DefendIronclad")]);

        yield return ("Vigor and an attack of no hits", 1, [On<VigorPower>("me")], Acts("TimesUp"));
        yield return ("a hit of no damage on Thorns", 1, [On<StrengthPower>("me", amount: -50), On<ThornsPower>("enemy")], [Strike]);
        yield return ("Shadowmeld and Frost", 1, [On<ShadowmeldPower>("me", amount: 1), Orbs(ModelDb.Orb<FrostOrb>(), "me", slots: 3)], end);
        yield return ("Feral and a card that exhausts", 1, [On<FeralPower>("me", amount: 1)], Acts("Backstab"));
        yield return ("Hardened Shell and a splash", 1, [On<HardenedShellPower>("enemy", amount: 1)], [.. Acts("RainShot"), .. Acts("Omnislice")]);
        yield return ("cards past a full hand", 1, [Holds("DefendIronclad", "me", count: 6)], [.. Acts("BladeDance"), .. Acts("BattleTrance")]);
        yield return ("an auto-play from a pile that runs out", 1, [Cut(PileType.Draw, "me", left: 1)], [.. Acts("Cascade"), .. Acts("Cascade", upgraded: true), .. Acts("Havoc")]);
        yield return ("and no discard pile", 1, [Cut(PileType.Draw, "me", left: 1), Cut(PileType.Discard, "me", left: 0)], [.. Acts("Cascade", upgraded: true), .. Acts("Havoc")]);
        foreach (var who in new[] { "me", "mate" })
            yield return ($"Hammer Time on {who}", 2, [On<HammerTimePower>(who, amount: 1)], [.. Potion("KingsCourage"), .. Acts("Bulwark")]);

        // A card aimed at a teammate of its owner's, auto-played: at one of the others at random, you among a teammate's (decision #926).
        foreach (var who in new[] { "me", "mate" })
            foreach (var card in Playable.Where(card => card.TargetType == TargetType.AnyAlly))
                yield return ($"{card.GetType().Name} auto-played for {who}", 2, [Cut(PileType.Hand, who, left: 0), Card(card, who), On<SimpletonPower>(who, amount: 1)], [Nothing]);

        // A teammate's card that reaches every player, played by their Simpleton: yours and the other teammate's share too (decision #923).
        foreach (var card in new[] { "Rally", "Plot", "Yoga", "OneForAll", "BladeSymphony", "GlimpseBeyond" })
            yield return ($"a teammate's {card}", 2, [Holds(card, "mate2"), Cut(PileType.Hand, "mate2", left: 0), Holds(card, "mate2"), On<SimpletonPower>("mate2", amount: 1)], [Nothing]);
    }

    [Theory]
    [MemberData(nameof(Boards))]
    public void ABoardWhoseEffectsMeetIsWhatTheSimulatorSays(string name)
    {
        var (_, teammates, parts, acts) = CrossingBoards().First(board => board.Name == name);
        foreach (var act in acts)
        {
            var (verdict, detail) = Try(teammates, parts, act);
            Assert.True(verdict == Verdict.Right, $"{act.Name}: {verdict} {detail}");
        }
    }

    /// <summary>The adapter gives a forge to the others by Hammer Time's name (decision #925): the one class of the game's that hears a forge.</summary>
    [Fact]
    public void OnlyHammerTimeHearsAForge()
    {
        GameModels.EnsureLoaded();
        Assert.Equal(new[] { nameof(HammerTimePower) }, typeof(PowerModel).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(AbstractModel)) && !type.Name.StartsWith("Mock", StringComparison.Ordinal) && type.Namespace?.EndsWith(".Achievements", StringComparison.Ordinal) != true
                && type.GetMethod("AfterForge", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly) != null)
            .Select(type => type.Name));
    }

    // ---- more boards than a check can play

    /// <summary>
    /// Random co-op boards, for as long as SPIREQOL_FUZZ_SECONDS says (nothing without it), from SPIREQOL_FUZZ_SEED: a few powers and relics on you, two teammates and
    /// the enemies, low HP, block and cards in hand, then a card or potion of yours or none. Each part is one the simulator has right on its own. It fails with the
    /// boards it has wrong, each cut down to the parts it takes; read them against the game's code (docs/DEVELOPMENT.md).
    /// </summary>
    [Fact]
    public void RandomBoardsAreWhatTheSimulatorSays()
    {
        if (!double.TryParse(Environment.GetEnvironmentVariable("SPIREQOL_FUZZ_SECONDS"), out var seconds)) return;
        GameModels.EnsureLoaded();
        var random = new Random(int.TryParse(Environment.GetEnvironmentVariable("SPIREQOL_FUZZ_SEED"), out var seed) ? seed : 1);
        T Any<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
        var players = new[] { "me", "mate", "mate2" };
        var parts = new List<Part>();
        // Left out: Inferno on an enemy, where it would burn its own side without end (the game's code too), and only players have it; an enemy's own on a player;
        // one nothing in the game applies; and the two whose creature's death brings others in, whose HP rolls and first move the simulator doesn't list (TRACKER).
        foreach (var power in Real(ModelDb.AllPowers).Where(power => power is not (NoEnergyGainPower or InfestedPower or StockPower)))
            foreach (var who in players.Append("enemy").Where(who => who == "enemy" ? power is not InfernoPower : power is not (CrabRagePower or SkittishPower))) parts.Add(Power(power, who, random.Next(1, 6)));
        foreach (var relic in Real(ModelDb.AllRelics))
            foreach (var who in players) parts.Add(Relic(relic, who));
        parts.RemoveAll(part => Try(teammates: 2, [part], Strike).Verdict != Verdict.Right);
        // Doubt's Weak and Shame's Frail as the turn ends are left out on purpose (decision #506).
        var cards = Real(ModelDb.AllCards).Where(card => card is not (Doubt or Shame)).ToList();
        for (var i = 0; i < 300; i++)
        {
            var who = Any(players);
            var hp = random.Next(1, 30);
            parts.Add(random.Next(4) switch
            {
                0 => new Part($"{who} at {hp} HP", fight => Player(fight, who).Creature.SetCurrentHpInternal(hp)),
                1 => new Part($"{hp} block on {who}", fight => Player(fight, who).Creature.GainBlockInternal(hp)),
                2 => new Part($"enemy at {hp} HP", fight => fight.Combat.Enemies[0].SetCurrentHpInternal(hp)),
                _ => Card(Any(cards), who),
            });
        }
        var acts = Playable.SelectMany(card => CardActs(card, upgraded: random.Next(2) == 0)).Concat(Real(ModelDb.AllPotions).Where(SimAdapter.Usable).SelectMany(PotionActs))
            .Where(act => Try(teammates: 2, [], act).Verdict == Verdict.Right).Append(Nothing).ToList();

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var played = 0;
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            var board = Enumerable.Range(0, random.Next(2, 7)).Select(_ => Any(parts)).DistinctBy(part => part.Name).ToList();
            var act = Any(acts);
            played++;
            var (verdict, detail) = Try(teammates: 2, board, act);
            if (verdict != Verdict.Wrong) continue;
            // Cut down to what it takes: each part dropped where it's still wrong without it.
            for (var i = board.Count - 1; i >= 0 && board.Count > 1; i--)
            {
                var without = board.Where((_, index) => index != i).ToList();
                if (Try(teammates: 2, without, act) is (Verdict.Wrong, var still)) (board, detail) = (without, still);
            }
            _wrong.Add($"{string.Join(" + ", board.Select(part => part.Name))}, {act.Name} {detail}");
        }
        Assert.True(_wrong.Count == 0, $"{_wrong.Count} of {played} boards:\n{string.Join("\n", _wrong.Distinct())}");
    }
}
