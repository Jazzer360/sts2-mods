using System.Text;
using System.Text.Json;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every card in the installed game on a few standard boards built from the game's own objects (GameFight): the play the adapter builds
/// from its program (SimAdapter.Play), written as text and compared with Snapshots/card-plays.txt. The safety net under moving per-card
/// tables onto the card programs (decision #182, docs/CARD_PROGRAMS.md): a change that should only move
/// where a value comes from leaves it unchanged. A difference that is a real fix regenerates it (SPIREQOL_UPDATE_SNAPSHOT=1), with
/// the card and why in the commit. A game update regenerates it too.
/// </summary>
[Collection(GameFightCollection.Name)]
public class CardPlaySnapshotTests
{
    private const string FileName = "card-plays.txt";

    /// <summary>The boards each card is read on.</summary>
    private enum Board
    {
        /// <summary>One enemy; a Strike, a Defend and a Dazed beside it in hand; six cards to draw, three in the discard pile.</summary>
        Standard,
        /// <summary>The same with the card upgraded.</summary>
        Upgraded,
        /// <summary>Two enemies, a full hand with a Sly card and Drum of Battle, an empty draw pile and three cards in the discard pile.</summary>
        Crowded,
        /// <summary>The standard board with the card played twice (as Echo Form or Burst gives): its later play's actions and counts.</summary>
        Replayed,
        /// <summary>
        /// The standard board with a teammate in the fight (a Strike and a Defend in their hand, three cards to draw, one discarded): a
        /// card aimed at an ally is aimed at them, and what it gives or makes for teammates shows.
        /// </summary>
        Teammate,
        /// <summary>
        /// The standard board with the card alone in hand (outcomes only): conditions on your hand take the other way here (Impatience's
        /// "no Attack in hand", Restlessness' empty hand), so each is seen both ways.
        /// </summary>
        Alone,
    }

    /// <summary>The boards the play snapshot reads (Alone is for outcomes only).</summary>
    private static readonly Board[] PlayBoards = { Board.Standard, Board.Upgraded, Board.Crowded, Board.Replayed, Board.Teammate };

