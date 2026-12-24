namespace SpireQoL.Sim;

/// <summary>What a play of yours does to the cards of a teammate (a potion thrown at them, Tutor), whose hand and piles are followed by count (decision #920).</summary>
public static partial class SimEngine
{
    /// <summary>
    /// TheirCardsAction on a player whose hand and piles are counts (SimPlayer.HandCount, DrawPileCount, DiscardPileCount): what everyone sees of it, the
    /// same whichever cards they are. What their hand holds that the checks know of (its cards acting as the turn ends) goes with the whole hand, as yours does
    /// (RunLeaveHand).
    /// </summary>
    private static void RunTheirCards(BranchSet branches, TheirCardsAction action)
    {
        var player = action.Player;
        switch (action.Change)
        {
            case TheirCards.HandIntoDrawPile:
                branches.Do(branch =>
                {
                    // What acts in their hand as the turn ends (known to the checks alone: what's shown leaves it out) can be drawn again.
                    if (branch.Player(player) is { TurnEndCards.Count: > 0 }) branch.Unmodelled ??= "cards that act in a teammate's hand as the turn ends went into their draw pile, which a draw could bring back";
                    IntoCountedDrawPile(branch, player, WholeHandLeaves(branch, player));
                });
                break;
            case TheirCards.DiscardPileIntoDrawPile:
                branches.Each(branch => ShuffleCounted(branch, player));
                break;
            case TheirCards.HandExhausted:
                branches.Each(branch => TheirsTaken(branch, player, CardEvent.Exhausted, InHand(branch, player)));
                break;
            case TheirCards.ChosenExhausted:
                branches.Each(branch => TheyChooseHowMany(branch, player, CardEvent.Exhausted));
                break;
            case TheirCards.ChosenDiscardedThenDrawn:
                branches.Each(branch => TheyChooseHowMany(branch, player, CardEvent.Discarded));
                break;
            case TheirCards.DrawPileIntoHand or TheirCards.DiscardPileIntoHand:
                branches.Do(branch =>
                {
                    var theirs = branch.Player(player);
                    if (theirs == null) return;
                    var fromDraw = action.Change == TheirCards.DrawPileIntoHand;
                    var taken = Math.Min(action.Count, (fromDraw ? theirs.DrawPileCount : theirs.DiscardPileCount) ?? 0);
                    if (taken == 0) return;
                    var mine = branch.MutablePlayer(player);
                    if (fromDraw) mine.DrawPileCount -= taken;
                    else mine.DiscardPileCount -= taken;
                    AddToHand(branch, player, taken);
                });
                break;
        }
    }

    private static int InHand(SimState state, int player) => state.Player(player) is { } theirs ? Math.Max(0, theirs.HandCount - theirs.PlayingFromHand) : 0;

    /// <summary>Their whole hand leaves it, for one of their piles: how many cards.</summary>
    private static int WholeHandLeaves(SimState state, int player)
    {
        var count = InHand(state, player);
        if (count == 0) return 0;
        RunLeaveHand(state, new LeaveHandAction(count) { Whole = true }, owner: player);
        if (state.Player(player)!.Unseen is { } unseen) state.MutablePlayer(player).Unseen = unseen.HandGone();
        return count;
    }

    /// <summary>CardPileCmd.Shuffle of a player whose piles are counts: their discard pile into their draw pile, then Hook.AfterShuffle.</summary>
    private static IEnumerable<SimState> ShuffleCounted(SimState state, int player)
    {
        if (!CountsPiles(state, player)) return new[] { state };
        var theirs = state.MutablePlayer(player);
        (theirs.DrawPileCount, theirs.DiscardPileCount) = (theirs.DrawPileCount + (theirs.DiscardPileCount ?? 0), 0);
        theirs.Unseen = theirs.Unseen?.Shuffled();
        return ProcCardEvent(state, CardEvent.Shuffled, count: 1, player);
    }

    /// <summary><paramref name="count"/> cards of their hand exhausted or discarded, one after another, each with its listeners.</summary>
    private static IEnumerable<SimState> TheirsTaken(SimState state, int player, CardEvent cardEvent, int count)
    {
        if (count == 0) return new[] { state };
        // What acts when exhausted goes with a whole hand (Drum of Battle's energy): after the cards' listeners, as yours does.
        var acting = Array.Empty<ExhaustingCard>() as IReadOnlyList<ExhaustingCard>;
        if (count == InHand(state, player))
        {
            if (cardEvent == CardEvent.Exhausted) acting = state.Player(player)!.ExhaustingInHand;
            WholeHandLeaves(state, player);
        }
        else RunLeaveHand(state, new LeaveHandAction(count), owner: player);
        if (cardEvent == CardEvent.Discarded) IntoCountedDiscardPile(state, player, count);
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => ProcCardEvent(branch, cardEvent, count: 1, player));
        return acting.Count > 0 ? ActingGive(states, player, acting) : states;
    }

    /// <summary>
    /// They choose how many of their hand's cards to exhaust, or to discard and draw as many (CardCmd.DiscardAndDraw): none to all of them, each a branch. It's
    /// their decision, not a roll, so it's recorded as a pick is (SimState.Choices): a chance over it is the least and the most any of them gives.
    /// </summary>
    private static IEnumerable<SimState> TheyChooseHowMany(SimState state, int player, CardEvent cardEvent)
    {
        var most = InHand(state, player);
        if (most == 0 || FightOver(state)) return new[] { state };
        var key = new BranchKey();
        key.Add(-900); key.Add(player); key.Add(most); key.Add(state.Choices.Count);
        var weight = state.Weight / (most + 1);
        var choices = state.Choices;
        var result = new List<SimState>();
        for (var count = 0; count <= most; count++)
        {
            var branch = state.Branch(last: count == most);
            branch.Weight = weight;
            branch.Choices = [..choices, new SimChoice(key.Value, count, most + 1)];
            var chosen = count;
            var taken = TheirsTaken(branch, player, cardEvent, chosen);
            result.AddRange(cardEvent == CardEvent.Discarded ? Then(taken, after => DrawCountedCards(after, player, chosen, indirect: true)) : taken);
        }
        return result;
    }
}
