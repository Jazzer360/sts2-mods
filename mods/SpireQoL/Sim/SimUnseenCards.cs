using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// Where a teammate's card nobody showed you may be (SimUnseenCards), as far as another player knows: maybe in their hand (any card not seen leaving it);
/// known not there but in their draw pile or their discard pile (a draw, a shuffle and a draw may bring it in); or being played.
/// </summary>
public enum SimUnseenPlace { MaybeInHand, DrawPile, DiscardPile, InPlay }

/// <summary>So many of a teammate's cards of one kind (<paramref name="Kind"/>: its number in the list, the same through a run) in one place, as the card plays from their hand.</summary>
public sealed record SimUnseenCard(int Kind, SimHandCard Card, int Count, SimUnseenPlace Place);

/// <summary>What an upgrade of a teammate's whole hand makes of the cards it could hold: <paramref name="After"/>, where they're still as the board had them (<paramref name="Before"/>).</summary>
public sealed record UnseenUpgrade(SimUnseenCards Before, SimUnseenCards After);

/// <summary>
/// The cards a teammate's hand could hold, as another player knows them (decision #892): what an end-of-turn auto-play from a hand left out of what's shown
/// (Stampede's, Simpleton's; decision #25) picks from. Every card of theirs that wasn't seen leaving their hand for good, whichever pile it's in, so it's the
/// same whatever their hand holds; more than their hand can hold is right (a chance is then a wider range), a card missing never is. Null where they have no such auto-play.
/// Never changed in place (shared between copies of the state).
/// </summary>
public sealed record SimUnseenCards(IReadOnlyList<SimUnseenCard> Cards)
{
    /// <summary>The id every one of these cards plays from the hand with (SimPlay.HandCard): no card of the hand's, whose cards aren't known.</summary>
    public const int HandId = -3_000_000;

    /// <summary>Cards maybe in their hand that no auto-play of theirs takes (an Unplayable card; a Skill, for Stampede), and the ones in their discard pile.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Others { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OthersDiscarded { get; init; }

    /// <summary>Why a card nobody but them could know of may be in their hand (one made there by a roll, one changed unseen): their pick is unknown. Null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Unknown { get; init; }

    /// <summary>Such a card is in their draw pile (a draw may bring it in), or their discard pile (a shuffle first).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnknownInDrawPile { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnknownInDiscardPile { get; init; }

    /// <summary>A pick of theirs has played in this branch: what its play moved between their piles isn't followed, so a later draw may bring in any card.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Played { get; init; }

    /// <summary>What their hand's cards cost changed in this simulation (one free this turn): which of them is the cheapest isn't known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CostsUnknown { get; init; }

    internal SimUnseenCards WithUnknown(string why) => Unknown != null ? this : this with { Unknown = why };

    /// <summary>The cards in the places <paramref name="moves"/> names in the place it gives for them, one entry a kind and place, in the kinds' order.</summary>
    private IReadOnlyList<SimUnseenCard> Moved(Func<SimUnseenPlace, SimUnseenPlace> moves)
    {
        var next = new List<SimUnseenCard>(Cards.Count);
        foreach (var card in Cards) Put(next, card with { Place = moves(card.Place) });
        return next;
    }

    /// <summary>So many cards of a kind put in a place, in the kinds' order and the places' (so what ends alike is alike).</summary>
    private static void Put(List<SimUnseenCard> cards, SimUnseenCard card)
    {
        var at = 0;
        while (at < cards.Count && (cards[at].Kind < card.Kind || cards[at].Kind == card.Kind && cards[at].Place < card.Place)) at++;
        if (at < cards.Count && cards[at].Kind == card.Kind && cards[at].Place == card.Place) cards[at] = cards[at] with { Count = cards[at].Count + card.Count };
        else cards.Insert(at, card);
    }

    /// <summary>They drew a card: any in their draw pile may be in their hand now (any card at all, once a pick of theirs has played).</summary>
    internal SimUnseenCards Drew()
    {
        if (Played) return AnyJoined();
        var joins = Cards.Any(card => card.Place == SimUnseenPlace.DrawPile);
        if (!joins && UnknownInDrawPile == null) return this;
        return this with { Cards = joins ? Moved(place => place == SimUnseenPlace.DrawPile ? SimUnseenPlace.MaybeInHand : place) : Cards, Unknown = Unknown ?? UnknownInDrawPile };
    }

