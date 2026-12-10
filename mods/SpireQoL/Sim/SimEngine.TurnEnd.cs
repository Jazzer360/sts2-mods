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
    /// OnTurnEndInHand read from its code, for its copy there (decision #503); one that's Ethereal then exhausts at once (ResolveTurnEndCardEffects: CardCmd.Exhaust, causedByEthereal, before the next one acts:
    /// decision #508), its card the event's, Ethereal. One that isn't goes to the discard pile, which nothing the simulator follows hears. They act whether or
    /// not the Ethereal exhausts before them won the fight: DoTurnEndCards asks nothing of the fight's end (both branches, decision #509), and a damage goes
    /// on then (decision #469); only an exhaust returns (CardCmd.Exhaust's IsOverOrEnding).
    /// </summary>
    private static IEnumerable<SimState> CardsActInHand(SimState state, int player)
    {
        if (!state.TakesPart(player) || state.Player(player) is not { TurnEndCards.Count: > 0 } simPlayer) return new[] { state };
        var cards = simPlayer.TurnEndCards;
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < cards.Count; i++)
        {
            if (SimModels.Get(cards[i].Card) is not ReadModel { ActsInHand: true } read) continue;
            var at = i;
            var card = cards[i];
            states = Then(states, branch => read.RunInHand(LeavesHand(branch, player), player, at));
            if (!card.Ethereal && card.EtherealByPasses == null) continue;
            var exhausted = (card.Source ?? new SimCard(card.Card, SimCardType.None)) with { Ethereal = true };
            // Its exhaust returns at its start once the fight is ending (CardCmd.Exhaust: IsOverOrEnding), as the next card still acts (decision #509).
            states = Then(states, branch => EtherealAsItActs(branch, player, card) && !FightOver(branch)
                ? ProcCardEvent(branch, CardEvent.Exhausted, count: 1, player, indirect: false, card: exhausted, causedByEthereal: true)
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
    /// Hook.ShouldTakeExtraTurn of each player as the players' turn is over (CombatManager.SwitchFromPlayerToEnemySide, decision #319): every
    /// listener's Early pass, then its own, in the game's listener order; the first that says yes gives that player another turn before the
    /// enemies act, and is kept as its source (SimPlayer.ExtraTurnFrom). Not asked in a branch whose fight is over (the turn loop ends the combat
    /// instead: decision #301), nor of a player who died. The enemy turn is still simulated after it: what happens before the enemies act (an
    /// enemy's death, the lethal tags) is unchanged, and what the enemies would do to that player isn't shown.
    /// </summary>
    private static void ExtraTurns(SimState state)
    {
        if (FightOver(state)) return;
        foreach (var player in state.PlayerIds)
        {
            if (state.Player(player) is not { Died: false } simPlayer) continue;
            var source = ExtraTurnSource(state, player);
            if (source != simPlayer.ExtraTurnFrom) state.MutablePlayer(player).ExtraTurnFrom = source;
        }
    }

    /// <summary>
    /// The players no turn's end comes to (decision #487), as the players' turn would end, kept in the branch (SimState.Payouts, SimKeys.NoTurnEnd):
    /// every player where the fight is over (CombatManager's CheckWinCondition after the play ends the combat before EndPlayerTurnPhaseOne's
    /// Hook.BeforeSideTurnEnd, both branches: decision #301), and a player out of the fight (dead: their relics and powers hear no hook). A payout of
    /// the turn's end (decision #239: Orichalcum's block, Cloak Clasp's, Hailstorm's damage) is neither given up nor set up for them there
    /// (ReadModel.PaidWhere), as a bonus of a next turn that doesn't come isn't (decision #483). One whose hook is asked once the turn's end has won the
    /// fight is the same (ReadModel.TurnEnd: SimKeys.NotAtStake).
    /// </summary>
    private static void NoTurnEnds(SimState state)
    {
        var over = FightOver(state);
        foreach (var player in state.PlayerIds)
            if (over || state.Player(player) is not { Died: false, Hp: > 0 }) state.Payouts = state.Payouts.With(SimKeys.NoTurnEnd(player), 1);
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

    /// <summary>Hook.ShouldTakeExtraTurn's answer for <paramref name="player"/>: the name of the first listener that says yes (Early first), or null.</summary>
    private static string? ExtraTurnSource(SimState state, int player)
    {
        var listeners = Listeners(state);
        for (var i = 0; i < listeners.Count; i++)
            if (listeners[i].Model.ShouldTakeExtraTurnEarly(state, listeners[i].Owner, player)) return listeners[i].Model.Name;
        for (var i = 0; i < listeners.Count; i++)
            if (listeners[i].Model.ShouldTakeExtraTurn(state, listeners[i].Owner, player)) return listeners[i].Model.Name;
        return null;
    }
}
