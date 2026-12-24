namespace SpireQoL.Sim;

/// <summary>
/// What about a card in your draw or discard pile matters if you draw it now (decision #90): its profile. Cards with the same
/// profile are interchangeable, so a draw branches once per profile, weighted by how many cards have it; everything that
/// doesn't matter is one plain profile. The adapter fills only what matters on this board (Status only with Iteration, Ethereal
/// only with Pagestorm...), so most piles are one or two profiles.
/// </summary>
public sealed record SimDrawCard(string Key)
{
    /// <summary>It acts in hand at the end of your turn (Burn, Regret...): SimEngine.ActsInHandAtTurnEnd.</summary>
    public TurnEndCard? TurnEnd { get; init; }
    /// <summary>
    /// The card class it listens as, where that class has a model of its own (decision #500: SimPlayer.Cards, a card read from its code), whose hooks ask
    /// whether the card drawn is theirs (`card == this`: HookFact.EventIsThisCard; Void's energy as it's drawn); null for any other card.
    /// </summary>
    public string? Listens { get; init; }
    /// <summary>It acts when it's exhausted (SimPlayer.ExhaustingInHand once drawn; its HandCard is set then).</summary>
    public ExhaustingCard? Exhausting { get; init; }
    /// <summary>
    /// What it is in your exhaust pile once a pick, a roll or a take of your hand exhausts it (decision #735), while a card on the board auto-plays cards
    /// from there (Eidolon, Knife Trap: SimPileAutoPlays.ExhaustCards): its exhausted profile where such a source lists it (its AutoPlayedBy), else
    /// <see cref="UnlistedExhausted"/>, the one profile of every card none lists (their order there changes nothing). Null where that pile isn't followed by
    /// card: one exhausted from your hand then joins only its count.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimDrawCard? Exhausted { get; init; }

    /// <summary>The exhausted profile of a card no auto-play of your exhaust pile lists (<see cref="Exhausted"/>): nothing about it there is followed.</summary>
    public static readonly SimDrawCard UnlistedExhausted = new("exhausted, listed by nothing");

    /// <summary>Its <see cref="Exhausted"/> profile is one an auto-play of your exhaust pile may list (any but <see cref="UnlistedExhausted"/>).</summary>
    internal bool ListedOnceExhausted => Exhausted is { } exhausted && !ReferenceEquals(exhausted, UnlistedExhausted);
    /// <summary>Ethereal, and it exhausts at the end of your turn (Feel No Pain, Charon's Ashes...).</summary>
    public bool Fading { get; init; }
    /// <summary>
    /// Ethereal only through a listener's keyword pass (Hex's: decision #481), its facts the pass asks of it once it's in your hand (SimPlayer.KeywordFading);
    /// null: Ethereal of its own, or not at all.
    /// </summary>
    public SimCard? KeywordFading { get; init; }
    /// <summary>A Status (Iteration draws on the first one drawn each turn).</summary>
    public bool Status { get; init; }
    /// <summary>Ethereal (Pagestorm draws on each one drawn).</summary>
    public bool Ethereal { get; init; }
    /// <summary>
    /// Its tags among those a draw hook of its owner's listeners tests (HookFact.CardTag of the card drawn: Hellraiser's Strike, decision #718), so cards
    /// that differ there stay apart; null where no listener asks.
    /// </summary>
    public IReadOnlyList<SimCardTag>? Tags { get; init; }

    /// <summary>It has an affliction, kept where a draw hook on the board afflicts the cards drawn (decision #891: a card with one refuses another); false where none does.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Afflicted { get; init; }

    /// <summary>
    /// This card once <paramref name="affliction"/> is put on it (SimEngine.AfflictDrawnCard): a profile of its own, each of its built plays the afflicted
    /// card's, which a listener's ShouldPlay and play hooks ask, and its cost's facts with it.
    /// </summary>
    public SimDrawCard WithAffliction(SimAffliction affliction) => this with
    {
        Key = Key + "|now " + affliction, Afflicted = true, Auto = Auto?.WithAffliction(affliction), FromPile = FromPile?.WithAffliction(affliction),
        FromPileUpgraded = FromPileUpgraded?.WithAffliction(affliction), PlaysItself = PlaysItself?.WithAffliction(affliction),
        Costed = Costed is { } costed ? costed with { Affliction = affliction } : null, UpgradedTo = UpgradedTo?.WithAffliction(affliction),
    };

