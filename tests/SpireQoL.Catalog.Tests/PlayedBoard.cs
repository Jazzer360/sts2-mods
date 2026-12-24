using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using SpireQoL.Sim;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A co-op board played by the game's own code beside the simulator (decision #919, PlayedFight): the board read, what the simulator says of a play of yours and
/// the turn's end, then the game made to do the same, and the two held together. You and your teammates at 60 of 100 HP with 9 energy, three Defends in hand,
/// six Strikes in the draw pile and two Defends in the discard pile, against the game's own two test enemies; a test adds the rest (<see cref="Part"/>).
/// </summary>
internal static class PlayedBoard
{
    /// <summary>One thing a board has, by name.</summary>
    internal sealed record Part(string Name, Action<GameFight> Add);

    /// <summary>What you do on it: a card or potion, at a target, and whether the turn ends after it (else what the play alone leaves is held, piles and energy too).</summary>
    internal sealed record Act(string Name, Func<GameFight, (CardModel? Card, PotionModel? Potion, Creature? Target)> Of, bool EndTurn = true);

    /// <summary>What the game did is one of the simulator's outcomes; the simulator says it doesn't know; it's none of them; or the board couldn't be played.</summary>
    internal enum Verdict { Right, Unknown, Wrong, Failed }

    /// <param name="shown">What's shown, with your teammates' hands left out (SimState.WithoutTeammateHands), rather than what the audits check.</param>
    internal static (Verdict Verdict, string Detail) Try(int teammates, IReadOnlyList<Part> parts, Act act, bool shown = false)
    {
        try
        {
            var fight = new GameFight(teammates);
            foreach (var monster in new MonsterModel[] { ModelDb.Monster<SingleAttackMoveMonster>(), ModelDb.Monster<MultiAttackMoveMonster>() })
                fight.Combat.AddCreature(fight.Combat.CreateCreature(monster.ToMutable(), CombatSide.Enemy, slot: null));
            foreach (var player in fight.Combat.Players)
            {
                player.PlayerCombatState!.Energy = 9;
                for (var i = 0; i < 6; i++) fight.AddFor<StrikeIronclad>(player, PileType.Draw);
                for (var i = 0; i < 2; i++) fight.AddFor<DefendIronclad>(player, PileType.Discard);
                for (var i = 0; i < 3; i++) fight.AddFor<DefendIronclad>(player, PileType.Hand);
                player.Creature.SetMaxHpInternal(100);
                player.Creature.SetCurrentHpInternal(60);
            }
            using var played = new PlayedFight(fight);
            played.EnemiesReady();
            foreach (var part in parts) part.Add(fight);
            foreach (var player in fight.Combat.Players) IntoTheDeck(player);
            var (card, potion, target) = act.Of(fight);

            var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
            if (shown) start = start.WithoutTeammateHands();
            var aim = target == null ? Who.None : target == fight.Me.Creature ? Who.You
                : fight.Teammates.ToList().FindIndex(mate => mate.Creature == target) is var teammateIndex and >= 0 ? Who.Teammate(teammateIndex) : ids[target];
            var play = card != null ? SimAdapter.Play(card, fight.Me, fight.Combat, ids, aim) : potion != null ? SimAdapter.Potion(potion, fight.Me, fight.Combat, ids, aim) : null;
            List<SimState> branches;
            if (act.EndTurn) branches = SimEngine.Run(start, play).Branches;
            else SimEngine.ApplyPlayTo(start, play!, out branches, out _);

            if (card != null) PlayedFight.Play(card, target);
            else if (potion != null) PlayedFight.Use(potion, target);
            if (act.EndTurn) PlayedFight.EndTurn();
            var actual = Summary(SimAdapter.Build(fight.Me, fight.Combat, out _), piles: !act.EndTurn);

            var predicted = branches.Where(branch => branch.Unmodelled == null).Select(branch => Summary(branch, piles: !act.EndTurn)).ToList();
            if (predicted.Exists(lines => Same(lines, actual))) return (Verdict.Right, "");
            if (branches.Find(branch => branch.Unmodelled != null) is { } gap) return (Verdict.Unknown, gap.Unmodelled!);
            // The game's extra turn starts here, before the enemies' turn: the simulator's outcome is the enemies' turn after it (SimPlayer.ExtraTurnFrom).
            if (branches.Exists(branch => branch.You.ExtraTurnFrom != null || branch.Teammates.Exists(mate => mate.ExtraTurnFrom != null))) return (Verdict.Unknown, "an extra turn");
            var closest = predicted.OrderBy(lines => lines.Except(actual).Count()).First();
            return (Verdict.Wrong, $"({predicted.Count} branches)\n" + string.Join("\n", actual.Except(closest).Select(line => "    game " + line).Concat(closest.Except(actual).Select(line => "    sim  " + line))));
        }
        catch (Exception error)
        {
            var inner = error is AggregateException or System.Reflection.TargetInvocationException ? error.InnerException! : error;
            var at = Regex.Match(inner.StackTrace ?? "", @"at ((?:MegaCrit|SpireQoL)[\w.`]+)\.([\w<>`]+)");
            return (Verdict.Failed, $"{inner.GetType().Name} in {at.Groups[1].Value.Split('.')[^1]}.{at.Groups[2].Value}");
        }
    }