    [Fact]
    public void EveryCardsPlayIsUnchanged()
    {
        GameModels.EnsureLoaded();
        var actual = new List<string>();
        foreach (var canon in ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal).ToList())
            foreach (var board in PlayBoards)
                actual.Add($"{canon.GetType().Name} [{board}] {Read(canon, board).Play}");
        Compare(FileName, actual);
    }

    /// <summary>
    /// What each card's play results in, on every board: the play run through the simulator (SimEngine.ApplyPlayTo), and for each branch
    /// it ends in (identical ones merged) its weight, your HP, block, energy, hand and piles, each teammate's, the enemies' HP and block,
    /// and the card events of the play (its last play's, for a replay). A change to what a play does, not just to how it's built, shows
    /// here even when the play's actions read the same.
    /// </summary>
    [Fact]
    public void EveryCardsOutcomeIsUnchanged()
    {
        GameModels.EnsureLoaded();
        var actual = new List<string>();
        foreach (var canon in ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal).ToList())
            foreach (var board in Enum.GetValues<Board>())
                actual.Add($"{canon.GetType().Name} [{board}] {Read(canon, board).Outcome}");
        Compare(OutcomesFileName, actual);
    }

    private const string OutcomesFileName = "card-outcomes.txt";

    /// <summary>
    /// The room in your hand is one rule in the engine (SimEngine.RoomIn, decision #189): every card a play draws, makes or takes into your hand joins it as
    /// it happens, so a play's own hand change (SimPlay.HandDelta, SimEngine.CardResolved) is only the card leaving (-1, or 0 for one played from a pile)
    /// and it counts no draws (SimPlay.Draws). A count of cards added after the play would go round that rule: none is, on any board.
    /// </summary>
    [Fact]
    public void EveryPlaysHandChangeIsOnlyTheCardLeaving()
    {
        GameModels.EnsureLoaded();
        var counted = new List<string>();
        foreach (var canon in ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal).ToList())
            foreach (var board in PlayBoards)
            {
                var text = Read(canon, board).Play;
                if (!text.StartsWith("play ", StringComparison.Ordinal)) continue;
                using var json = JsonDocument.Parse(text["play ".Length..]);
                var handDelta = json.RootElement.TryGetProperty("HandDelta", out var delta) ? delta.GetInt32() : -1;
                var draws = json.RootElement.TryGetProperty("Draws", out var drawn) ? drawn.GetInt32() : 0;
                if (handDelta is not (-1 or 0) || draws != 0) counted.Add($"{canon.GetType().Name} [{board}]: HandDelta {handDelta}, Draws {draws}");
            }
        Assert.True(counted.Count == 0, "Plays that count cards joining your hand after the play, outside SimEngine.RoomIn:\n" + string.Join("\n", counted));
    }

    /// <summary>
    /// A card with a damage value above 0 attacks for more than 0 on the standard board: each attack in its play hits the enemy for
    /// something. The snapshots only say a play is unchanged; this says it's right. Osty's cards (OstyDamageVar, not a DamageVar)
    /// were read as 0 damage and the snapshot was regenerated over it (2.0.0's audits: Bone Shards, Snap, Right Hand Hand).
    /// </summary>
    [Fact]
    public void EveryAttackWithADamageValueDealsDamage()
    {
        GameModels.EnsureLoaded();
        var zero = new List<string>();
        foreach (var canon in ModelDb.AllCards.OrderBy(card => card.GetType().Name, StringComparer.Ordinal).ToList())
        {
            var text = Read(canon, Board.Standard).Play;
            if (!text.StartsWith("play ", StringComparison.Ordinal)) continue;
            using var json = JsonDocument.Parse(text["play ".Length..]);
            if (!json.RootElement.TryGetProperty("Card", out var played) || !played.TryGetProperty("Card", out var model)
                || !model.TryGetProperty("Vars", out var vars)) continue;
            var damage = new[] { "Damage", "OstyDamage" }.Select(key => vars.TryGetProperty(key, out var value) ? value.GetDecimal() : 0m).Max();
            if (damage <= 0) continue;
            foreach (var attack in Descendants(json.RootElement).Where(element => element.ValueKind == JsonValueKind.Object && element.TryGetProperty("$action", out var kind) && kind.GetString() == "AttackAction"))
                if (attack.TryGetProperty("Damage", out var spec) && spec.TryGetProperty("BaseOn", out var baseOn)
                    && baseOn.EnumerateObject().Any() && baseOn.EnumerateObject().All(hit => hit.Value.GetDecimal() <= 0))
                    zero.Add($"{canon.GetType().Name} (damage {damage})");
        }
        Assert.True(zero.Count == 0, "Attacks read as 0 damage from a card whose damage value isn't:\n" + string.Join("\n", zero.Distinct()));
    }

    private static IEnumerable<JsonElement> Descendants(JsonElement element)
    {
        yield return element;
        var children = element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Select(property => property.Value).ToList(),
            JsonValueKind.Array => element.EnumerateArray().ToList(),
            _ => new List<JsonElement>(),
        };
        foreach (var child in children)
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }

    private static void Compare(string fileName, List<string> actual)
    {
        var path = Path.Combine(SourceFolder(), "Snapshots", fileName);
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, actual);
            return;
        }
        Assert.True(File.Exists(path), $"missing {path}: generate it with SPIREQOL_UPDATE_SNAPSHOT=1");
        var expected = File.ReadAllLines(path);
        var expectedByKey = expected.ToDictionary(KeyOf, line => line);
        var changed = actual.Where(line => !expectedByKey.TryGetValue(KeyOf(line), out var before) || before != line).ToList();
        var gone = expected.Select(KeyOf).Except(actual.Select(KeyOf)).ToList();
        var report = new StringBuilder();
        foreach (var line in changed.Take(12))
        {
            report.AppendLine("now:    " + line);
            report.AppendLine("before: " + (expectedByKey.TryGetValue(KeyOf(line), out var before) ? before : "(none)"));
        }
        foreach (var key in gone.Take(5)) report.AppendLine("gone: " + key);
        Assert.True(changed.Count == 0 && gone.Count == 0, $"{fileName}: {changed.Count} lines changed, {gone.Count} gone:\n{report}");
    }

    /// <summary>"Card [Board]": what a line is about.</summary>
    private static string KeyOf(string line) => line[..(line.IndexOf(']') + 1)];

    internal static string SourceFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "SpireQoL.Catalog.Tests.csproj"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("test project folder not found");
    }

    /// <summary>The card's play on a board, and what the play results in, each as one line.</summary>
    private sealed record Reading(string Play, string Outcome);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type, Board), Reading> Readings = new();

    /// <summary>The card on that board, read once for both snapshots.</summary>
    private static Reading Read(CardModel canon, Board board) => Readings.GetOrAdd((canon.GetType(), board), _ => Describe(canon, board));

    private static Reading Describe(CardModel canon, Board board)
    {
        try
        {
            var gameFight = new GameFight(teammates: board == Board.Teammate ? 1 : 0);
            // A fight in progress, as every board the mod reads is (a calculated value's multiplier is 0 outside one).
            using var inProgress = gameFight.InProgress();
            foreach (var teammate in gameFight.Teammates)
            {
                teammate.Creature.SetMaxHpInternal(70);
                teammate.Creature.SetCurrentHpInternal(70);
                teammate.PlayerCombatState!.Energy = 3;
                gameFight.AddFor<StrikeIronclad>(teammate, PileType.Hand);
                gameFight.AddFor<DefendIronclad>(teammate, PileType.Hand);
                for (var i = 0; i < 3; i++) gameFight.AddFor<StrikeIronclad>(teammate, PileType.Draw);
                gameFight.AddFor<DefendIronclad>(teammate, PileType.Discard);
            }
            gameFight.Me.Creature.SetMaxHpInternal(80);
            gameFight.Me.Creature.SetCurrentHpInternal(80);
            gameFight.Me.PlayerCombatState!.Energy = 3;
            var enemies = new List<Creature> { Enemy(gameFight, hp: 200) };
            if (board == Board.Crowded) enemies.Add(Enemy(gameFight, hp: 30));
            var card = gameFight.Combat.CreateCard(canon, gameFight.Me);
            if (board == Board.Upgraded)
            {
                if (card.MaxUpgradeLevel < 1) return new Reading("(no upgrade)", "(no upgrade)");
                card.UpgradeInternal();
                card.FinalizeUpgradeInternal();
            }
            PileType.Hand.GetPile(gameFight.Me).AddInternal(card);
            if (board != Board.Alone)
            {
                gameFight.Add<StrikeIronclad>();
                gameFight.Add<DefendIronclad>();
                gameFight.Add<Dazed>();
            }
            if (board == Board.Crowded)
            {
                // A Sly card (Reflex: it plays itself when discarded) and a card that acts when exhausted (Drum of Battle).
                gameFight.Add<Reflex>();
                gameFight.Add<DrumOfBattle>();
                for (var i = 0; i < 4; i++) gameFight.Add<StrikeIronclad>();
            }
            else
                for (var i = 0; i < 3; i++)
                {
                    gameFight.Add<StrikeIronclad>(PileType.Draw);
                    gameFight.Add<DefendIronclad>(PileType.Draw);
                }
            gameFight.Add<StrikeIronclad>(PileType.Discard);
            gameFight.Add<StrikeIronclad>(PileType.Discard);
            gameFight.Add<DefendIronclad>(PileType.Discard);

            var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);

            var targetId = card.TargetType switch
            {
                TargetType.AnyEnemy => ids[enemies[0]],
                TargetType.AnyAlly when gameFight.Teammates.Count > 0 => Who.Teammate(teammateIndex: 0),
                _ => Who.None,
            };
            var play = SimAdapter.Play(card, gameFight.Me, gameFight.Combat, ids, targetId, plays: board == Board.Replayed ? 2 : 1);
            return new Reading("play " + PlayText(play, gameFight), OutcomeText(start, play));
        }
        catch (Exception ex)
        {
            var error = "error " + ex.GetType().Name;
            return new Reading(error, error);
        }
    }

    /// <summary>
    /// The play's outcome: each branch it ends in, in the simulator's order, as "weight you=HP/block e(energy) h(hand) d(draw)/(discard)
    /// osty(HP)/(max HP) [teammates] enemies [the play's card events] ?(what isn't modelled)", and "capped" when the search stopped at a cap.
    /// </summary>
    private static string OutcomeText(SimState start, SimPlay play)
    {
        List<SimState> branches;
        bool capped;
        try { SimEngine.ApplyPlayTo(start, play, out branches, out capped); }
        catch (Exception ex) { return "sim error " + ex.GetType().Name; }
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        static string Player(SimPlayer player) =>
            $"{player.Hp}/{player.Block} e{player.Energy} h{player.HandCount}" + (player.Draw is { } piles ? $" d{piles.Count}/{piles.DiscardCount}" : "")
            // Osty, once the play gives the board's Osty-less player one (OstyCmd.Summon): his HP and max HP.
            + (player.OstyHp > 0 ? $" osty{player.OstyHp}/{player.OstyMaxHp}" : "");
        var lines = branches.Select(branch =>
        {
            var parts = new List<string> { branch.Weight.ToString("0.####", culture), "you=" + Player(branch.You) };
            for (var i = 0; i < branch.Teammates.Count; i++) parts.Add($"mate{i}=" + Player(branch.Teammates[i]));
            parts.AddRange(branch.Enemies.Select(enemy => $"enemy{enemy.Id}={enemy.Hp}/{enemy.Block}"));
            var events = Enum.GetValues<CardEvent>().Where(cardEvent => branch.PlayEvents[cardEvent] > 0).Select(cardEvent => $"{cardEvent}{branch.PlayEvents[cardEvent]}");
            parts.Add("[" + string.Join(" ", events) + "]");
            if (branch.Unmodelled != null) parts.Add("?" + branch.Unmodelled);
            return string.Join(" ", parts);
        });
        return (capped ? "capped " : "") + string.Join(" | ", lines);
    }

    private static Creature Enemy(GameFight gameFight, int hp)
    {
        var enemy = gameFight.Combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(hp);
        enemy.SetCurrentHpInternal(hp);
        return enemy;
    }

    /// <summary>The simulator's JSON (SimJson), without the members at their default: shorter lines, the same differences.</summary>
    private static readonly JsonSerializerOptions PlayJson = new(SimJson.Options) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault };

    /// <summary>
    /// The play as JSON, each hand card's id (SimAdapter.HandId: the object's hash, different every run) written as where the card
    /// is ("Hand0" is the card played, "Draw2" the third card of the draw pile).
    /// </summary>
    private static string PlayText(SimPlay play, GameFight gameFight)
    {
        var places = new Dictionary<string, string>();
        foreach (var (player, prefix) in gameFight.Teammates.Select((teammate, index) => (teammate, "Teammate" + index)).Prepend((gameFight.Me, "")))
            foreach (var pile in new[] { PileType.Hand, PileType.Draw, PileType.Discard })
            {
                var cards = pile.GetPile(player).Cards;
                for (var i = 0; i < cards.Count; i++) places.TryAdd(SimAdapter.HandId(cards[i]).ToString(), "\"" + prefix + pile + i + "\"");
            }
        try
        {
            var json = JsonSerializer.Serialize(play, PlayJson);
            return System.Text.RegularExpressions.Regex.Replace(json, @"(?<=""(HandId|HandCard|Id)"":)\d+", match => places.GetValueOrDefault(match.Value, match.Value));
        }
        catch (Exception ex) { return "(not written: " + ex.GetType().Name + ")"; }
    }
}