    /// <summary>It has <paramref name="tag"/> among <see cref="Tags"/>.</summary>
    public bool HasTag(SimCardTag tag)
    {
        var tags = Tags;
        if (tags == null) return false;
        for (var i = 0; i < tags.Count; i++) if (tags[i] == tag) return true;
        return false;
    }
    /// <summary>Stampede or Simpleton could pick it once it's in your hand; Auto is how it plays (null: not simulated).</summary>
    public bool Pickable { get; init; }
    public SimHandCard? Auto { get; init; }
    /// <summary>
    /// How it plays when auto-played from the pile itself (CardPileCmd.AutoPlayFromDrawPile: Havoc, Cascade, The Devil, Lost Lute),
    /// while something that does that is in your hand or on you, or it does that itself (<see cref="ActsFromTop"/>): as built for a card that isn't in your hand (no hand card, its hand
    /// delta its own). No plays: it goes to the discard pile unplayed (Unplayable, or aimed at a teammate). Null: not simulated (`?`).
    /// FromPileUpgraded: the same, upgraded first (The Devil+).
    /// </summary>
    public SimHandCard? FromPile { get; init; }
    public SimHandCard? FromPileUpgraded { get; init; }
    /// <summary>
    /// How it plays when its own hook plays it (decision #553: Howl from Beyond's CardCmd.AutoPlay of itself from its owner's exhaust pile as their turn
    /// ends: SimEngine.CopyPlaysItself), built for every copy of such a class wherever it is, as a pile's card's (no hand card, its hand delta 0). Null:
    /// its class plays itself by no hook of its own, or its play isn't built (`?` where it plays).
    /// </summary>
    public SimHandCard? PlaysItself { get; init; }
    /// <summary>
    /// A shuffle puts it on top: its enchantment's ModifyShuffleOrder moves it to the front (ModelSpec.OnTopWhenShuffled, read from its code:
    /// Perfect Fit's).
    /// </summary>
    public bool OnTopWhenShuffled { get; init; }
    /// <summary>
    /// It can be upgraded, and something about it is followed (it isn't <see cref="Plain"/>): an upgrade of its pile (SimPlayer.PilesUpgraded) makes it
    /// unknown once drawn, taken or played from there, and once in your hand it counts among the cards an upgrade there could change
    /// (SimPlayer.UpgradableAtTurnEnd) when it acts as the turn ends.
    /// </summary>
    public bool Upgradable { get; init; }
    /// <summary>
    /// Nothing about it is followed, and it can be upgraded (decision #683), while a card of yours upgrades random cards of your discard pile among those
    /// that can be (Drain Power): a roll of those takes it, never a plain card that can't be. It's still <see cref="Plain"/>; upgraded, it's its
    /// <see cref="UpgradedTo"/> (its upgraded copy's profile).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool PlainUpgradable { get; init; }
    /// <summary>
    /// I Am Invincible (IAmInvincible.AfterAutoPostPlayPhaseEntered): it plays itself when it's the top card of its owner's draw pile as their turn ends
    /// (CardPileCmd.AutoPlayFromDrawPile, then CardCmd.AutoPlay of it: decision #657), as <see cref="FromPile"/> builds it, a card play with its block through
    /// the block math as it lands and its card's own hooks (a listener's ShouldPlay asks its card, its type and affliction: decision #476).
    /// </summary>
    public bool ActsFromTop { get; init; }
    /// <summary>Its type, while a card in your hand acts on the type of a card it draws (Escape Plan, Pillage: decision #118); else None.</summary>
    public SimCardType Type { get; init; }
    /// <summary>
    /// It costs 0 as the game showed it before the play (CostModifiers.All in its pile, not X), while a card in your hand acts on that (Scrape discards
    /// the rest: decision #118); null otherwise. Where <see cref="LocalCost"/> and <see cref="Costed"/> are read, what it costs once drawn is worked
    /// out in your hand as the state stands then (SimEngine.LiveCost, decision #381), and this stands only for a card read before that rule.
    /// <see cref="Sly"/>: it's Sly then.
    /// </summary>
    public bool? Free { get; init; }
    /// <summary>Its cost before global modifiers (SimHandCard.LocalCost), while <see cref="Free"/> is asked of it; null for an X cost or otherwise.</summary>
    public int? LocalCost { get; init; }
    /// <summary>
    /// Its enchantment's class where it listens from its card's place (decision #725: ReadModel.ListensAsAnEnchantment), as its hooks ask whether the card
    /// drawn is its own (HookFact.EventIsThisCard): Slither's roll of its cost as it's drawn into your hand, carried only while its cost is read once drawn
    /// (<see cref="Auto"/> for Simpleton's pick, <see cref="LocalCost"/> for Scrape's test: ReadModel.OnlyRollsItsDrawnCost). Null otherwise.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Enchantment { get; init; }
    /// <summary>What the cost passes test of it (SimHandCard.Card), with <see cref="LocalCost"/>.</summary>
    public SimCard? Costed { get; init; }
    /// <summary>
    /// It's Sly (it plays itself as it's discarded from your hand), while a card in your hand reads costs (Scrape: a Sly card it draws and discards plays
    /// itself, decision #700) or discards from your hand (decision #441: a pick that discards it plays it), SimEngine.SlyPlays, as its play from the pile,
    /// FromPile, is built.
    /// </summary>
    public bool Sly { get; init; }
    /// <summary>
    /// The filtered takes from your hand that would take it once it's there (TakeFromHandAction.Filter: Second Wind's non-Attacks, The
    /// Hermit's Curse), while a card in your hand takes that way (decision #189); null otherwise.
    /// </summary>
    public IReadOnlyList<string>? TakenBy { get; init; }

    /// <summary>
    /// The mark in <see cref="TakenBy"/> beside a filtered take's key where its test of this card couldn't be read (decision #448): the card counts for the
    /// take as before, but which cards the take takes isn't known.
    /// </summary>
    public static string TestUnread(string filter) => "?" + filter;

    /// <summary>
    /// The mark before a filtered take's key for its take of every pile's cards (Flak Cannon's statuses in your hand, draw and discard piles), beside its key
    /// for its hand's share: a card's <see cref="TakenBy"/> holds the key alone (a card made during the play, both).
    /// </summary>
    public const string EveryPile = "all:";

