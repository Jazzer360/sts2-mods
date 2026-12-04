namespace SpireQoL.Sim;

/// <summary>
/// The copies of a card class whose own hooks act wherever a copy is (decision #549: Make It So's and Right Hand Hand's AfterCardPlayedLate, Whistling
/// Arrows' AfterArrowShot), followed through their owner's piles: the draw and discard piles hold them as their profiles (SimDrawCard.Listens), the hand,
/// exhaust and play piles in SimPlayer.Copies, and a copy the simulation lost track of is there as one in no pile it follows (SimCopyPile.Unknown).
/// </summary>
public static partial class SimEngine
{
    /// <summary>A card class some hook of which runs for each copy wherever it is (ReadModel.FollowsCopies): its copies are followed through the piles.</summary>
    internal static bool FollowsCopies(string? card) => card != null && SimModels.Get(card) is ReadModel { FollowsCopies: true };

    /// <summary>
    /// Every copy of <paramref name="card"/>'s class of <paramref name="owner"/>'s, in the order a hook tells them (PlayerCombatState.AllPiles: the hand, the
    /// draw pile (its known top first), the discard pile, the exhaust pile, the play pile), then the ones in no pile followed. A player whose piles aren't
    /// followed (no draw pile read: a teammate's) has each copy of their cards (SimPlayer.Cards) in no pile followed.
    /// </summary>
    internal static IReadOnlyList<SimFollowedCopy> PileCopies(SimState state, int owner, string card)
    {
        if (state.Player(owner) is not { } player) return Array.Empty<SimFollowedCopy>();
        if (player.Draw is not { } pile)
        {
            var count = player.Cards[new CardId(card)];
            return count <= 0 ? Array.Empty<SimFollowedCopy>() : Enumerable.Repeat(new SimFollowedCopy(new SimDrawCard(card) { Listens = card }, SimCopyPile.Unknown), count).ToList();
        }
        var copies = new List<SimFollowedCopy>();
        void Held(SimCopyPile at)
        {
            if (player.Copies == null) return;
            foreach (var copy in player.Copies)
                if (copy.Pile == at && copy.Card.Listens == card) copies.Add(copy);
        }
        Held(SimCopyPile.Hand);
        foreach (var top in pile.Top)
            if (top.Listens == card) copies.Add(new SimFollowedCopy(top, SimCopyPile.Draw));
        foreach (var group in pile.Rest)
            if (group.Card.Listens == card) for (var i = 0; i < group.Count; i++) copies.Add(new SimFollowedCopy(group.Card, SimCopyPile.Draw));
        foreach (var group in pile.Discard)
            if (group.Card.Listens == card) for (var i = 0; i < group.Count; i++) copies.Add(new SimFollowedCopy(group.Card, SimCopyPile.Discard));
        Held(SimCopyPile.Exhaust);
        Held(SimCopyPile.Play);
        Held(SimCopyPile.Unknown);
        return copies;
    }

    /// <summary>A copy listed as a hook started (PileCopies) is still where it was in this branch: an earlier copy's run may have taken it.</summary>
    internal static bool HoldsCopy(SimState state, int owner, SimFollowedCopy copy)
    {
        if (state.Player(owner) is not { } player) return false;
        var key = copy.Card.Key;
        return copy.Pile switch
        {
            SimCopyPile.Draw => player.Draw is { } pile && (pile.Top.Exists(card => card.Key == key) || pile.Rest.Exists(group => group.Card.Key == key)),
            SimCopyPile.Discard => player.Draw is { } discard && discard.Discard.Exists(group => group.Card.Key == key),
            SimCopyPile.Unknown when player.Draw == null => true,
            _ => player.Copies?.Contains(copy) == true,
        };
    }

