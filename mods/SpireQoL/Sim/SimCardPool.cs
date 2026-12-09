namespace SpireQoL.Sim;

/// <summary>One card a made card can be (SimCardPool): its class, its canonical type and tags.</summary>
public sealed record SimPoolCard(string Name, SimCardType Type, IReadOnlyList<SimCardTag> Tags);

/// <summary>
/// The cards a made card whose class its code doesn't name can be (decision #682): the pool its roll or pick is drawn from, read from the code that
/// makes it (a character's card pool, a named pool such as the colorless one, every character's, any card; each filtered by type where its code's
/// filter is read, the whole pool where it isn't: the cards it can be are always among these). A question by class, type or tag that every card
/// here answers the same way is settled for the made card (no card in a colorless pool is a Sadness, every card of an Attack pool is an Attack);
/// one they answer differently stays unknown. Immutable and shared: one per pool the adapter reads, its answers kept as they're asked.
/// </summary>
public sealed class SimCardPool
{
    public SimCardPool(IReadOnlyList<SimPoolCard> cards) => Cards = cards;

    /// <summary>Every card it can be, each class once.</summary>
    public IReadOnlyList<SimPoolCard> Cards { get; }

    /// <summary>
    /// How many cards a roll of it is sure to draw from in any run (decision #688): the fewest its pool keeps for combat generation in any unlock state,
    /// single-player or multiplayer, of the types its read filter keeps (a character's pool: the fewest of any character's). 0 where that can't be told
    /// (a filter left out, any card). A roll of up to this many distinct cards (CardFactory.GetDistinctForCombat) gives that many; a first of it is never null.
    /// </summary>
    public int Least { get; init; }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<HistoryQuery, bool?> _answers = new();

    /// <summary>
    /// Whether a made card of this pool passes <paramref name="query"/>'s tests of its card (its class, type and tag): true when every card here
    /// does, false when none does, null when they differ (or there are none to tell).
    /// </summary>
    public bool? Passes(HistoryQuery query) => _answers.GetOrAdd(query, asked =>
    {
        bool? answer = null;
        foreach (var card in Cards)
        {
            var passes = Passes(card, asked);
            if (answer == null) answer = passes;
            else if (answer != passes) return null;
        }
        return answer;
    });

    private static bool Passes(SimPoolCard card, HistoryQuery query) =>
        (query.CardType == SimCardType.None || card.Type == query.CardType)
        && (query.CardTag is not { } tag || card.Tags.Contains(tag))
        && (query.Card is not { } named || card.Name == named.Name);
}