    /// <summary>
    /// Whether the filtered take <paramref name="filter"/> takes this card, by its <see cref="TakenBy"/> (decision #448): null where its test couldn't be read.
    /// By index and length: no allocation.
    /// </summary>
    public bool? TakenByFilter(string filter)
    {
        var keys = TakenBy;
        if (keys == null) return false;
        var taken = false;
        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if (key.Length == filter.Length + 1 && key[0] == '?' && string.CompareOrdinal(key, 1, filter, 0, filter.Length) == 0) return null;
            if (key == filter) taken = true;
        }
        return taken;
    }

    /// <summary>
    /// The auto-plays of cards in your piles whose filter lets it through (AutoPlayCardsAction.Key; the key and "?" when the filter can't be asked of it),
    /// while a card on the board auto-plays cards from a pile this one can be in (decision #360); null otherwise.
    /// </summary>
    public IReadOnlyList<string>? AutoPlayedBy { get; init; }
    /// <summary>
    /// Its profile once upgraded (its upgraded copy's, read at the board while a card of yours upgrades every card of your draw or discard pile: decision
    /// #363), for one an upgrade could change (Upgradable); null when that isn't read (an upgrade of its pile then makes it unknown: SimPlayer.PilesUpgraded).
    /// </summary>
    public SimDrawCard? UpgradedTo { get; init; }
    /// <summary>
    /// Why what it is isn't known (a card played from your hand put on top of your draw pile with no profile read for it: SimEngine.PlayedOntoDrawPile);
    /// null for a card read. Its count is right; drawn or taken into your hand, it makes the branch unknown.
    /// </summary>
    public string? Unread { get; init; }

    /// <summary>
    /// It keeps Retain through the hand's flush as the turn ends (CardModel.ShouldRetainThisTurn as the adapter reads it: its own Retain, its enchantment's,
    /// a keyword pass's on the board): once it joins your hand it's one of the cards that may (SimPlayer.MayRetain, decision #709). False: it doesn't, unless
    /// something on its owner gives a card Retain as it joins (SimEngine.RetainGivenAsItJoins).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Retains { get; init; }

    /// <summary>
    /// It doesn't keep Retain, and its upgrade gives it Retain (decision #709: its OnUpgrade's AddKeyword, read by upgrading a copy of its class: Dredge,
    /// Scrawl): once it joins your hand it's one of the cards an upgrade of your hand gives Retain (SimPlayer.RetainIfUpgraded).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RetainsUpgraded { get; init; }

    /// <summary>
    /// Nothing about it is followed (every field but its key at its default: the adapter's plain profile): moving it changes only a
    /// pile's count. A choice inside a play takes such a card when it can (decision #167).
    /// </summary>
    public bool Plain => this == new SimDrawCard(Key)
    {
        PlainUpgradable = PlainUpgradable, UpgradedTo = PlainUpgradable ? UpgradedTo : null,
        // A card no auto-play of your exhaust pile lists is plain there too (decision #735): it isn't a way of picking of its own.
        Exhausted = ReferenceEquals(Exhausted, UnlistedExhausted) ? Exhausted : null,
    };
}

/// <summary>Cards of one profile in a pile, and how many.</summary>
public sealed record SimDrawGroup(SimDrawCard Card, int Count);

/// <summary>
/// The piles a player's card can be in, in the order the game tells their cards a hook (PlayerCombatState.AllPiles: hand, draw, discard, exhaust,
/// play), and Unknown: a copy the simulation lost track of (decision #549). Unfollowed: a copy in its owner's hand, draw or discard pile, which of them not
/// followed (decision #553: a teammate's, whose piles the simulation doesn't follow by card and whose hand is theirs), in no pile it follows to the end.
/// </summary>
public enum SimCopyPile { Hand, Draw, Discard, Unfollowed, Exhaust, Play, Unknown }

/// <summary>
/// A copy of a card class whose own hooks act wherever it is (decision #549: SimPlayer.Copies), by its profile (its class its Listens) and its pile:
/// the one a hook's run is for (HookArgs.PileCopy), and a copy held in its owner's hand, exhaust or play pile.
/// </summary>
public sealed record SimFollowedCopy(SimDrawCard Card, SimCopyPile Pile);

/// <summary>
/// A copy as a pass over every followed copy of a player's lists it, in the game's order of their cards (decision #550: SimEngine.PileCopies), the one
/// a run of a card's own hook is for (HookArgs.PileCopy).
/// </summary>
/// <param name="Copy">The copy and the pile it's in.</param>
/// <param name="OrderUnknown">Its place among the copies of its pile listed with it isn't known (the draw pile's unordered rest, the hand, a discard pile
/// whose order isn't kept), and some of those differ from it: which of them comes first isn't known.</param>
public sealed record SimListedCopy(SimFollowedCopy Copy, bool OrderUnknown);

/// <summary>
/// A player's exhaust pile followed card by card (SimPlayer.ExhaustCards, TRACKER "Your exhaust pile's cards kept twice"): its cards in the pile's order.
/// Never changed in place (shared between copies of the state).
/// </summary>
/// <param name="Cards">The cards followed there, in the pile's order.</param>
public sealed record SimExhaustList(IReadOnlyList<SimExhaustedCard> Cards)
{
    /// <summary>
    /// Every card of the pile was read at the board, as a card on the board auto-plays cards from there (Eidolon, Knife Trap: decision #360): the list is
    /// every card of the pile while its count is SimPlayer.ExhaustPile (a card exhausted that joined only the count leaves it behind). False: the list holds
    /// only the cards followed there for another reason, the rest counted.
    /// </summary>
    public bool Whole { get; init; }
    /// <summary>Cards in the pile were upgraded in this simulation (UpgradeCardsAction) where one's upgraded profile isn't read: one of the list that could be isn't known then.</summary>
    public bool Upgraded { get; init; }

    /// <summary>The list with <paramref name="cards"/> as its cards, the rest as it is.</summary>
    internal SimExhaustList With(IReadOnlyList<SimExhaustedCard> cards) => this with { Cards = cards };

    /// <summary>The list with <paramref name="card"/> at its end (the pile's top).</summary>
    internal SimExhaustList Appended(SimExhaustedCard card) => With(new List<SimExhaustedCard>(Cards) { card });

