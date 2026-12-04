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
    /// <summary>A Strike while Hellraiser is up: it plays itself when drawn (SimEngine.HellraiserPlays), as <see cref="Auto"/>.</summary>
    public bool Strike { get; init; }
    /// <summary>Stampede or Simpleton could pick it once it's in your hand; Auto is how it plays (null: not simulated).</summary>
    public bool Pickable { get; init; }
    public SimHandCard? Auto { get; init; }
    /// <summary>
    /// How it plays when auto-played from the pile itself (CardPileCmd.AutoPlayFromDrawPile: Havoc, Cascade, The Devil, Lost Lute),
    /// while something that does that is in your hand or on you: as built for a card that isn't in your hand (no hand card, its hand
    /// delta its own). No plays: it goes to the discard pile unplayed (Unplayable, or aimed at a teammate). Null: not simulated (`?`).
    /// FromPileUpgraded: the same, upgraded first (The Devil+).
    /// </summary>
    public SimHandCard? FromPile { get; init; }
    public SimHandCard? FromPileUpgraded { get; init; }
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
    /// <summary>I Am Invincible: its block when it's the top card as your turn ends (it plays itself from there).</summary>
    public int InvincibleBlock { get; init; }
    /// <summary>
    /// With <see cref="InvincibleBlock"/>, the card as it plays itself (its class, type and affliction as read: SimReaders.CostedFacts), what a listener's
    /// Hook.ShouldPlay asks of it (decision #476: Smoggy's Smog on its type, read through the player's marks: SimEngine.AfflictionOf), while a listener on the
    /// board answers ShouldPlay; null otherwise (whether it plays is unknown then where one does).
    /// </summary>
    public SimCard? InvincibleCard { get; init; }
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
    /// Its enchantment sets its cost at random as it's drawn into your hand (Slither's AfterCardDrawn: decision #525, SimEngine.RandomDrawnCost), while
    /// its cost is read once drawn (<see cref="Auto"/> for Simpleton's pick, <see cref="LocalCost"/> for Scrape's test); false otherwise.
    /// </summary>
    public bool CostRolledWhenDrawn { get; init; }
    /// <summary>What the cost passes test of it (SimHandCard.Card), with <see cref="LocalCost"/>.</summary>
    public SimCard? Costed { get; init; }
    /// <summary>
    /// It's Sly (it plays itself as it's discarded from your hand), while a card in your hand reads costs (Scrape: a Sly card it discards plays itself, not
    /// simulated) or discards from your hand (decision #441: a pick that discards it plays it, SimEngine.SlyPlays, as its play from the pile, FromPile, is built).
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
    /// Whether the filtered take <paramref name="filter"/> takes this card, by its <see cref="TakenBy"/> (decision #448): null where its test couldn't be read.
    /// By index and length: no allocation.
    /// </summary>
    public bool? TakenByFilter(string filter)
    {
        if (TakenBy is not { } keys) return false;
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
    /// Nothing about it is followed (every field but its key at its default: the adapter's plain profile): moving it changes only a
    /// pile's count. A choice inside a play takes such a card when it can (decision #167).
    /// </summary>
    public bool Plain => this == new SimDrawCard(Key);
}

/// <summary>Cards of one profile in a pile, and how many.</summary>
public sealed record SimDrawGroup(SimDrawCard Card, int Count);

/// <summary>
/// The piles a player's card can be in, in the order the game tells their cards a hook (PlayerCombatState.AllPiles: hand, draw, discard, exhaust,
/// play), and Unknown: a copy the simulation lost track of (decision #549).
/// </summary>
public enum SimCopyPile { Hand, Draw, Discard, Exhaust, Play, Unknown }

/// <summary>
/// A copy of a card class whose own hooks act wherever it is (decision #549: SimPlayer.Copies), by its profile (its class its Listens) and its pile:
/// the one a hook's run is for (HookArgs.PileCopy), and a copy held in its owner's hand, exhaust or play pile.
/// </summary>
public sealed record SimFollowedCopy(SimDrawCard Card, SimCopyPile Pile);

/// <summary>
/// Your draw pile as a perfect memory knows it (decision #90): cards known to be on top, in order (placed there), then the rest,
/// whose contents are known (the game lets you view the pile) but not their order; and your discard pile, shuffled in when the
/// draw pile runs out. Never changed in place (shared between branches): each draw makes a new one.
/// </summary>
public sealed class SimDrawPile
{
    public List<SimDrawCard> Top { get; init; } = new();
    public List<SimDrawGroup> Rest { get; init; } = new();
    public List<SimDrawGroup> Discard { get; init; } = new();

    public int RestCount => Rest.Sum(group => group.Count);
    public int Count => Top.Count + RestCount;
    public int DiscardCount => Discard.Sum(group => group.Count);

    /// <summary>The top card drawn.</summary>
    internal SimDrawPile WithoutTop() => WithoutTopAt(0);

    /// <summary>The known top card at <paramref name="index"/> taken out (the cards above it stay on top, in order).</summary>
    internal SimDrawPile WithoutTopAt(int index) => new() { Top = Top.Where((_, at) => at != index).ToList(), Rest = Rest, Discard = Discard };