    /// <summary>
    /// CardPileCmd.Add(this, PileType.Hand) for the copy a card's own hook runs for (ReturnToHandStep): out of its pile into its owner's hand, or into their
    /// discard pile when the hand is full (CardPile.MaxCardsInHand, the cards being played not in it), each a card joining the hand as a take's does; nothing
    /// for an owner who died (CardPileCmd.Add skips a card whose owner is dead). Its step does nothing once the fight is ending (ReadModel.StoppedOnceTheFightEnds).
    /// One that came back is logged under its return tab's key (SimKeys.Returned). Where a full hand leaves out a copy that differs from one an earlier copy
    /// brought back in the same pass, which came first decides which is in hand: the simulation follows its listeners by class, not in the game's order of
    /// its cards, so that's unknown.
    /// </summary>
    internal static void CopyToHand(SimState state, int owner, SimFollowedCopy? copy, HookName hook, string card)
    {
        if (copy == null)
        {
            state.Unmodelled ??= $"{card}'s own hook moves a copy of it the simulator doesn't follow";
            return;
        }
        if (state.Player(owner) is not { Died: false }) return;
        if (copy.Pile is SimCopyPile.Unknown or SimCopyPile.Hand or SimCopyPile.Play)
        {
            state.Unmodelled ??= copy.Pile == SimCopyPile.Unknown
                ? $"a copy of {card} moves itself to its owner's hand, and which pile it was in isn't followed"
                : $"a copy of {card} moves itself to its owner's hand from their {(copy.Pile == SimCopyPile.Hand ? "hand" : "play pile")}, which the simulator doesn't follow";
            return;
        }
        var player = state.MutablePlayer(owner);
        var room = RoomFor(state, player, wanted: 1) > 0;
        var pass = SimKeys.ReturnPass(hook);
        var key = copy.Card.Key.GetHashCode();
        if (!room && state.PlayTests.Has(pass) && state.PlayTests.DataOf(pass) != key)
            state.Unmodelled ??= "your hand is full, and which of the cards coming back to it came first isn't followed";
        var pile = player.Draw!;
        switch (copy.Pile)
        {
            case SimCopyPile.Draw:
            {
                var top = pile.Top.FindIndex(drawCard => drawCard.Key == copy.Card.Key);
                pile = top >= 0 ? pile.WithoutTopAt(top) : pile.WithoutOneOf(pile.Rest.FindIndex(group => group.Card.Key == copy.Card.Key));
                if (!room) pile = pile.WithDiscarded(copy.Card);
                break;
            }
            case SimCopyPile.Discard:
                if (room) pile = pile.WithoutOneDiscarded(pile.Discard.FindIndex(group => group.Card.Key == copy.Card.Key));
                break;
            case SimCopyPile.Exhaust:
                CopyLeaves(player, copy);
                player.ExhaustPile = Math.Max(0, player.ExhaustPile - 1);
                if (player.PileAutoPlays is { ExhaustCards: { } exhausted } piles && exhausted.ToList() is var left && left.FindIndex(exhaustedCard => exhaustedCard.Key == copy.Card.Key) is var at and >= 0)
                {
                    left.RemoveAt(at);
                    player.PileAutoPlays = piles with { ExhaustCards = left };
                }
                if (!room) pile = pile.WithDiscarded(copy.Card);
                break;
        }
        player.Draw = pile;
        if (!room) return;
        player.HandCount++;
        player.TakenToHand++;
        JoinHand(state, player, copy.Card, TakenId(player.TakenToHand));
        state.PlayTests = state.PlayTests.With(pass, amount: 1, data: state.PlayTests.Has(pass) && state.PlayTests.DataOf(pass) != key ? -1 : key);
        state.LogFired(SimKeys.Returned(card), owner: owner);
    }

    /// <summary>A copy of a followed class joins its owner's hand (JoinHand): held there (SimPlayer.Copies).</summary>
    private static void CopyJoinsHand(SimPlayer player, SimDrawCard card)
    {
        if (FollowsCopies(card.Listens)) CopyGoes(player, new SimFollowedCopy(card, SimCopyPile.Hand));
    }