    /// <summary>The first of its cards that is <paramref name="listedKey"/> there (SimExhaustedCard.Listed), in the pile's order; -1 for none.</summary>
    internal int IndexOfListed(string listedKey)
    {
        for (var i = 0; i < Cards.Count; i++)
            if (Cards[i].Listed.Key == listedKey) return i;
        return -1;
    }

    /// <summary>The first followed copy of <paramref name="pileKey"/> there (SimExhaustedCard.Pile), in the pile's order; -1 for none.</summary>
    internal int IndexOfCopy(string pileKey)
    {
        for (var i = 0; i < Cards.Count; i++)
            if (Cards[i].Pile is { } pile && pile.Key == pileKey && Cards[i].IsCopy) return i;
        return -1;
    }

    /// <summary>
    /// The list without its card at <paramref name="at"/>. The card after it, where it went there with that one in an order not held, is first of what's left
    /// of that group, unless the one taken wasn't (SimExhaustedCard.AfterUnordered).
    /// </summary>
    internal SimExhaustList Without(int at)
    {
        var left = new List<SimExhaustedCard>(Cards.Count);
        for (var i = 0; i < Cards.Count; i++)
        {
            if (i == at) continue;
            left.Add(i == at + 1 && Cards[i].AfterUnordered && !Cards[at].AfterUnordered ? Cards[i] with { AfterUnordered = false } : Cards[i]);
        }
        return With(left);
    }

    /// <summary>An empty list of the cards followed there for another reason than the pile's auto-plays (not Whole): a followed copy's.</summary>
    internal static readonly SimExhaustList Followed = new(Array.Empty<SimExhaustedCard>());

    internal void Hash(ref BranchKey key)
    {
        key.Add(Cards.Count * 4 + (Whole ? 1 : 0) + (Upgraded ? 2 : 0));
        foreach (var card in Cards) card.Hash(ref key);
    }
}

/// <summary>
/// A card in a player's exhaust pile as SimExhaustList follows it.
/// </summary>
/// <param name="Listed">
/// What it is there to the pile's auto-plays (decision #735: its exhausted profile, SimDrawCard.Exhausted; SimDrawCard.UnlistedExhausted for one no auto-play
/// of that pile lists; <see cref="UnreadListed"/> where that isn't read). In a list that isn't Whole (no such auto-play on the board), a followed copy's
/// own profile.
/// </param>
public sealed record SimExhaustedCard(SimDrawCard Listed)
{
    /// <summary>
    /// Its profile in your other piles (what your draw and discard piles hold it as): a followed copy's (decision #549: its class's own hooks run for it
    /// there, SimEngine.PileCopies' view of the list; it joins your hand as it, SimEngine.CopyToHand), and a card the pile's auto-plays may list (it goes to
    /// your discard pile as it once one plays it: SimEngine.PlayFromExhaust). Null for any other card (none of the pile's plays takes it).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimDrawCard? Pile { get; init; }
    /// <summary>
    /// It went there with the card before it in an order the simulation doesn't hold (several picked, your whole hand, a filtered take's cards): which of
    /// them is first isn't known where they differ (SimEngine.PileCopies' OrderUnknown, the pile's auto-plays).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool AfterUnordered { get; init; }
    /// <summary>
    /// It still carries Havoc's ExhaustOnNextPlay (decision #825): CardPileCmd.AutoPlayFromDrawPile set it, and CardCmd.AutoPlay didn't play it, so
    /// CardModel.MoveToResultPileWithoutPlaying exhausted it without clearing it (both branches). A play of it from here exhausts it again (its result
    /// location clears it), and so does an auto-play that doesn't play it; PlayerCombatState.EndOfTurnCleanup clears it as its owner's turn ends.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExhaustOnNextPlay { get; init; }

    /// <summary>What a card exhausted is there where the pile's auto-plays are on the board and its exhausted profile isn't read: a play from there is unknown.</summary>
    public static readonly SimDrawCard UnreadListed = new("exhausted, not read") { Unread = "a card exhausted whose profile there isn't read" };

    /// <summary>A followed copy (its class's own hooks act wherever it is: SimEngine.FollowsCopies).</summary>
    internal bool IsCopy => Pile != null && SimEngine.FollowsCopies(Pile.Listens);

    internal void Hash(ref BranchKey key)
    {
        key.Add(Listed.Key.GetHashCode());
        key.Add((Pile?.Key.GetHashCode() ?? 0) * 2 + (AfterUnordered ? 1 : 0));
        if (ExhaustOnNextPlay) key.Add(-825);
    }
}

/// <summary>
/// Cards of the draw pile's unordered rest that a take of every pile's cards has exhausted while it's still taking (Flak Cannon's statuses, decision #889):
/// the take goes through the pile from its top, so each one gone was the first of its kind left there, and where they were says something of the order of
/// what's left. Which of them went isn't kept (every one of them goes by the take's end): the rest's groups still hold them.
/// </summary>
/// <param name="Filter">The take's filter (SimDrawCard.TakenBy): the cards it takes.</param>
/// <param name="First">How many of the first of its cards, from the top of the rest, are gone: a draw finds the first card that isn't one of them.</param>
/// <param name="Anywhere">How many are gone whose places say nothing of the order of what's left: passed by a draw since, or taken in another pile's order.</param>
public sealed record SimGoneFromRest(string Filter, int First, int Anywhere)
{
    [System.Text.Json.Serialization.JsonIgnore] public int Count => First + Anywhere;
}

/// <summary>Cards of a draw pile's unordered rest an auto-play has taken and not played yet (SimDrawPile.Reserved).</summary>
/// <param name="Count">How many.</param>
/// <param name="Reads">Whether the pile's cards were read since, which of them are reserved not being settled.</param>
internal sealed record SimReserved(int Count, SimPileReads Reads);

