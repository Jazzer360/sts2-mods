namespace SpireQoL.Sim;

/// <summary>
/// Cards that act in their owner's hand when the turn ends (CardModel.OnTurnEndInHand, run by CombatManager's DoTurnEnd for each card in hand that has
/// HasTurnEndInHandEffect, in hand order): each read from its code (decisions #503, #505, #506), its OnTurnEndInHand its command.
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// A card class acts in its owner's hand as their turn ends: its OnTurnEndInHand is read from its code (ReadModel.ActsInHand: Regret's, decision #503; Bad
    /// Luck's and Beckon's, decision #505; Burn's, Decay's, Infection's, Toxic's and Wither's, decision #506), which the adapter reads.
    /// </summary>
    public static bool ActsInHandAtTurnEnd(string card) => SimModels.Get(card) is ReadModel { ActsInHand: true };

    /// <summary>
    /// A player's cards in hand act, in hand order (DoTurnEndCards: OnTurnEndInHand), the ones in hand as they start: a card a reaction to one of them draws
    /// doesn't act. DoTurnEnd lists them, and the Ethereal cards that don't act, before the Ethereal ones exhaust (EtherealExhausts); the simulator takes them
    /// after, the same list, since nothing an Ethereal card's exhaust sets off puts a card that acts in hand into it (Dark Embrace and Joss Paper keep their
    /// draws for AfterSideTurnEnd, Burning Sticks copies a Skill: decision #508). Each goes to the play pile, leaving the hand (decision #704: the game moves
    /// each with a growing delay, so a later card may leave before an earlier one has acted: a draw while one acts, Centennial Puzzle's on a Burn's damage,
    /// finds the later ones still in hand here, where the game's timing decides; TRACKER), then runs its
    /// OnTurnEndInHand read from its code, for its copy there (decision #503); one that's Ethereal then exhausts at once (ResolveTurnEndCardEffects:
    /// CardCmd.Exhaust, causedByEthereal, before the next one acts: decision #508), its card the event's, Ethereal. One that isn't goes to the discard pile
    /// (CardPileCmd.Add), which no listener the simulator follows hears, as a card not read there (decision #707: a draw that shuffles it in is unknown). They act whether or
    /// not the Ethereal exhausts before them won the fight: DoTurnEndCards asks nothing of the fight's end (both branches, decision #509), and a damage goes
    /// on then (decision #469); only an exhaust returns (CardCmd.Exhaust's IsOverOrEnding).
    /// </summary>
    private static IEnumerable<SimState> CardsActInHand(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (!state.TakesPart(player) || simPlayer is not { TurnEndCards.Count: > 0 }) return new[] { state };
        var cards = simPlayer.TurnEndCards;
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < cards.Count; i++)
        {
            var read = SimModels.Get(cards[i].Card) as ReadModel;
            if (read is not { ActsInHand: true }) continue;
            var at = i;
            var card = cards[i];
            states = Then(states, branch => read.RunInHand(LeavesHand(branch, player), player, at));
            // One that isn't Ethereal goes to the discard pile (CardPileCmd.Add, no discard hooks), as a card not read there (decision #707).
            if (!card.Ethereal && card.EtherealByPasses == null)
            {
                if (DrawsFromPile(state, player) || CountsPiles(state, player)) states = Then(states, branch => new[] { UnreadIntoDiscardPile(branch, player, count: 1) });
                continue;
            }
            var exhausted = (card.Source ?? new SimCard(card.Card, SimCardType.None)) with { Ethereal = true };
            // Its exhaust returns at its start once the fight is ending (CardCmd.Exhaust: IsOverOrEnding), as the next card still acts (decision #509).
            states = Then(states, branch => !EtherealAsItActs(branch, player, card) ? new[] { UnreadIntoDiscardPile(branch, player, count: 1) }
                : !FightOver(branch) ? ProcCardEvent(branch, CardEvent.Exhausted, count: 1, player, indirect: false, card: exhausted, causedByEthereal: true)
                : new[] { branch });
        }
        return states;
    }

    /// <summary>
    /// A card leaves <paramref name="player"/>'s hand as their turn ends (decision #704): an Ethereal card as it exhausts (CardCmd.Exhaust moves it to the
    /// exhaust pile first), a card acting in hand as it goes to the play pile before it acts (DoTurnEndCards: AddTurnEndCardToPlayPileWithDelay, which
    /// ResolveTurnEndCardEffects awaits). What reads the hand after (a draw's room at AfterSideTurnEnd) finds it smaller; a count taken before (Regret's at
    /// its BeforeSideTurnEnd, a field of its copy: decision #503) keeps what it took. The state given, changed.
    /// </summary>
    internal static SimState LeavesHand(SimState state, int player)
    {
        if (state.Player(player) is not { HandCount: > 0 }) return state;
        state.MutablePlayer(player).HandCount--;
        return state;
    }

    /// <summary>
    /// Each player's hand flushed as their turn ends (CombatManager.EndPlayerTurnPhaseTwoInternal: FlushPlayerHand of each player ending their turn whose
    /// creature lives, in player order, before Hook.AfterSideTurnEnd: decision #707). Hook.ShouldFlush asks every listener (the first that says no keeps the
    /// whole hand: Runic Pyramid, Well-Laid Plans, Retain Hand, read from their code); else every card without Retain (CardModel.ShouldRetainThisTurn) goes
    /// to the discard pile (CardPileCmd.Add, no discard hooks). Which cards keep Retain isn't followed card by card (the owner's call), so the hand after it
    /// is a range: none of it, up to SimPlayer.MayRetain (the cards that kept Retain on the board, every card that joined since and every card given Retain
    /// in hand): HandCount that most, SimPlayer.MaybeFlushed all of them, so a read of its size or room that the range changes is unknown
    /// (SimEngine.RoomFor, ReadsHandSize). With none that may keep Retain, the hand is empty. The cards it moves join the discard pile as cards not read
    /// there (a draw that shuffles them in is unknown), as many as may go: a count only its emptiness reads. The hand's lists of cards (SimPlayer.AutoHand)
    /// no longer hold just its cards, and its followed copies are where it isn't known. Hook.AfterFlush (Bookmark's cost on a random retained card) acts on
    /// the next turn alone, which no prediction reaches with your hand (decision #304: the projection leaves it out): it isn't run. Nor is
    /// AfterCardChangedPiles, which CardPileCmd.Add tells for each card and no simulated listener answers.
    /// </summary>
    private static void FlushHands(SimState state)
    {
        foreach (var player in state.PlayerIds)
        {
            if (!state.TurnIsFor(player)) continue; // an extra turn's end: its players' hands alone (decision #927)
            var simPlayer = state.Player(player);
            // Its cards' single-turn flags cleared after the flush (EndOfTurnCleanup), whatever it flushed: Havoc's on your exhaust pile's cards (decision #825).
            if (state.TakesPart(player) && simPlayer is { Died: false }) ExhaustFlagsCleared(state, player);
            if (!state.TakesPart(player) || simPlayer is not { Died: false, HandCount: > 0 } || !ShouldFlush(state, player)) continue;
            var most = simPlayer.HandCount - simPlayer.PlayingFromHand;
            if (most <= 0) continue;
            var kept = Math.Clamp(simPlayer.MayRetain, 0, most);
            UnreadIntoDiscardPile(state, player, count: most);
            var flushed = state.MutablePlayer(player);
            flushed.HandCount = flushed.MaybeFlushed = flushed.MayRetain = kept;
            flushed.RetainIfUpgraded = 0; // the cards that keep no Retain went (decision #709)
            flushed.MaybeSkipped = 0;
            if (flushed.AutoHand != null || flushed.UnplayableHand != null) flushed.HandListsStale = true;
            HandCopiesGo(flushed, SimCopyPile.Unknown);
        }
    }

    /// <summary>Hook.ShouldFlush for <paramref name="player"/>'s hand: no listener says no (Hook.ShouldFlush returns at the first that does).</summary>
    private static bool ShouldFlush(SimState state, int player)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldFlush)) && !model.ShouldFlush(state, owner, player)) return false;
        return true;
    }

    /// <summary>
    /// <paramref name="count"/> cards from <paramref name="player"/>'s hand join their discard pile as cards not read there (decision #707: the flush's, a card
    /// acting in hand once it has acted), where the pile is followed: a draw that shuffles one in is unknown (SimDrawCard.Unread). The state given, changed.
    /// </summary>
    private static SimState UnreadIntoDiscardPile(SimState state, int player, int count)
    {
        // A teammate's discard pile followed by count (decision #730): what a later draw of theirs shuffles in.
        var pile = state.Player(player)?.Draw;
        if (count <= 0 || pile == null) return IntoCountedDiscardPile(state, player, count);
        state.MutablePlayer(player).Draw = pile.WithDiscarded(UnreadFromHand, count);
        return state;
    }

    /// <summary>Why a card of a hand gone to the discard pile as the turn ends isn't read there (decision #707).</summary>
    private const string UnreadTurnEndDiscard = "a card of your hand went to your discard pile as your turn ended, and what it is there isn't read";

    /// <summary>A card of a hand gone to the discard pile as the turn ends, not read there (decision #707).</summary>
    private static readonly SimDrawCard UnreadFromHand = new(UnreadTurnEndDiscard) { Unread = UnreadTurnEndDiscard };

    /// <summary>
    /// Hook.ShouldTakeExtraTurn of each player as the players' turn is over (CombatManager.SwitchFromPlayerToEnemySide, decision #319): every
    /// listener's Early pass, then its own, in the game's listener order; the first that says yes gives that player another turn before the
    /// enemies act, and is kept as its source (SimPlayer.ExtraTurnFrom). Not asked in a branch whose fight is over (the turn loop ends the combat
    /// instead: decision #301), nor of a player who died. The enemy turn is still simulated after it: what happens before the enemies act (an
    /// enemy's death, the lethal tags) is unchanged, and what the enemies would do to that player isn't shown. What each player had lost by then is kept
    /// for the forecast check (SimState.TakenBeforeExtraTurn, decision #912).
    /// </summary>
    private static void ExtraTurns(SimState state)
    {
        if (FightOver(state)) return;
        var comes = false;
        foreach (var player in state.PlayerIds)
        {
            var simPlayer = state.Player(player);
            if (simPlayer is not { Died: false }) continue;
            var source = ExtraTurnSource(state, player);
            if (source != simPlayer.ExtraTurnFrom) state.MutablePlayer(player).ExtraTurnFrom = source;
            comes |= source != null;
        }
        if (!comes) return;
        var taken = new (int Taken, int OstyTaken)[1 + state.Teammates.Count];
        taken[0] = (state.You.Taken, state.You.OstyTaken);
        for (var i = 0; i < state.Teammates.Count; i++) taken[i + 1] = (state.Teammates[i].Taken, state.Teammates[i].OstyTaken);
        state.TakenBeforeExtraTurn = taken;
    }

    /// <summary>
    /// The players no turn's end comes to (decision #487), as the players' turn would end, kept in the branch (SimState.Payouts, SimKeys.NoTurnEnd):
    /// every player where the fight is over (CombatManager's CheckWinCondition after the play ends the combat before EndPlayerTurnPhaseOne's
    /// Hook.BeforeSideTurnEnd, both branches: decision #301), a player out of the fight (dead: their relics and powers hear no hook), and one not taking the
    /// extra turn that ends (decision #927). A payout of
    /// the turn's end (decision #239: Orichalcum's block, Cloak Clasp's, Hailstorm's damage) is neither given up nor set up for them there
    /// (ReadModel.PaidWhere), as a bonus of a next turn that doesn't come isn't (decision #483). One whose hook is asked once the turn's end has won the
    /// fight is the same (ReadModel.TurnEnd: SimKeys.NotAtStake).
    /// </summary>
    private static void NoTurnEnds(SimState state)
    {
        var over = FightOver(state);
        foreach (var player in state.PlayerIds)
            if (over || !state.TurnIsFor(player) || state.Player(player) is not { Died: false, Hp: > 0 }) state.Payouts = state.Payouts.With(SimKeys.NoTurnEnd(player), 1);
    }

    /// <summary>
    /// The bonuses the players' next turn's start pays, judged on the turn's outcome (decision #483: ReadModel.PaysNextTurn, Pocketwatch's draws, Pael's
    /// Tears' energy, Pael's Eye's extra turn): each listener's for its owner, a player, worked out as the players' turn is over (after Hook.ShouldTakeExtraTurn's
    /// ask) and kept in the branch (SimState.Payouts), for its tab against ending the turn now.
    /// </summary>
    private static void NextTurnPayouts(SimState state)
    {
        var listeners = Listeners(state);
        for (var i = 0; i < listeners.Count; i++)
            if (listeners[i].Model is ReadModel { PaysNextTurn: true } read && Who.IsPlayer(listeners[i].Owner)) read.PaidNextTurn(state, listeners[i].Owner);
    }

    /// <summary>Hook.ShouldTakeExtraTurn's answer for <paramref name="player"/>: the name of the first listener that says yes (Early first), or null; without <paramref name="playsKnown"/>, a listener that asks what was played (SimModel.ExtraTurnAsksPlays) isn't asked.</summary>
    private static string? ExtraTurnSource(SimState state, int player, bool playsKnown = true)
    {
        bool Asked(SimModel model) => playsKnown || !model.ExtraTurnAsksPlays;
        var listeners = Listeners(state);
        for (var i = 0; i < listeners.Count; i++)
            if (Asked(listeners[i].Model) && listeners[i].Model.ShouldTakeExtraTurnEarly(state, listeners[i].Owner, player)) return listeners[i].Model.Name;
        for (var i = 0; i < listeners.Count; i++)
            if (Asked(listeners[i].Model) && listeners[i].Model.ShouldTakeExtraTurn(state, listeners[i].Owner, player)) return listeners[i].Model.Name;
        return null;
    }
}