    /// <summary>
    /// A card of a followed class leaves its owner's hand as the card it is (LeaveHandAs), for <paramref name="to"/>: the draw and discard piles hold it as its
    /// profile (their caller's), any other pile here. False where no such copy was held in that hand.
    /// </summary>
    private static bool CopyLeavesHand(SimPlayer player, SimDrawCard card, SimCopyPile to)
    {
        if (!FollowsCopies(card.Listens)) return true;
        var held = player.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Hand && copy.Card.Key == card.Key);
        if (held == null) return false;
        CopyLeaves(player, held);
        if (to is not (SimCopyPile.Draw or SimCopyPile.Discard)) CopyGoes(player, held with { Pile = to });
        return true;
    }

    /// <summary>Every copy held in its owner's hand goes to <paramref name="to"/> (the whole hand taken: exhausted, or to a pile not followed).</summary>
    private static void HandCopiesGo(SimPlayer player, SimCopyPile to)
    {
        if (player.Copies is not { } copies || !copies.Any(copy => copy.Pile == SimCopyPile.Hand)) return;
        player.Copies = Ordered(copies.Select(copy => copy.Pile == SimCopyPile.Hand ? copy with { Pile = to } : copy));
    }

    /// <summary>The copies held in a player's hand (RunLeaveHand: cards the simulation follows there).</summary>
    private static int HandCopies(SimPlayer player) => player.Copies?.Count(copy => copy.Pile == SimCopyPile.Hand) ?? 0;

    /// <summary>
    /// A card of a followed class played from its owner's hand: it's in the play pile while it's played (CardModel.OnPlayWrapper's CardPileCmd.Add to
    /// PileType.Play), the copy of its class held in their hand.
    /// </summary>
    private static void CopyPlayed(SimPlayer player, CardPlayAction cardPlayAction)
    {
        var card = cardPlayAction.Play.Card.Name;
        if (!FollowsCopies(card) || player.Copies is not { } copies) return;
        // The copy whose profile the play has, else one of its class.
        var held = copies.FirstOrDefault(copy => copy.Pile == SimCopyPile.Hand && copy.Card.Key == cardPlayAction.PileProfile?.Key)
                   ?? copies.FirstOrDefault(copy => copy.Pile == SimCopyPile.Hand && copy.Card.Listens == card);
        if (held == null) return;
        CopyLeaves(player, held);
        CopyGoes(player, held with { Pile = SimCopyPile.Play });
    }

    /// <summary>
    /// A card of a followed class played from its owner's hand resolved (RunCardPlay): out of the play pile to where its play sent it (SimState.PlayResultLocation:
    /// back into the hand, or the draw and discard piles, which hold it as its profile where it's read, a copy in no pile followed where it isn't; the exhaust
    /// pile). Once the fight is ending it stays in the play pile (CardPileCmd.Add does nothing then).
    /// </summary>
    private static void PlayedCopyResolves(SimState state, CardPlayAction cardPlayAction)
    {
        var owner = cardPlayAction.Play.Owner;
        var card = cardPlayAction.Play.Card.Name;
        if (FightOver(state) || !FollowsCopies(card) || state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Play && copy.Card.Listens == card) is not { } played) return;
        var player = state.MutablePlayer(owner);
        CopyLeaves(player, played);
        switch (state.PlayResultLocation)
        {
            case SimResultLocation.HandTop: CopyGoes(player, played with { Pile = SimCopyPile.Hand }); break;
            case SimResultLocation.Exhaust: CopyGoes(player, played with { Pile = SimCopyPile.Exhaust }); break;
            // Into the draw or discard pile as its profile (PlayedOntoDrawPile, PlayedIntoDiscardPile), listed there; one not read is a copy not followed.
            case SimResultLocation.DrawTop or SimResultLocation.Default when cardPlayAction.PileProfile?.Listens != card || !DrawsFromPile(state, owner):
                CopyGoes(player, played with { Pile = SimCopyPile.Unknown });
                break;
        }
    }

    /// <summary>
    /// A card of a followed class auto-played from a pile (PlayFromPile): in the play pile while it plays (taken out of the exhaust pile it came from:
    /// <paramref name="fromExhaust"/>). False for one not followed.
    /// </summary>
    private static bool PileCopyPlays(SimState state, int owner, SimDrawCard card, bool fromExhaust)
    {
        if (!FollowsCopies(card.Listens) || state.Player(owner) == null) return false;
        var player = state.MutablePlayer(owner);
        if (fromExhaust && player.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Exhaust && copy.Card.Key == card.Key) is { } exhausted) CopyLeaves(player, exhausted);
        CopyGoes(player, new SimFollowedCopy(card, SimCopyPile.Play));
        return true;
    }

    /// <summary>
    /// A card of a followed class auto-played from a pile resolved (PlayFromPile): out of the play pile to where its play sent it, the draw and discard piles
    /// holding it as its profile (its caller's); into the hand, or the exhaust pile, held here.
    /// </summary>
    private static void PileCopyResolves(SimState state, int owner, SimDrawCard card, SimResultLocation location)
    {
        if (state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Play && copy.Card.Key == card.Key) is not { } played) return;
        var player = state.MutablePlayer(owner);
        CopyLeaves(player, played);
        if (FightOver(state)) CopyGoes(player, played);
        else if (location == SimResultLocation.HandTop) CopyGoes(player, played with { Pile = SimCopyPile.Hand });
        else if (location == SimResultLocation.Exhaust) CopyGoes(player, played with { Pile = SimCopyPile.Exhaust });
        else if (location is not (SimResultLocation.DrawTop or SimResultLocation.Default)) CopyGoes(player, played with { Pile = SimCopyPile.Unknown });
    }

    /// <summary>A card of a followed class in its owner's hand auto-played from there (AutoPlays' PlayFromHand): where it goes after isn't followed.</summary>
    private static void HandCopyAutoPlayed(SimPlayer player, string card)
    {
        if (!FollowsCopies(card) || player.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Hand && copy.Card.Listens == card) is not { } held) return;
        CopyLeaves(player, held);
        CopyGoes(player, held with { Pile = SimCopyPile.Unknown });
    }

    /// <summary>
    /// The whole hand discarded where its cards are read (TakeFromHand: WholeHandTaken), each into the discard pile as its profile: the copies the hand held
    /// (moved to no pile followed as it left: RunLeaveHand) are those profiles there.
    /// </summary>
    private static void HandCopiesDiscarded(SimState state, int owner, IReadOnlyList<SimDrawCard> cards)
    {
        if (!DrawsFromPile(state, owner)) return;
        foreach (var card in cards)
        {
            if (!FollowsCopies(card.Listens) || state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Unknown && copy.Card.Key == card.Key) is not { } gone) continue;
            CopyLeaves(state.MutablePlayer(owner), gone);
        }
    }

    /// <summary>
    /// A copy of a followed class left its owner's draw or discard pile by a way that doesn't follow it (an auto-play from there, an exhaust from the draw pile):
    /// held where it went, or in no pile followed.
    /// </summary>
    private static void CopyLeftPile(SimState state, int owner, SimDrawCard card, SimCopyPile to = SimCopyPile.Unknown)
    {
        if (!FollowsCopies(card.Listens) || state.Player(owner) == null) return;
        CopyGoes(state.MutablePlayer(owner), new SimFollowedCopy(card, to));
    }

    private static void CopyLeaves(SimPlayer player, SimFollowedCopy copy)
    {
        var copies = player.Copies!.ToList();
        copies.RemoveAt(copies.IndexOf(copy));
        player.Copies = copies.Count > 0 ? copies : null;
    }

    private static void CopyGoes(SimPlayer player, SimFollowedCopy copy) => player.Copies = Ordered((player.Copies ?? Array.Empty<SimFollowedCopy>()).Append(copy));

    /// <summary>The copies by pile, in the order a hook tells them (SimCopyPile's), each pile's in the order they came.</summary>
    private static IReadOnlyList<SimFollowedCopy> Ordered(IEnumerable<SimFollowedCopy> copies) => copies.OrderBy(copy => copy.Pile).ToList();
}