/// <summary>Whether a pile's cards were read (SimDrawPile.Rest) during one card's play, on every branch of that play.</summary>
internal sealed class SimPileReads
{
    internal bool Read;
}

/// <summary>
/// The cards an auto-play under way took off the top of a player's draw pile (CardPileCmd.AutoPlayFromDrawPile), in the play pile until each is played, in
/// their order: groups one after another, a group's cards in any order (a known top card is a group of one; the whole of an unordered rest is one group).
/// After them come the ones still counted in the pile's rest (SimDrawPile.Reserved).
/// </summary>
/// <param name="Groups">The cards it knows by what they are, the next one of the first group.</param>
/// <param name="Around">The auto-play one of whose cards this one is; null for none.</param>
internal sealed record SimTakenCards(IReadOnlyList<IReadOnlyList<SimDrawGroup>> Groups, SimTakenCards? Around)
{
    /// <summary>With <paramref name="cards"/>, in any order among themselves, after the ones it has.</summary>
    internal SimTakenCards With(IReadOnlyList<SimDrawGroup> cards) => this with { Groups = new List<IReadOnlyList<SimDrawGroup>>(Groups) { cards } };

    /// <summary>Without one card of the first group's profile at <paramref name="index"/>.</summary>
    internal SimTakenCards WithoutNext(int index)
    {
        var next = Groups[0].Select((group, at) => at == index ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList();
        return this with { Groups = (next.Count > 0 ? new[] { (IReadOnlyList<SimDrawGroup>)next } : Array.Empty<IReadOnlyList<SimDrawGroup>>()).Concat(Groups.Skip(1)).ToList() };
    }

    internal void Hash(ref BranchKey key)
    {
        key.Add(-904 - Groups.Count);
        foreach (var cards in Groups)
        {
            key.Add(cards.Count);
            foreach (var group in cards) { key.Add(group.Card.Key.GetHashCode()); key.Add(group.Count); }
        }
        Around?.Hash(ref key);
    }
}

/// <summary>
/// Your draw pile as a perfect memory knows it (decision #90): cards known to be on top, in order (placed there), then the rest,
/// whose contents are known (the game lets you view the pile) but not their order; and your discard pile, shuffled in when the
/// draw pile runs out. Never changed in place (shared between branches): each draw makes a new one.
/// </summary>
public sealed class SimDrawPile
{
    public List<SimDrawCard> Top { get; init; } = new();
    /// <summary>
    /// The cards in no known order, by profile. Reading them while an auto-play has cards of them reserved (<see cref="Reserved"/>) says so on it: which of
    /// them are still in the pile isn't settled then, and the auto-play settles it and plays its card again (SimEngine.PlayNextTaken).
    /// </summary>
    public List<SimDrawGroup> Rest
    {
        get
        {
            if (Reserved != null) Reserved.Reads.Read = true;
            return _rest;
        }
        init => _rest = value;
    }
    private readonly List<SimDrawGroup> _rest = new();
    /// <summary>The unordered cards with the reserved ones among them, for what any of them is as likely to be: the next card drawn, the next one of the auto-play's.</summary>
    internal List<SimDrawGroup> RestWithReserved => _rest;
    public List<SimDrawGroup> Discard { get; init; } = new();

    /// <summary>
    /// The copies of the card classes followed through their piles (decision #549: SimEngine.FollowsCopies) in the discard pile, by profile, in the pile's
    /// order (decision #550: CardPile's, first in first, as CardPileCmd.Add puts a card at its bottom and a hook tells its cards from the first), which a
    /// player sees and a perfect memory keeps; null where it isn't kept (a pile built without it, a move whose order isn't known). Read through
    /// <see cref="KnownDiscardOrder"/>, which knows the order of a discard pile whose followed copies are all of one profile without it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimDrawCard>? DiscardOrder { get; init; }

    /// <summary>
    /// How many of the known top's first cards are only held there for a play to put back on top once the shuffle's listeners are done (decision #722: Ki
    /// Chant's short pile, <see cref="ShuffledBeneath"/>): in the game they're shuffled in with the discard pile when AfterShuffle runs, so until then they
    /// are no known top. A card a listener takes from the pile is one of them by its share of its profile's copies (Stratagem's pick: the selection shows
    /// the pile unordered), and a card made at a random spot never lands among them. 0 outside that window (SimEngine's shuffle puts them back).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int MixedTop { get; init; }

    /// <summary>The cards of the rest a take of every pile's cards has exhausted so far (decision #889); null outside such a take.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SimGoneFromRest? Gone { get; init; }

    /// <summary>
    /// Cards an auto-play under way took off the top of the rest and hasn't played yet (CardPileCmd.AutoPlayFromDrawPile takes them all before it plays
    /// one): how many of the rest's cards they are, which of them not settled. Each is as likely to be any card there as the next one drawn is, so nothing
    /// needs to know until the pile's cards are read (<see cref="Rest"/>) or run out (SimEngine.SettleReserved). Null outside such an auto-play.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal SimReserved? Reserved { get; init; }

    public int RestCount => _rest.Sum(group => group.Count) - (Gone?.Count ?? 0) - (Reserved?.Count ?? 0);
    public int Count => Top.Count + RestCount;
    public int DiscardCount => Discard.Sum(group => group.Count);