    /// <summary>Every card of the fight a card of its player's deck, as in a run (what an upgrade or a removal of the deck's card reads).</summary>
    private static void IntoTheDeck(Player player)
    {
        foreach (var card in player.PlayerCombatState!.AllPiles.SelectMany(pile => pile.Cards).Where(card => card.DeckVersion == null).ToList())
        {
            var inDeck = (CardModel)card.MutableClone();
            player.Deck.AddInternal(inDeck);
            card.DeckVersion = inDeck;
        }
    }

    // ---- what's held together

    private static string[] Summary(SimState state, bool piles) =>
    [
        "you " + Text(state.You, piles),
        .. state.Teammates.Where(mate => mate.Hp > 0).Select((mate, teammateIndex) => $"mate{teammateIndex} " + Text(mate, piles)),
        .. state.Enemies.Where(enemy => enemy.Hp > 0).Select((enemy, enemyIndex) => $"enemy{enemyIndex} hp {(enemy.HpRolled ? "?" : enemy.Hp.ToString())}{(piles ? $" block {enemy.Block}" : "")} [{Text(enemy.Powers)}]"),
    ];

    private static string Text(SimPlayer player, bool piles)
    {
        var alive = player.Hp > 0;
        var text = $"hp {Math.Max(0, player.Hp)}/{player.MaxHp} block {(alive ? player.Block : 0)} osty {player.OstyHp} [{(alive ? Text(player.Powers) : "")}]";
        if (!piles || !alive) return text;
        return text + $" energy {player.Energy} orbs {string.Join("", player.Orbs.Select(orb => orb.Kind.ToString()[0]))}/{player.OrbCapacity} hand {player.HandCount}"
            + $" draw {player.DrawPileCount ?? player.Draw?.Count} discard {player.DiscardPileCount ?? player.Draw?.DiscardCount} exhaust {player.ExhaustPile}";
    }

    private static string Text(NamedSet<PowerId> powers) =>
        string.Join(",", powers.Items.Where(entry => entry.Amount != 0 && SimAdapter.Simulated(entry.Name.Name)).Select(entry => $"{entry.Name}={entry.Amount}").Order(StringComparer.Ordinal));

    /// <summary>Line by line the same, an enemy's HP that is a roll (one a move or a death adds: decision #593) left out.</summary>
    private static bool Same(string[] predicted, string[] actual) => predicted.Length == actual.Length
        && predicted.Zip(actual).All(pair => pair.First == pair.Second || pair.First.Contains("hp ?", StringComparison.Ordinal) && pair.First == Regex.Replace(pair.Second, @"hp \d+", "hp ?"));

    // ---- parts and acts

    internal static readonly Act Nothing = new("nothing", _ => (null, null, null));
    internal static readonly Act Strike = new("Strike", fight => (fight.Add<StrikeIronclad>(), null, fight.Combat.Enemies[0]));

    /// <summary>The game's own models, its test mocks and retired ones aside, by name.</summary>
    internal static IEnumerable<T> Real<T>(IEnumerable<T> models) where T : AbstractModel =>
        models.Where(model => !model.GetType().Name.StartsWith("Mock", StringComparison.Ordinal) && !model.GetType().Name.StartsWith("Deprecated", StringComparison.Ordinal))
            .OrderBy(model => model.GetType().Name, StringComparer.Ordinal);