    /// <summary>Their whole hand left it: none of the cards it could hold is there, but any may be drawn again from a pile of theirs.</summary>
    internal SimUnseenCards HandGone() => this with
    {
        Cards = Moved(place => place == SimUnseenPlace.MaybeInHand ? SimUnseenPlace.DrawPile : place), Unknown = null, UnknownInDrawPile = UnknownInDrawPile ?? Unknown,
    };

    /// <summary>Their discard pile was shuffled into their draw pile.</summary>
    internal SimUnseenCards Shuffled() => this with
    {
        Cards = Moved(place => place == SimUnseenPlace.DiscardPile ? SimUnseenPlace.DrawPile : place), Others = Others + OthersDiscarded, OthersDiscarded = 0,
        UnknownInDrawPile = UnknownInDrawPile ?? UnknownInDiscardPile, UnknownInDiscardPile = null,
    };

    /// <summary>A card of any pile of theirs may have joined their hand (a take, one a power sends back).</summary>
    internal SimUnseenCards AnyJoined() => this with
    {
        Cards = Moved(_ => SimUnseenPlace.MaybeInHand), Others = Others + OthersDiscarded, OthersDiscarded = 0, Unknown = Unknown ?? UnknownInDrawPile ?? UnknownInDiscardPile,
    };

    /// <summary>Cards made into their hand, of a kind you know: as their profile plays (one no auto-play of theirs takes: counted), unknown where its play isn't read.</summary>
    internal SimUnseenCards Made(SimDrawCard? profile, int count)
    {
        if (profile == null || profile.Unread != null || profile.Pickable && profile.Auto == null) return WithUnknown(MadeUnknown);
        if (!profile.Pickable) return this with { Others = Others + count };
        var next = Cards.ToList();
        Put(next, new SimUnseenCard(next.Count == 0 ? 0 : next.Max(card => card.Kind) + 1, profile.Auto!.CopyWithId(HandId), count, SimUnseenPlace.MaybeInHand));
        return this with { Cards = next };
    }

    internal const string MadeUnknown = "a teammate's end-of-turn auto-play from their hand, where a card was made that isn't read";

    /// <summary>One card of the kind picked, being played: out of their hand.</summary>
    internal SimUnseenCards Picked(SimUnseenCard picked)
    {
        var next = Cards.Where(card => card != picked).ToList();
        if (picked.Count > 1) Put(next, picked with { Count = picked.Count - 1 });
        Put(next, picked with { Count = 1, Place = SimUnseenPlace.InPlay });
        return this with { Cards = next };
    }

    /// <summary>The pick has played: its card is in a pile of theirs (wherever its play sent it, one a draw may bring back at the most).</summary>
    internal SimUnseenCards Resolved() => this with { Cards = Moved(place => place == SimUnseenPlace.InPlay ? SimUnseenPlace.DrawPile : place), Played = true };

    /// <summary>Their hand held none of the cards <paramref name="takes"/> names (a pick due that plays nothing): they're in a pile of theirs.</summary>
    internal SimUnseenCards NoneInHand(Func<SimHandCard, bool> takes)
    {
        var next = new List<SimUnseenCard>(Cards.Count);
        foreach (var card in Cards) Put(next, card.Place == SimUnseenPlace.MaybeInHand && takes(card.Card) ? card with { Place = SimUnseenPlace.DrawPile } : card);
        return this with { Cards = next };
    }

    /// <summary>The same cards in the same places, by what tells two states apart.</summary>
    internal bool SameAs(SimUnseenCards other)
    {
        if (ReferenceEquals(this, other)) return true;
        var (mine, theirs) = (new BranchKey(), new BranchKey());
        Hash(ref mine);
        other.Hash(ref theirs);
        return mine.Value == theirs.Value;
    }

    internal void Hash(ref BranchKey key)
    {
        key.Add(-892); key.Add(Others); key.Add(OthersDiscarded); key.Add((Played ? 1 : 0) + (CostsUnknown ? 2 : 0));
        key.Add(Unknown == null ? 0 : Unknown.GetHashCode()); key.Add(UnknownInDrawPile == null ? 0 : 1); key.Add(UnknownInDiscardPile == null ? 0 : 1);
        for (var i = 0; i < Cards.Count; i++) { key.Add(Cards[i].Kind * 8L + (int)Cards[i].Place); key.Add(Cards[i].Count); }
    }
}