    /// <summary>
    /// The followed copies of the discard pile in its order (<see cref="DiscardOrder"/>, where it holds what the pile holds; else the one profile they all
    /// are, however many); empty for none; null where their order isn't known.
    /// </summary>
    internal IReadOnlyList<SimDrawCard>? KnownDiscardOrder()
    {
        var followed = 0;
        SimDrawCard? only = null;
        var several = false;
        foreach (var group in Discard)
        {
            if (group.Card.Listens == null || !SimEngine.FollowsCopies(group.Card.Listens)) continue;
            followed += group.Count;
            if (only == null) only = group.Card;
            else if (only.Key != group.Card.Key) several = true;
        }
        if (followed == 0) return Array.Empty<SimDrawCard>();
        if (DiscardOrder is { } order && order.Count == followed && HoldsAsTheGroups(order)) return order;
        return several ? null : Enumerable.Repeat(only!, followed).ToList();
    }

    /// <summary>The order lists each followed profile of the discard pile as many times as its group holds it.</summary>
    private bool HoldsAsTheGroups(IReadOnlyList<SimDrawCard> order)
    {
        foreach (var group in Discard)
        {
            if (group.Card.Listens == null || !SimEngine.FollowsCopies(group.Card.Listens)) continue;
            var listed = 0;
            foreach (var card in order) if (card.Key == group.Card.Key) listed++;
            if (listed != group.Count) return false;
        }
        return true;
    }

    /// <summary>
    /// The discard pile's order once one copy of <paramref name="card"/>'s profile has left it, where which one left doesn't change it: every copy of its
    /// profile there is next to the others (any one taken leaves the same order); otherwise not known (null).
    /// </summary>
    private IReadOnlyList<SimDrawCard>? OrderWithoutOne(SimDrawCard card)
    {
        if (card.Listens == null || !SimEngine.FollowsCopies(card.Listens)) return DiscardOrder;
        var order = KnownDiscardOrder();
        if (order == null) return null;
        var first = -1;
        var last = -1;
        for (var i = 0; i < order.Count; i++)
        {
            if (order[i].Key != card.Key) continue;
            if (first < 0) first = i;
            else if (i != last + 1) return null;
            last = i;
        }
        if (first < 0) return order;
        var left = order.ToList();
        left.RemoveAt(first);
        return left;
    }

    /// <summary>The top card drawn.</summary>
    internal SimDrawPile WithoutTop() => WithoutTopAt(0);

    /// <summary>The known top card at <paramref name="index"/> taken out (the cards above it stay on top, in order).</summary>
    internal SimDrawPile WithoutTopAt(int index) => new() { Top = Top.Where((_, at) => at != index).ToList(), Rest = _rest, Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = index < MixedTop ? MixedTop - 1 : MixedTop, Gone = Gone, Reserved = Reserved };

    /// <summary>The same pile with <paramref name="count"/> of its rest's cards reserved for an auto-play (none: 0), whose reads are said on <paramref name="reads"/>.</summary>
    internal SimDrawPile WithReserved(int count, SimPileReads reads) => new()
    {
        Top = Top, Rest = _rest, Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop, Gone = Gone, Reserved = count > 0 ? new SimReserved(count, reads) : null,
    };

    /// <summary>The same pile with <paramref name="gone"/> as the cards of its rest a take of every pile's cards has exhausted (none: null).</summary>
    internal SimDrawPile WithGone(SimGoneFromRest gone) => new()
    {
        Top = Top, Rest = Rest, Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop, Gone = gone.Count > 0 ? gone : null,
    };

    /// <summary>The same pile with <paramref name="rest"/> as its rest, none of it gone.</summary>
    internal SimDrawPile WithRest(List<SimDrawGroup> rest) => new() { Top = Top, Rest = rest, Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop };

