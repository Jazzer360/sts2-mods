namespace SpireQoL.Sim;

/// <summary>A teammate's end-of-turn auto-play from a hand whose cards aren't known (decision #892): any card it could hold, followed as another player knows it.</summary>
public static partial class SimEngine
{
    /// <summary>
    /// The most ways a teammate's picks from their unseen cards are followed (their options and their targets multiplied over the picks, about the branches
    /// they make): past it the pick is unknown, as one from a hand not read is. Two picks from eleven kinds of Attack at three enemies stay under it (ten: 930
    /// branches, about 24 ms a simulation: what the branch-heaviest hands take).
    /// </summary>
    internal const int MostUnseenWays = 1200;

    /// <summary>Why a teammate's pick is unknown though the cards their hand could hold are read: more ways it could go than the simulator follows (MostUnseenWays).</summary>
    internal const string UnseenTooMany = "a teammate's end-of-turn auto-plays from their hand could go more ways than the simulator follows";

    /// <summary>Why a teammate's pick is unknown after an effect on their hand's cards the simulator doesn't follow by card (an upgrade, a transform, a cost).</summary>
    internal const string UnseenChangedWhy = "a teammate's end-of-turn auto-play from their hand, whose cards changed in a way not simulated";

    /// <summary>What a pick from a teammate's unseen cards records (SimState.TeammateAutoPicks): that one was due, whichever card it took.</summary>
    internal static readonly SimPick UnseenPick = new(new HandCardKey("", Digest: 0), Target: Who.None);

    /// <summary>A play changed the cards a teammate's hand could hold (upgraded, transformed, their replays or costs): which, and into what, isn't followed.</summary>
    internal static void UnseenChanged(SimState state, int player)
    {
        if (state.Player(player)?.Unseen is { } unseen) state.MutablePlayer(player).Unseen = unseen.WithUnknown(UnseenChangedWhy);
    }

    /// <summary>A play changed what the cards a teammate's hand could hold cost: only which is the cheapest isn't known any more (Simpleton's pick: any of them).</summary>
    private static void UnseenCostsChanged(SimState state, int player)
    {
        if (state.Player(player)?.Unseen is { CostsUnknown: false } unseen) state.MutablePlayer(player).Unseen = unseen with { CostsUnknown = true };
    }

    /// <summary>
    /// One auto-play from a teammate's hand whose cards aren't known (Stampede's, Simpleton's; decision #892): each card the hand could hold and the pick could
    /// take (SimPlayer.Unseen) followed as its own branches, and no play at all where their hand could hold none. Which it is depends on their hand and a roll,
    /// and nobody else knows the hand, so it's no roll with a chance: recorded as a pick is (SimState.Choices), a chance over it is the least and the most any
    /// of them gives (SimOutcome.Chance). Where the card is aimed at an enemy, its target is a roll as ever.
    /// </summary>
    private static IEnumerable<SimState> AutoPlayUnseen(SimState state, int player, SimUnseenCards unseen, bool attacksOnly, bool cheapest)
    {
        // Once the fight is won an auto-play does nothing (CardCmd.AutoPlay: IsOverOrEnding).
        if (FightOver(state)) return new[] { state };
        if (unseen.Unknown is { } unknown)
        {
            state.Unmodelled ??= unknown;
            return new[] { state };
        }
        bool Takes(SimHandCard card) => !attacksOnly || card.IsAttack;
        var options = UnseenOptions(state, player, unseen, Takes, cheapest, out var maybeNone);
        if (options.Count == 0) return new[] { state };
        var count = options.Count + (maybeNone ? 1 : 0);
        if (UnseenWays(state, count) > MostUnseenWays)
        {
            state.Unmodelled ??= UnseenTooMany;
            return new[] { state };
        }
        var point = UnseenPoint(state, player, options, maybeNone);
        var result = new List<SimState>();
        var weight = state.Weight / count;
        var choices = state.Choices;
        for (var option = 0; option < count; option++)
        {
            var branch = state.Branch(last: option == count - 1);
            branch.Weight = weight;
            if (count > 1) branch.Choices = [..choices, new SimChoice(point, option, count)];
            var simPlayer = branch.MutablePlayer(player);
            if (option == options.Count)
            {
                simPlayer.Unseen = unseen.NoneInHand(Takes);
                Picked(branch, player, UnseenPick);
                result.Add(branch);
                continue;
            }
            simPlayer.Unseen = unseen.Picked(options[option]);
            var from = result.Count;
            PlayPicked(branch, player, options[option].Card, _ => UnseenPick, result);
            for (var i = from; i < result.Count; i++)
                if (result[i].Player(player)?.Unseen is { } after) result[i].MutablePlayer(player).Unseen = after.Resolved();
        }
        return result;
    }

