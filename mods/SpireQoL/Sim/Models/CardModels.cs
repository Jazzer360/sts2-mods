namespace SpireQoL.Sim.Models;

// Cards' own hooks (CardListener): each listens from its owner's piles (SimPlayer.Cards), after its owner's powers and relics
// (decompile v0.113.1). Void's is read from its code (decision #500: ModelKind.Card).

/// <summary>
/// Regret.BeforeSideTurnEnd: a Regret in its owner's hand counts the cards there as their side's turn ends (after their powers' and
/// relics' BeforeSideTurnEnd), and its OnTurnEndInHand deals that many later (SimEngine.CardsActInHand), whatever the hand holds by
/// then (its Ethereal cards exhausted, what their exhausts drew).
/// </summary>
public sealed class RegretCard : CardListener
{
    public override string Name => CardId.Regret.Name;

    /// <summary>Its BeforeSideTurnEnd waits on its owner, a player, taking part: never as the enemies' turn ends.</summary>
    public override bool MayActOnTheEnemiesSide(string hook, int owner) => false;

    public override IEnumerable<SimState> BeforeSideTurnEnd(SimState state, int owner)
    {
        if (!state.EndsTheirTurn(owner) || state.Player(owner) is not { } player || !player.TurnEndCards.Any(card => card.Card == Name)) return One(state);
        var hand = Math.Max(0, SimEngine.ReadsHandSize(state, player).HandCount);
        state.MutablePlayer(owner).TurnEndCards = player.TurnEndCards.Select(card => card.Card == Name ? card with { Amount = hand } : card).ToList();
        return One(state);
    }
}