    /// <summary>One card of the group at <paramref name="groupIndex"/> drawn from the rest.</summary>
    internal SimDrawPile WithoutOneOf(int groupIndex) => new()
    {
        Top = Top,
        Rest = Rest.Select((group, index) => index == groupIndex ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList(),
        Discard = Discard,
    };

    /// <summary>One card of the discard pile's group at <paramref name="groupIndex"/> taken out.</summary>
    internal SimDrawPile WithoutOneDiscarded(int groupIndex) => new()
    {
        Top = Top, Rest = Rest,
        Discard = Discard.Select((group, index) => index == groupIndex ? group with { Count = group.Count - 1 } : group).Where(group => group.Count > 0).ToList(),
    };

    /// <summary>A card put among the known top cards, at <paramref name="index"/> (the ones above it stay above).</summary>
    internal SimDrawPile WithTopAt(int index, SimDrawCard card)
    {
        var top = new List<SimDrawCard>(Top);
        top.Insert(index, card);
        return new() { Top = top, Rest = Rest, Discard = Discard };
    }

    /// <summary>A card put somewhere in the unordered rest.</summary>
    internal SimDrawPile WithInRest(SimDrawCard card) => new()
    {
        Top = Top,
        Rest = Rest.Any(group => group.Card.Key == card.Key)
            ? Rest.Select(group => group.Card.Key == card.Key ? group with { Count = group.Count + 1 } : group).ToList()
            : Rest.Append(new SimDrawGroup(card, Count: 1)).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList(),
        Discard = Discard,
    };

    /// <summary>
    /// Every card of the draw pile (<paramref name="draw"/>) and the discard pile (<paramref name="discard"/>) upgraded (decision #363): each profile an
    /// upgrade could change as its upgraded one (SimDrawCard.UpgradedTo), the rest as they are; null when one of them has no upgraded profile read.
    /// </summary>
    internal SimDrawPile? WithUpgraded(bool draw, bool discard)
    {
        static SimDrawCard? Upgrade(SimDrawCard card) => card.Upgradable ? card.UpgradedTo : card;
        static List<SimDrawGroup>? Groups(List<SimDrawGroup> groups)
        {
            var upgraded = new List<SimDrawGroup>(groups.Count);
            foreach (var group in groups)
            {
                if (Upgrade(group.Card) is not { } card) return null;
                upgraded.Add(group with { Card = card });
            }
            return upgraded.GroupBy(group => group.Card.Key).Select(same => new SimDrawGroup(same.First().Card, same.Sum(group => group.Count)))
                .OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
        }
        var top = draw ? Top.Select(Upgrade).ToList() : Top.Select(card => (SimDrawCard?)card).ToList();
        var rest = draw ? Groups(Rest) : Rest;
        var discarded = discard ? Groups(Discard) : Discard;
        if (top.Any(card => card == null) || rest == null || discarded == null) return null;
        return new SimDrawPile { Top = top.Select(card => card!).ToList(), Rest = rest, Discard = discarded };
    }

    /// <summary>Some I Am Invincible in the pile.</summary>
    public bool HasInvincible => Top.Any(drawn => drawn.InvincibleBlock > 0) || Rest.Any(group => group.Card.InvincibleBlock > 0);

    /// <summary>A card played from the top goes to the discard pile.</summary>
    internal SimDrawPile WithDiscarded(SimDrawCard card) => new()
    {
        Top = Top, Rest = Rest,
        Discard = Discard.Any(group => group.Card.Key == card.Key)
            ? Discard.Select(group => group.Card.Key == card.Key ? group with { Count = group.Count + 1 } : group).ToList()
            : new List<SimDrawGroup>(Discard) { new(card, Count: 1) },
    };

    /// <summary>
    /// The discard pile shuffled in (CardPileCmd.ShuffleIfNecessary, the draw pile being empty): all of it, order unknown, except
    /// that a single card its enchantment puts on top when shuffled goes there (Perfect Fit's) (with several, their order isn't known: none is).
    /// </summary>
    internal SimDrawPile Shuffled()
    {
        var fits = Discard.Where(group => group.Card.OnTopWhenShuffled).ToList();
        if (fits.Count != 1 || fits[0].Count != 1) return new() { Top = new(), Rest = Discard.ToList(), Discard = new() };
        return new() { Top = new() { fits[0].Card }, Rest = Discard.Where(group => !group.Card.OnTopWhenShuffled).ToList(), Discard = new() };
    }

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
        if (kept != null && kept.Top == Top.Count && kept.Rest == Rest.Count && kept.Discard == Discard.Count)
        {
#if DEBUG
            if (SimState.GuardBranches && kept.Digest != Digest()) throw new InvalidOperationException("a draw pile was changed in place after its key was kept (SimDrawPile.Hash)");
#endif
            key.Add(kept.Digest);
            return;
        }
        var digest = Digest();
        // One reference written whole: two searches sharing a board's pile may each work it out, the same number.
        Volatile.Write(ref _kept, new KeptKey(digest, Top.Count, Rest.Count, Discard.Count));
        key.Add(digest);
    }

    /// <summary>The pile's own key as last worked out (Hash), with the counts of its lists then; null until it's first keyed.</summary>
    private KeptKey? _kept;

    private sealed record KeptKey(long Digest, int Top, int Rest, int Discard);

    /// <summary>The pile's own key: its known top in order, the rest by profile in order, the discard pile's profiles in any order.</summary>
    private long Digest()
    {
        var key = new BranchKey();
        key.Add(Top.Count);
        foreach (var drawn in Top) key.Add(drawn.Key.GetHashCode());
        foreach (var group in Rest) { key.Add(group.Card.Key.GetHashCode()); key.Add(group.Count); }
        var discarded = 0;
        var profiles = 0L;
        foreach (var group in Discard)
        {
            discarded += group.Count;
            // Each group mixed on its own and summed: the sum is the same in any order.
            var one = new BranchKey();
            one.Add(group.Card.Key.GetHashCode());
            one.Add(group.Count);
            unchecked { profiles += one.Value; }
        }
        key.Add(discarded);
        key.Add(profiles);
        return key.Value;
    }
}