    /// <summary>One card of the group at <paramref name="groupIndex"/> drawn from the rest.</summary>
    internal SimDrawPile WithoutOneOf(int groupIndex) => new()
    {
        Top = Top,
        Rest = _rest.Select((group, index) => index == groupIndex ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList(),
        Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved,
    };

    /// <summary>
    /// One card of the discard pile's group at <paramref name="groupIndex"/> taken out: a followed copy's order kept where which copy of its profile left
    /// doesn't change it (OrderWithoutOne).
    /// </summary>
    internal SimDrawPile WithoutOneDiscarded(int groupIndex) => new()
    {
        Top = Top, Rest = _rest, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved,
        Discard = Discard.Select((group, index) => index == groupIndex ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList(),
        DiscardOrder = OrderWithoutOne(Discard[groupIndex].Card),
    };

    /// <summary>
    /// The followed copy at <paramref name="orderIndex"/> of the discard pile's order (KnownDiscardOrder, which the caller read) taken out (decision #550:
    /// a copy a pass over every copy runs for, SimEngine.CopyToHand), from its group too.
    /// </summary>
    internal SimDrawPile WithoutDiscardedAt(IReadOnlyList<SimDrawCard> order, int orderIndex)
    {
        var key = order[orderIndex].Key;
        var left = order.ToList();
        left.RemoveAt(orderIndex);
        return new()
        {
            Top = Top, Rest = _rest, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved,
            Discard = Discard.Select(group => group.Card.Key == key ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList(),
            DiscardOrder = left,
        };
    }

    /// <summary>The same pile with its discard pile's order of followed copies not known (null) from here.</summary>
    internal SimDrawPile WithDiscardOrderUnknown() => new() { Top = Top, Rest = _rest, Discard = Discard, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved };

    /// <summary>A card put among the known top cards, at <paramref name="index"/> (the ones above it stay above).</summary>
    internal SimDrawPile WithTopAt(int index, SimDrawCard card)
    {
        var top = new List<SimDrawCard>(Top);
        top.Insert(index, card);
        return new() { Top = top, Rest = _rest, Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = index < MixedTop ? MixedTop + 1 : MixedTop, Gone = Gone, Reserved = Reserved };
    }

    /// <summary>A card put somewhere in the unordered rest.</summary>
    internal SimDrawPile WithInRest(SimDrawCard card) => new()
    {
        Top = Top,
        Rest = Rest.Any(group => group.Card.Key == card.Key)
            ? Rest.Select(group => group.Card.Key == card.Key ? group with { Count = group.Count + 1 } : group).ToList()
            : Rest.Append(new SimDrawGroup(card, Count: 1)).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList(),
        Discard = Discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop, Gone = Gone,
    };

    /// <summary>
    /// Every card of the draw pile (<paramref name="draw"/>) and the discard pile (<paramref name="discard"/>) upgraded (decision #363): each profile an
    /// upgrade could change as its upgraded one (SimDrawCard.UpgradedTo), the rest as they are; null when one of them has no upgraded profile read.
    /// </summary>
    internal SimDrawPile? WithUpgraded(bool draw, bool discard)
    {
        // A card nothing else about which an upgrade changes, whose upgrade gives it Retain (decision #709), keeps Retain now.
        static SimDrawCard? Upgrade(SimDrawCard card) => card.Upgradable ? card.UpgradedTo
            : card.RetainsUpgraded ? card with { Key = card.Key + "|upgraded", Retains = true, RetainsUpgraded = false } : card;
        static List<SimDrawGroup>? Groups(List<SimDrawGroup> groups)
        {
            var upgraded = new List<SimDrawGroup>(groups.Count);
            foreach (var group in groups)
            {
                var card = Upgrade(group.Card);
                if (card == null) return null;
                upgraded.Add(group with { Card = card });
            }
            return upgraded.GroupBy(group => group.Card.Key).Select(same => new SimDrawGroup(same.First().Card, same.Sum(group => group.Count)))
                .OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
        }
        var top = draw ? Top.Select(Upgrade).ToList() : Top.Select(card => (SimDrawCard?)card).ToList();
        var rest = draw ? Groups(Rest) : Rest;
        var discarded = discard ? Groups(Discard) : Discard;
        if (top.Any(card => card == null) || rest == null || discarded == null) return null;
        // The discard pile's followed copies keep their order, each as its upgraded profile.
        var order = discard ? KnownDiscardOrder()?.Select(card => Upgrade(card)!).ToList() : DiscardOrder;
        return new SimDrawPile { Top = top.Select(card => card!).ToList(), Rest = rest, Discard = discarded, DiscardOrder = order };
    }

    /// <summary>Some I Am Invincible in the pile.</summary>
    public bool HasInvincible => Top.Any(drawn => drawn.ActsFromTop) || Rest.Any(group => group.Card.ActsFromTop);

    /// <summary>
    /// A card goes to the discard pile (a card played from the top, one discarded): at its bottom, so a followed copy is last in its order (decision #550).
    /// <paramref name="orderKnown"/> false: it's one of several put there in an order not known (each discarded from a hand whose order isn't kept), so the
    /// followed copies' order is known only while they're all one profile.
    /// </summary>
    internal SimDrawPile WithDiscarded(SimDrawCard card, bool orderKnown = true) => new()
    {
        Top = Top, Rest = _rest, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved,
        Discard = Discard.Any(group => group.Card.Key == card.Key)
            ? Discard.Select(group => group.Card.Key == card.Key ? group with { Count = group.Count + 1 } : group).ToList()
            : new List<SimDrawGroup>(Discard) { new(card, Count: 1) },
        DiscardOrder = card.Listens == null || !SimEngine.FollowsCopies(card.Listens) ? DiscardOrder
            : orderKnown && KnownDiscardOrder() is { } order ? new List<SimDrawCard>(order) { card } : null,
    };

    /// <summary>
    /// <paramref name="count"/> cards of a profile no copy is followed through (SimEngine's unread card of a hand) go to the discard pile at once (decision
    /// #707: the cards the hand's flush moves, CardPileCmd.Add to the discard pile): its group grows by that many, the followed copies' order as it was.
    /// </summary>
    internal SimDrawPile WithDiscarded(SimDrawCard card, int count)
    {
        if (count <= 0) return this;
        var discard = new List<SimDrawGroup>(Discard.Count + 1);
        var joined = false;
        foreach (var group in Discard)
        {
            if (!joined && group.Card.Key == card.Key)
            {
                discard.Add(group with { Count = group.Count + count });
                joined = true;
            }
            else discard.Add(group);
        }
        if (!joined) discard.Add(new SimDrawGroup(card, Count: count));
        return new() { Top = Top, Rest = _rest, Discard = discard, DiscardOrder = DiscardOrder, MixedTop = MixedTop, Gone = Gone, Reserved = Reserved };
    }

    /// <summary>
    /// The discard pile shuffled in (CardPileCmd.ShuffleIfNecessary, the draw pile being empty): all of it, order unknown, except
    /// that a single card its enchantment puts on top when shuffled goes there (Perfect Fit's) (with several, their order isn't known: none is).
    /// </summary>
    internal SimDrawPile Shuffled()
    {
        if (Reserved != null) Reserved.Reads.Read = true; // the cards reserved are none of the shuffled pile's: settled first
        var fits = Discard.Where(group => group.Card.OnTopWhenShuffled).ToList();
        if (fits.Count != 1 || fits[0].Count != 1) return new() { Top = new(), Rest = Discard.ToList(), Discard = new() };
        return new() { Top = new() { fits[0].Card }, Rest = Discard.Where(group => !group.Card.OnTopWhenShuffled).ToList(), Discard = new() };
    }

    /// <summary>
    /// CardPileCmd.Shuffle with the draw pile's own cards put back on its top after it, in their order (Ki Chant's Add of them at CardPilePosition.Top:
    /// decision #703): the discard pile shuffled (as <see cref="Shuffled"/>: a single card its enchantment puts on top when shuffled first) beneath them. Their
    /// own order is known only for the known top: the unordered rest's cards follow it by their profiles' keys, which stands only because the play
    /// that does this then looks at more cards than they are (ShuffleDrawPileAction.KeepsDrawOnTop), taking every one of them, so their order among
    /// themselves changes nothing. They're held as <see cref="MixedTop"/> until the shuffle's listeners are done (decision #722): in the game AfterShuffle
    /// runs before the play puts them back, on a pile they're shuffled into.
    /// </summary>
    internal SimDrawPile ShuffledBeneath()
    {
        var beneath = new SimDrawPile { Discard = Discard }.Shuffled();
        var top = new List<SimDrawCard>(Top);
        foreach (var group in Rest.OrderBy(group => group.Card.Key, StringComparer.Ordinal))
            for (var i = 0; i < group.Count; i++) top.Add(group.Card);
        var held = top.Count;
        top.AddRange(beneath.Top);
        return new SimDrawPile { Top = top, Rest = beneath.Rest, MixedTop = held };
    }

    /// <summary>The cards <see cref="MixedTop"/> holds put back on top, as the play does once the shuffle's listeners are done (Ki Chant's Add at the top).</summary>
    internal SimDrawPile PutBackOnTop() => MixedTop == 0 ? this
        : new() { Top = Top, Rest = Rest, Discard = Discard, DiscardOrder = DiscardOrder };

    /// <summary>
    /// CardPileCmd.Shuffle: every card of the draw pile (its known top too) and the discard pile, with <paramref name="added"/> put
    /// into the draw pile first (Reboot: your hand), shuffled together: order unknown, except a single card its enchantment puts on top when shuffled.
    /// </summary>
    internal SimDrawPile ShuffledWithDiscard(IEnumerable<SimDrawGroup> added)
    {
        var all = Top.Select(card => new SimDrawGroup(card, Count: 1)).Concat(Rest).Concat(Discard).Concat(added)
            .GroupBy(group => group.Card.Key).Select(sameProfile => new SimDrawGroup(sameProfile.First().Card, sameProfile.Sum(group => group.Count)))
            .Where(group => group.Count > 0).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
        return new SimDrawPile { Discard = all }.Shuffled();
    }

    /// <summary>
    /// For the branch key: what's left, by profile, and the discard pile's cards by profile (decision #366: a play from there, Beat Down's, or a take,
    /// tells them apart) in any order (a card played from a pile joins the end of its list, so the same cards can be listed in another order). As one
    /// number, the pile's own key (decision #519): a pile is never changed in place and is shared by every copy that doesn't draw from it, and hashing
    /// each profile's name over its every character was a quarter of a real board's key. Kept with its lists' counts, so a pile a test or the adapter
    /// is still building when it's first keyed is worked out again once it grows; under the branch reuse guard (decision #513) it's worked out every
    /// time and held to the one kept.
    /// </summary>
    internal void Hash(ref BranchKey key)
    {
        var kept = Volatile.Read(ref _kept);
        if (kept != null && kept.Top == Top.Count && kept.Rest == _rest.Count && kept.Discard == Discard.Count)
        {
#if DEBUG
            if (SimState.GuardBranches && kept.Digest != Digest()) throw new InvalidOperationException("a draw pile was changed in place after its key was kept (SimDrawPile.Hash)");
#endif
            key.Add(kept.Digest);
            return;
        }
        var digest = Digest();
        // One reference written whole: two searches sharing a board's pile may each work it out, the same number.
        Volatile.Write(ref _kept, new KeptKey(digest, Top.Count, _rest.Count, Discard.Count));
        key.Add(digest);
    }

    /// <summary>The pile's own key as last worked out (Hash), with the counts of its lists then; null until it's first keyed.</summary>
    private KeptKey? _kept;

    private sealed record KeptKey(long Digest, int Top, int Rest, int Discard);

    /// <summary>
    /// The pile's own key: its known top in order, the rest's and the discard pile's profiles in any order (the rest's order is hidden: a list of its
    /// profiles in another order is the same pile, decision #679), and its followed copies' order (decision #550).
    /// </summary>
    private long Digest()
    {
        var key = new BranchKey();
        key.Add(Top.Count);
        foreach (var drawn in Top) key.Add(drawn.Key.GetHashCode());
        key.Add(RestCount);
        key.Add(InAnyOrder(_rest));
        if (Reserved != null) key.Add(-903 - Reserved.Count);
        if (Gone != null) { key.Add(Gone.First); key.Add(Gone.Anywhere); }
        var discarded = 0;
        foreach (var group in Discard) discarded += group.Count;
        key.Add(discarded);
        key.Add(InAnyOrder(Discard));
        // The followed copies' order there (decision #550), where the pile holds any: which comes back first in a pass over them depends on it.
        if (DiscardOrder != null || Discard.Exists(group => group.Card.Listens != null))
        {
            if (KnownDiscardOrder() is not { } order) key.Add(-1);
            else if (order.Count > 0)
            {
                key.Add(order.Count);
                foreach (var card in order) key.Add(card.Key.GetHashCode());
            }
        }
        return key.Value;
    }

    /// <summary>Profiles and their counts mixed into one number the same in any order: each group mixed on its own, and summed.</summary>
    private static long InAnyOrder(List<SimDrawGroup> groups)
    {
        var profiles = 0L;
        foreach (var group in groups)
        {
            var one = new BranchKey();
            one.Add(group.Card.Key.GetHashCode());
            one.Add(group.Count);
            unchecked { profiles += one.Value; }
        }
        return profiles;
    }
}
