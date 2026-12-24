using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Diagnostics;
using SpireQoL.Sim;

namespace SpireQoL.Catalog.Tests;

/// <summary>What became of one play held to the game's.</summary>
internal enum PlayResult
{
    /// <summary>The state the game's play left is one the simulator gave.</summary>
    Agrees,
    /// <summary>
    /// It agrees in all that's compared, but for something an enemy's move does that the simulator is reviewed as leaving out (SimAdapter.MoveCommandsNotTranslated,
    /// LeftOutNotFollowed: cards put into your piles, a pick of yours), which isn't.
    /// </summary>
    AgreesInPart,
    /// <summary>It's none of them: what differs from the closest one.</summary>
    Differs,
    /// <summary>The simulator says it can't follow the play (decision #92), with why: shown as `?`, so nothing is wrong, but nothing is checked.</summary>
    Unmodelled,
    /// <summary>The simulator's search stopped at its cap.</summary>
    Capped,
    /// <summary>The game doesn't let the card be played there.</summary>
    NotPlayable,
    /// <summary>The game's own play failed in this host, with the failure: the play isn't checked.</summary>
    GameFailed,
}

/// <summary>A play's result, with its lines (the differences, or the one reason).</summary>
internal sealed record PlayCheck(PlayResult Result, IReadOnlyList<string> Lines, int Branches = 0);

/// <summary>
/// One play, twice: worked out by the mod's simulator from the board as the adapter reads it, and played by the game's own code (<see cref="HeadlessFight"/>).
/// The board the game's play leaves is read back by the adapter and held to the simulator's outcomes with the play check's own comparison
/// (ProcAudit.StateDifferences, PowerRangeDifferences: what's compared in a player's game), and the piles by card beside it. A play with a roll or a pick in
/// it agrees when the game's result is one of the outcomes.
/// </summary>
internal static class PlayAgainstTheGame
{
    /// <param name="onceRead">Run between the simulator's reading of the board and the game's play (a test of the check itself).</param>
    public static PlayCheck Check(HeadlessFight fight, CardModel card, Creature? target, Action? onceRead = null)
    {
        if (!card.CanPlayTargeting(target)) return new PlayCheck(PlayResult.NotPlayable, Array.Empty<string>());
        var start = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var play = SimAdapter.Play(card, fight.Me, fight.Combat, ids, target == null ? Who.None : ids[target]);
        var profiles = SimAdapter.DrawProfilesOf(ids);
        onceRead?.Invoke();
        var logged = HeadlessFight.History.Entries.Count();
        try { HeadlessFight.Play(card, target); }
        catch (Exception failure) { return new PlayCheck(PlayResult.GameFailed, new[] { $"{failure.GetType().Name}: {failure.Message.Split('\n')[0]} {Where(failure)}" }); }
        if (HeadlessGame.Errors.Count > 0) return new PlayCheck(PlayResult.GameFailed, new[] { HeadlessGame.Errors[0].Split('\n')[0] });

        var picks = HeadlessGame.Picks.Select(cards => (IReadOnlyList<SimPickedCard>)cards
            .Select(picked => new SimPickedCard(SimAdapter.HandId(picked), profiles != null && profiles.TryGetValue(picked, out var profile) ? profile.Key : null)).ToList()).ToList();
        SimEngine.ApplyPlayTo(start.WithMadePicks(picks), play, out var branches, out var capped);
        if (capped) return new PlayCheck(PlayResult.Capped, Array.Empty<string>());
        if (branches.FirstOrDefault(branch => branch.Unmodelled != null) is { } unknown) return new PlayCheck(PlayResult.Unmodelled, new[] { unknown.Unmodelled! }, branches.Count);

        var after = SimAdapter.Build(fight.Me, fight.Combat, out var afterIds);
        var drawn = HeadlessFight.History.Entries.Skip(logged).OfType<CardDrawnEntry>().Count(entry => entry.Actor == fight.Me.Creature && !entry.FromHandDraw);
        var best = branches.Select(branch => Differences(branch, start, after, ids, afterIds, drawn)).OrderBy(differences => differences.Count).First();
        best.AddRange(ProcAudit.PowerRangeDifferences(branches, start, after, ids, afterIds, "after play"));
        if (best.Count > 0)
        {
            var plays = HeadlessFight.History.Entries.Skip(logged).OfType<CardPlayStartedEntry>().Skip(1).Select(entry => entry.CardPlay.Card.GetType().Name).ToList();
            if (plays.Count > 0) best.Add($"(the game played {string.Join(", ", plays)})");
            if (HeadlessGame.Picks.Count > 0) best.Add($"(you picked {string.Join("; ", HeadlessGame.Picks.Select(cards => string.Join(", ", cards.Select(picked => picked.GetType().Name))))})");
        }
        return new PlayCheck(best.Count == 0 ? PlayResult.Agrees : PlayResult.Differs, best, branches.Count);
    }

    /// <summary>The play check's differences, and the piles by card (each pile's cards by profile, where both sides follow them).</summary>
    private static List<string> Differences(SimState predicted, SimState start, SimState after, IReadOnlyDictionary<Creature, int> ids,
        IReadOnlyDictionary<Creature, int> afterIds, int drawn)
    {
        var differences = ProcAudit.StateDifferences(predicted, after, ids, afterIds, start.You, start.You.Draw == null ? null : drawn, "after play");
        // A play that won the fight leaves its cards where they were (CardPileCmd.Add does nothing once it's ending).
        if (after.Enemies.All(enemy => enemy.Hp <= 0)) return differences;
        if (predicted.You.Draw is { } pile && after.You.Draw is { } gamePile)
        {
            Hold("draw pile", pile.Count, gamePile.Count);
            Hold("discard pile", pile.DiscardCount, gamePile.DiscardCount);
        }
        Hold("exhaust pile", predicted.You.ExhaustPile, after.You.ExhaustPile);
        return differences;

        void Hold(string what, int expected, int actual)
        {
            if (expected != actual) differences.Add($"after play {what}: predicted {expected}, actual {actual}");
        }
    }

    /// <summary>The first two methods of the game's the failure passed through.</summary>
    internal static string Where(Exception failure) => string.Join(" < ", (failure.StackTrace ?? "").Split('\n')
        .Select(line => line.Trim()).Where(line => line.StartsWith("at ", StringComparison.Ordinal)).Take(5).Select(line => line[3..].Split(" in ")[0]));
}