    /// <summary>
    /// The cards a pick could take, and whether it could take none (<paramref name="maybeNone"/>): their hand's size is known, so the cards that would have to
    /// fill it for a pick not to take a card (none it takes; for the cheapest, none cheaper) must be there to fill it.
    /// </summary>
    private static List<SimUnseenCard> UnseenOptions(SimState state, int player, SimUnseenCards unseen, Func<SimHandCard, bool> takes, bool cheapest, out bool maybeNone)
    {
        var simPlayer = state.Player(player)!;
        // A card you may have skipped giving them (decision #408) may not be there: their hand holds this many at the least.
        var held = simPlayer.HandCount - MaybeSkippedIn(simPlayer);
        var options = new List<SimUnseenCard>();
        var others = unseen.Others;
        foreach (var card in unseen.Cards)
        {
            if (card.Place != SimUnseenPlace.MaybeInHand) continue;
            if (takes(card.Card)) options.Add(card);
            else others += card.Count;
        }
        maybeNone = others >= held;
        if (!cheapest || unseen.CostsUnknown) return options;
        // The lowest live cost (SimpletonPower's GroupBy): a card is it only where the rest of the hand could all cost as much or more. A cost not known for
        // certain leaves every card one it could be.
        var costs = options.Select(card => HandCost(state, player, card.Card)).ToList();
        if (costs.Contains(null)) return options;
        var cheapestOf = new List<SimUnseenCard>();
        for (var i = 0; i < options.Count; i++)
        {
            var beside = others;
            for (var j = 0; j < options.Count; j++)
                if (costs[j] >= costs[i]) beside += options[j].Count;
            if (beside >= held) cheapestOf.Add(options[i]);
        }
        return cheapestOf;
    }

    /// <summary>
    /// A take from a hand whose cards aren't known that takes only some kind of them (TakeFromHandAction.AnyNumber, decision #922): none to as many as it could,
    /// each a branch. What the hand holds is no roll, so it's recorded as the pick is (SimState.Choices): a chance over it is a range.
    /// </summary>
    private static IEnumerable<SimState> TakeAnyNumber(SimState state, int player, TakeFromHandAction take)
    {
        var inHand = InHand(state, player);
        var most = take.Way == HandTakeWay.Each ? inHand : Math.Min(take.Most, inHand);
        var key = new BranchKey();
        key.Add(-906); key.Add(player); key.Add(most);
        foreach (var choice in state.Choices) { key.Add(choice.Point); key.Add(choice.Option); }
        var weight = state.Weight / (most + 1);
        var choices = state.Choices;
        var result = new List<SimState>();
        for (var count = 0; count <= most; count++)
        {
            var branch = state.Branch(last: count == most);
            branch.Weight = weight;
            if (most > 0) branch.Choices = [..choices, new SimChoice(key.Value, count, most + 1)];
            branch.PlayTaken = 0;
            if (count == 0) result.Add(branch);
            else result.AddRange(TakeFromHand(branch, take with { AnyNumber = false, Way = HandTakeWay.Pick, Most = count }));
        }
        return result;
    }

    /// <summary>About the branches this pick would leave: its options and the ones picked before it, each at any hittable enemy.</summary>
    private static double UnseenWays(SimState state, int options)
    {
        var enemies = 0;
        foreach (var enemy in state.Enemies)
            if (enemy is { Alive: true, Hittable: true }) enemies++;
        double ways = options * Math.Max(1, enemies);
        foreach (var choice in state.Choices) ways *= choice.Options * Math.Max(1, enemies);
        return ways;
    }

    /// <summary>
    /// The point of a pick from a teammate's unseen cards (SimChoice.Point): what it's made among and the picks before it, not the state it's made in. What
    /// their hand holds was settled before any roll of the turn's end, so the rolls between two of its picks tell nothing of it: a pick's options are the same
    /// ones whatever was hit before it.
    /// </summary>
    private static long UnseenPoint(SimState state, int player, List<SimUnseenCard> options, bool maybeNone)
    {
        var key = new BranchKey();
        key.Add(-892); key.Add(player); key.Add(maybeNone ? 1 : 0);
        foreach (var choice in state.Choices) { key.Add(choice.Point); key.Add(choice.Option); }
        foreach (var option in options) key.Add(option.Kind);
        return key.Value;
    }
}