    internal static IEnumerable<CardModel> Playable => Real(ModelDb.AllCards)
        .Where(card => card.Type is CardType.Attack or CardType.Skill or CardType.Power && !card.Keywords.Contains(CardKeyword.Unplayable));

    /// <summary>A creature by name: "me", "mate", "mate2" or "enemy" (the first).</summary>
    internal static Creature Creature(GameFight fight, string who) => who == "enemy" ? fight.Combat.Enemies[0] : Player(fight, who).Creature;

    internal static Player Player(GameFight fight, string who) => who switch { "me" => fight.Me, "mate" => fight.Teammates[0], _ => fight.Teammates[1] };

    internal static Part Power(PowerModel power, string who, int amount = 3) =>
        new($"{power.GetType().Name} {amount} on {who}", fight => power.ToMutable().ApplyInternal(Creature(fight, who), amount));

    internal static Part Relic(RelicModel relic, string who) => new($"{relic.GetType().Name} of {who}", fight => Player(fight, who).AddRelicInternal(relic.ToMutable()));

    internal static Part Card(CardModel card, string who, PileType pile = PileType.Hand, int count = 1) => new($"{count} {card.GetType().Name} in {who}'s {pile}", fight =>
    {
        for (var i = 0; i < count; i++) pile.GetPile(Player(fight, who)).AddInternal(fight.Combat.CreateCard(card, Player(fight, who)));
    });

    /// <summary>A pile cut to its first <paramref name="left"/> cards.</summary>
    internal static Part Cut(PileType pile, string who, int left) => new($"{left} in {who}'s {pile}", fight =>
    {
        foreach (var card in pile.GetPile(Player(fight, who)).Cards.Skip(left).ToList()) card.RemoveFromCurrentPile();
    });

    internal static Part Orbs(OrbModel orb, string who, int slots) => new($"{orb.GetType().Name} of {who}'s {slots} slots", fight =>
    {
        var queue = Player(fight, who).PlayerCombatState!.OrbQueue;
        queue.AddCapacity(slots);
        var held = orb.ToMutable();
        held.Owner = Player(fight, who);
        queue.TryEnqueue(held).Wait();
    });

    internal static IEnumerable<Act> CardActs(CardModel card, bool upgraded = false)
    {
        var name = card.GetType().Name + (upgraded ? "+" : "");
        foreach (var target in card.TargetType switch { TargetType.AnyEnemy => new[] { "enemy" }, TargetType.AnyAlly => new[] { "mate" }, TargetType.AnyPlayer => new[] { "me", "mate" }, _ => new[] { "" } })
            foreach (var end in new[] { false, true })
                yield return new Act(name + (target == "" ? "" : " at " + target) + (end ? "" : " only"), fight =>
                {
                    var mine = fight.Combat.CreateCard(card, fight.Me);
                    if (upgraded)
                    {
                        mine.UpgradeInternal();
                        mine.FinalizeUpgradeInternal();
                    }
                    PileType.Hand.GetPile(fight.Me).AddInternal(mine);
                    // Paid for, whatever it costs (Midnight's 12).
                    fight.Me.PlayerCombatState!.Energy = Math.Max(fight.Me.PlayerCombatState.Energy, mine.EnergyCost.GetResolved());
                    return (mine, null, target == "" ? null : Creature(fight, target));
                }, end);
    }

    internal static IEnumerable<Act> PotionActs(PotionModel potion)
    {
        foreach (var target in potion.TargetType switch { TargetType.AnyEnemy => new[] { "enemy" }, TargetType.AnyPlayer => new[] { "me", "mate" }, TargetType.Self => new[] { "me" }, _ => new[] { "" } })
            foreach (var end in new[] { false, true })
                yield return new Act(potion.GetType().Name + (target == "" ? "" : " at " + target) + (end ? "" : " only"), fight =>
                {
                    var mine = potion.ToMutable();
                    fight.Me.AddPotionInternal(mine);
                    return (null, mine, target == "" ? null : Creature(fight, target));
                }, end);
    }
}
