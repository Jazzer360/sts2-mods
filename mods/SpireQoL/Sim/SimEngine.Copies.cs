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

    /// <summary>A card class whose own <paramref name="hook"/> runs for each copy wherever it is (ReadModel.RunsForEachPileCopy).</summary>
    private static bool RunsForEachPileCopy(string? card, HookName hook) => card != null && SimModels.Get(card) is ReadModel read && read.RunsForEachPileCopy(hook);

    /// <summary>
    /// Every copy of <paramref name="owner"/>'s whose class's own <paramref name="hook"/> runs for each copy wherever it is, whatever its class, in the order the
    /// game's hook tells them (decision #550: CombatState.IterateHookListeners lists each card of each pile in turn, PlayerCombatState.AllPiles: the hand, the
    /// draw pile from its top, the discard pile from its first, the exhaust pile, the play pile), then the ones in no pile followed. Where the order within a
    /// pile isn't known (the hand's, which the simulation doesn't keep; the draw pile's rest, hidden; a discard pile whose order isn't kept) and the copies
    /// listed there differ, each of them is marked (SimListedCopy.OrderUnknown). A player whose draw and discard piles aren't followed (no draw pile read: a
    /// teammate's) has the copies held for them (decision #553: their exhaust and play piles', and the rest in one of their other piles, SimCopyPile.Unfollowed),
    /// or with none held each copy of their cards (SimPlayer.Cards) in no pile followed.
    /// </summary>
    internal static IReadOnlyList<SimListedCopy> PileCopies(SimState state, int owner, HookName hook)
    {
        var player = state.Player(owner);
        if (player == null) return Array.Empty<SimListedCopy>();
        var copies = new List<SimListedCopy>();
        if (player.Draw == null && HoldsAnyCopy(player))
        {
            // Their copies held by pile (decision #553): the ones in piles before the exhaust pile, the exhaust pile's in its order, then the rest.
            foreach (var copy in player.Copies ?? Array.Empty<SimFollowedCopy>())
                if (copy.Pile < SimCopyPile.Exhaust && RunsForEachPileCopy(copy.Card.Listens, hook)) copies.Add(ListedCopy(copy));
            ExhaustPileCopies(player, hook, copies, ordered: true);
            foreach (var copy in player.Copies ?? Array.Empty<SimFollowedCopy>())
                if (copy.Pile > SimCopyPile.Exhaust && RunsForEachPileCopy(copy.Card.Listens, hook)) copies.Add(ListedCopy(copy));
            return copies;
        }
        var pile = player.Draw;
        if (pile == null)
        {
            foreach (var entry in player.Cards.Items)
            {
                var card = entry.Name.Name;
                if (!RunsForEachPileCopy(card, hook)) continue;
                for (var i = 0; i < entry.Amount; i++) copies.Add(ListedCopy(new SimFollowedCopy(new SimDrawCard(card) { Listens = card }, SimCopyPile.Unknown)));
            }
            return copies;
        }
        void Unordered(int from) => MarkUnordered(copies, from, copies.Count);
        void Held(SimCopyPile at, bool ordered)
        {
            if (player.Copies == null) return;
            var from = copies.Count;
            foreach (var copy in player.Copies)
                if (copy.Pile == at && RunsForEachPileCopy(copy.Card.Listens, hook)) copies.Add(ListedCopy(copy));
            if (!ordered) Unordered(from);
        }
        // The hand's order isn't kept (a card can join it at either end).
        Held(SimCopyPile.Hand, ordered: false);
        foreach (var top in pile.Top)
            if (RunsForEachPileCopy(top.Listens, hook)) copies.Add(ListedCopy(new SimFollowedCopy(top, SimCopyPile.Draw)));
        var rest = copies.Count;
        foreach (var group in pile.Rest)
            if (RunsForEachPileCopy(group.Card.Listens, hook))
                for (var i = 0; i < group.Count; i++) copies.Add(ListedCopy(new SimFollowedCopy(group.Card, SimCopyPile.Draw)));
        Unordered(rest);
        if (pile.KnownDiscardOrder() is { } order)
        {
            foreach (var card in order)
                if (RunsForEachPileCopy(card.Listens, hook)) copies.Add(ListedCopy(new SimFollowedCopy(card, SimCopyPile.Discard)));
        }
        else
        {
            var discard = copies.Count;
            foreach (var group in pile.Discard)
                if (RunsForEachPileCopy(group.Card.Listens, hook))
                    for (var i = 0; i < group.Count; i++) copies.Add(ListedCopy(new SimFollowedCopy(group.Card, SimCopyPile.Discard)));
            Unordered(discard);
        }
        ExhaustPileCopies(player, hook, copies, ordered: false);
        Held(SimCopyPile.Play, ordered: true);
        Held(SimCopyPile.Unknown, ordered: true);
        return copies;
    }

    /// <summary>
    /// The copies in a player's exhaust pile (SimPlayer.ExhaustCards, decision #746: the pile's list, each copy its own profile there), in the pile's order;
    /// the copies of a group that went there in an order not held (SimExhaustedCard.AfterUnordered: a whole hand, several picked) marked where they differ,
    /// unless <paramref name="ordered"/> (a teammate's, decision #553: held as they came).
    /// </summary>
    private static void ExhaustPileCopies(SimPlayer player, HookName hook, List<SimListedCopy> copies, bool ordered)
    {
        var list = player.ExhaustCards;
        if (list == null) return;
        var group = copies.Count;
        foreach (var card in list.Cards)
        {
            if (!card.AfterUnordered)
            {
                if (!ordered) MarkUnordered(copies, group, copies.Count);
                group = copies.Count;
            }
            if (card.IsCopy && RunsForEachPileCopy(card.Pile!.Listens, hook)) copies.Add(ListedCopy(new SimFollowedCopy(card.Pile, SimCopyPile.Exhaust)));
        }
        if (!ordered) MarkUnordered(copies, group, copies.Count);
    }

    /// <summary>The copies listed at [<paramref name="from"/>, <paramref name="to"/>), whose order isn't known: each marked where they differ.</summary>
    private static void MarkUnordered(List<SimListedCopy> copies, int from, int to)
    {
        for (var i = from + 1; i < to; i++)
            if (copies[i].Copy.Card.Key != copies[from].Copy.Card.Key)
            {
                for (var j = from; j < to; j++) copies[j] = copies[j] with { OrderUnknown = true };
                return;
            }
    }

    /// <summary>Any copy is held for the player: in Copies, or in their exhaust pile's list.</summary>
    private static bool HoldsAnyCopy(SimPlayer player) => player.Copies != null || player.ExhaustCards?.Cards.Any(card => card.IsCopy) == true;

    /// <summary>A copy as PileCopies lists it, its place in its pile known as its pile's order is (no place of its own among its profile's copies).</summary>
    private static SimListedCopy ListedCopy(SimFollowedCopy copy) => new(copy, OrderUnknown: false);

    /// <summary>A copy listed as a hook started (PileCopies) is still where it was in this branch: an earlier copy's run may have taken it.</summary>
    internal static bool HoldsCopy(SimState state, int owner, SimFollowedCopy copy)
    {
        var player = state.Player(owner);
        if (player == null) return false;
        var key = copy.Card.Key;
        return copy.Pile switch
        {
            SimCopyPile.Draw => player.Draw is { } pile && (pile.Top.Exists(card => card.Key == key) || pile.Rest.Exists(group => group.Card.Key == key)),
            SimCopyPile.Discard => player.Draw is { } discard && discard.Discard.Exists(group => group.Card.Key == key),
            SimCopyPile.Unknown when player.Draw == null && !HoldsAnyCopy(player) => true,
            // Its place in the pile's list (decision #746): the first copy of its profile there (copies of one profile act alike).
            SimCopyPile.Exhaust => player.ExhaustCards?.IndexOfCopy(key) >= 0,
            _ => player.Copies?.Contains(copy) == true,
        };
    }

    /// <summary>
    /// CardPileCmd.Add(this, PileType.Hand) for the copy a card's own hook runs for (ReturnToHandStep): out of its pile into its owner's hand, or into their
    /// discard pile when the hand is full (CardPile.MaxCardsInHand, the cards being played not in it), each a card joining the hand as a take's does; nothing
    /// for an owner who died (CardPileCmd.Add skips a card whose owner is dead). Its step does nothing once the fight is ending (ReadModel.StoppedOnceTheFightEnds).
    /// One that came back is logged under its return tab's key (SimKeys.Returned). The pass runs the copies in the game's order of their cards (decision #550),
    /// so a full hand leaves out the ones the game's does; where that order is hidden or not kept within a pile (SimListedCopy.OrderUnknown) and a copy left
    /// out differs from one of that pile that came back, which is in hand is unknown.
    /// </summary>
    internal static void CopyToHand(SimState state, int owner, SimListedCopy? listed, HookName hook, string card)
    {
        if (listed == null)
        {
            state.Unmodelled ??= $"{card}'s own hook moves a copy of it the simulator doesn't follow";
            return;
        }
        var copy = listed.Copy;
        var owning = state.Player(owner);
        if (owning is not { Died: false }) return;
        if (copy.Pile is SimCopyPile.Unknown or SimCopyPile.Unfollowed or SimCopyPile.Hand or SimCopyPile.Play || owning.Draw == null)
        {
            state.Unmodelled ??= copy.Pile is SimCopyPile.Unknown or SimCopyPile.Unfollowed
                ? $"a copy of {card} moves itself to its owner's hand, and which pile it was in isn't followed"
                : owning.Draw == null ? $"a copy of {card} moves itself to its owner's hand, whose piles the simulator doesn't follow by card"
                : $"a copy of {card} moves itself to its owner's hand from their {(copy.Pile == SimCopyPile.Hand ? "hand" : "play pile")}, which the simulator doesn't follow";
            return;
        }
        var player = state.MutablePlayer(owner);
        var room = RoomFor(state, player, wanted: 1) > 0;
        // The pass runs the copies in the game's order (decision #550: PileCopies), so a full hand leaves out the later ones as the game does. Only among copies
        // of one pile whose order isn't known (the draw pile's hidden rest, a discard pile whose order isn't kept) does which came first stay unknown: one
        // left out that differs from one of them that came back.
        string? pass = null;
        var key = copy.Card.Key.GetHashCode();
        if (listed.OrderUnknown)
        {
            pass = SimKeys.ReturnPass(hook, copy.Pile);
            if (!room && state.PlayTests.Has(pass) && state.PlayTests.DataOf(pass) != key)
                state.Unmodelled ??= copy.Pile switch
                {
                    SimCopyPile.Draw => "your hand is full, and which of the cards coming back to it from your draw pile comes first is its hidden order",
                    SimCopyPile.Exhaust => "your hand is full, and which of the cards coming back to it from your exhaust pile went there first isn't held (they went in an order not held)",
                    _ => "your hand is full, and which of the cards coming back to it from your discard pile came first isn't followed (its order isn't kept)",
                };
        }
        var pile = player.Draw!;
        switch (copy.Pile)
        {
            case SimCopyPile.Draw:
            {
                var top = pile.Top.FindIndex(drawCard => drawCard.Key == copy.Card.Key);
                pile = top >= 0 ? pile.WithoutTopAt(top) : pile.WithoutOneOf(pile.Rest.FindIndex(group => group.Card.Key == copy.Card.Key));
                // Into the discard pile's bottom: after the others from the draw pile's hidden rest in an order not known, where they differ.
                if (!room) pile = pile.WithDiscarded(copy.Card, orderKnown: !listed.OrderUnknown);
                break;
            }
            case SimCopyPile.Discard:
                // Out of its place; with no room CardPileCmd.Add puts it into the discard pile again, at its bottom (CardPile.AddInternal after
                // RemoveFromCurrentPile), so it goes last in the order.
                pile = WithoutDiscardedCopy(pile, listed);
                if (!room) pile = pile.WithDiscarded(copy.Card, orderKnown: !listed.OrderUnknown);
                break;
            case SimCopyPile.Exhaust:
                player.ExhaustPile = Math.Max(0, player.ExhaustPile - 1);
                // Havoc's ExhaustOnNextPlay goes with it (decision #825), and a later play of it from your hand or another pile isn't followed with it.
                if (LeavesExhaustList(player, copy.Card) is { ExhaustOnNextPlay: true }) state.Unmodelled ??= ExhaustFlagLeavesThePile;
                if (!room) pile = pile.WithDiscarded(copy.Card);
                break;
        }
        player.Draw = pile;
        GivenToHand(state, owner, joined: room ? 1 : 0, turnedAway: room ? 0 : 1);
        if (!room) return;
        player.HandCount++;
        RetainJoins(state, owner, copy.Card);
        player.TakenToHand++;
        JoinHand(state, player, copy.Card, TakenId(player.TakenToHand));
        if (pass != null) state.PlayTests = state.PlayTests.With(pass, amount: 1, data: state.PlayTests.Has(pass) && state.PlayTests.DataOf(pass) != key ? -1 : key);
        state.LogFired(SimKeys.Returned(card), owner: owner);
    }

    /// <summary>
    /// A pass of <paramref name="hook"/> over the copies wherever they are is over (ReadModel.RunPileCopies): what it brought back from a pile whose order isn't
    /// known (SimKeys.ReturnPass) goes with it. Which copy a full hand leaves out is unknown only among the copies of one pass: the game's hook tells every
    /// listener of a pass before the next pass starts (a play's second shot), so the copies an earlier pass brought back were in hand before any of the next
    /// pass's came.
    /// </summary>
    internal static SimState ReturnPassOver(SimState state, HookName hook)
    {
        state.PlayTests = state.PlayTests.Without(SimKeys.ReturnPass(hook, SimCopyPile.Draw)).Without(SimKeys.ReturnPass(hook, SimCopyPile.Discard))
            .Without(SimKeys.ReturnPass(hook, SimCopyPile.Exhaust));
        return state;
    }

    /// <summary>
    /// CardCmd.AutoPlay(choiceContext, this, null) for the copy a card's own hook runs for (decision #553: AutoPlayItselfStep, Howl from Beyond's from its owner's
    /// exhaust pile as their turn ends): nothing for an owner who died (the command returns; its step does nothing once the fight is ending:
    /// ReadModel.StoppedOnceTheFightEnds). It leaves its pile and plays as a pile's card plays (SimEngine.PlayFromPile: free, a listener's ShouldPlay asked, to
    /// the discard pile unplayed when one says no or no enemy is left to aim at, else in the play pile while it plays and then where its play sends it), its
    /// play the one built for its profile (SimDrawCard.PlaysItself). The exhaust pile is the only pile a copy plays itself from that the engine follows; a copy
    /// whose pile isn't followed, or one in another pile, is unknown there.
    /// </summary>
    internal static IEnumerable<SimState> CopyPlaysItself(SimState state, int owner, SimListedCopy? listed, string card)
    {
        if (listed == null)
        {
            state.Unmodelled ??= $"{card}'s own hook plays a copy of it the simulator doesn't follow";
            return new[] { state };
        }
        if (state.Player(owner) is not { Died: false }) return new[] { state };
        var copy = listed.Copy;
        if (copy.Pile != SimCopyPile.Exhaust)
        {
            state.Unmodelled ??= copy.Pile is SimCopyPile.Unknown or SimCopyPile.Unfollowed
                ? $"a copy of {card} plays itself, and which pile it was in isn't followed"
                : $"a copy of {card} plays itself from its owner's {copy.Pile.ToString().ToLowerInvariant()} pile, which the simulator doesn't follow";
            return new[] { state };
        }
        var built = copy.Card.PlaysItself;
        if (built == null)
        {
            state.AutoPlaysUnknown = true;
            state.Unmodelled ??= $"a copy of {card} plays itself, a play that isn't built";
            return new[] { state };
        }
        var player = state.MutablePlayer(owner);
        player.ExhaustPile = Math.Max(0, player.ExhaustPile - 1);
        // It leaves the pile's list (decision #746: the copies there are cards of it), and where its play exhausts it again it's back at the list's end as the
        // card it was there.
        var listedThere = LeavesExhaustList(player, copy.Card);
        return PlayFromPile(state, owner, copy.Card, forceExhaust: listedThere?.ExhaustOnNextPlay == true, upgrade: false, playsAs: built,
            exhaustedBack: (branch, flagged) =>
            {
                if (listedThere != null) ExhaustedBack(branch, owner, listedThere with { AfterUnordered = false, ExhaustOnNextPlay = flagged });
            });
    }

    /// <summary>
    /// A followed copy leaves its owner's exhaust pile (SimPlayer.ExhaustCards, decision #746): the first card of the pile's list that is a copy of its profile
    /// (copies of one profile act alike), which it returns; null where the list holds none.
    /// </summary>
    private static SimExhaustedCard? LeavesExhaustList(SimPlayer player, SimDrawCard copy)
    {
        var exhausted = player.ExhaustCards;
        if (exhausted == null) return null;
        var at = exhausted.IndexOfCopy(copy.Key);
        if (at < 0) return null;
        player.ExhaustCards = exhausted.Without(at);
        return exhausted.Cards[at];
    }

    /// <summary>
    /// A card back at the end of its owner's exhaust pile's list (its play exhausted it again: SimEngine.PlayFromPile's exhaustedBack). Both callers took the
    /// card from that list, and nothing in a run clears a list once it's there, so the list is always held here; none is a list nobody follows, left so.
    /// </summary>
    private static void ExhaustedBack(SimState state, int owner, SimExhaustedCard card)
    {
        var player = state.MutablePlayer(owner);
        if (player.ExhaustCards is { } now) player.ExhaustCards = now.Appended(card);
    }

    /// <summary>Why a copy's move out of its owner's exhaust pile is unknown: it still carries Havoc's ExhaustOnNextPlay there, which no other pile follows.</summary>
    internal const string ExhaustFlagLeavesThePile = "a card Havoc exhausted unplayed left your exhaust pile still marked to exhaust on its next play";

    /// <summary>
    /// PlayerCombatState.EndOfTurnCleanup (both branches: CardModel.EndOfTurnCleanup of every card in every pile, after the hand's flush as the player's turn
    /// ends): Havoc's ExhaustOnNextPlay off every card of <paramref name="owner"/>'s exhaust pile's list (decision #825).
    /// </summary>
    internal static void ExhaustFlagsCleared(SimState state, int owner)
    {
        var list = state.Player(owner)?.ExhaustCards;
        if (list == null || !list.Cards.Any(card => card.ExhaustOnNextPlay)) return;
        state.MutablePlayer(owner).ExhaustCards = list.With(list.Cards.Select(card => card.ExhaustOnNextPlay ? card with { ExhaustOnNextPlay = false } : card).ToList());
    }

    /// <summary>
    /// The discard pile once <paramref name="listed"/> has left its place there. Where the pile's order of followed copies is kept, it's the first of its
    /// profile there: the pass tells them from the first, and every copy of its profile listed before it acted as it does (copies of one profile answer the
    /// hook's test alike: what it reads, the copy's profile and pile and the board's history, none of them changes for it), so each has left its place for
    /// the hand or for the pile's bottom, after the ones still in theirs. Else one of its profile (its order not known).
    /// </summary>
    private static SimDrawPile WithoutDiscardedCopy(SimDrawPile pile, SimListedCopy listed)
    {
        var key = listed.Copy.Card.Key;
        if (!listed.OrderUnknown && pile.KnownDiscardOrder() is { } order)
            for (var i = 0; i < order.Count; i++)
                if (order[i].Key == key) return pile.WithoutDiscardedAt(order, i);
        return pile.WithoutOneDiscarded(pile.Discard.FindIndex(group => group.Card.Key == key));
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
        // Into the exhaust pile it joins that pile's list with the cards exhausted with it (decision #746: SimEngine.ExhaustedIntoPile).
        if (to is not (SimCopyPile.Draw or SimCopyPile.Discard or SimCopyPile.Exhaust)) CopyGoes(player, held with { Pile = to });
        return true;
    }

    /// <summary>
    /// Every copy held in its owner's hand goes to <paramref name="to"/> (the whole hand taken: exhausted, or to a pile not followed). Exhausted, they join the
    /// end of the exhaust pile's list together, in the hand's order, which isn't held (SimExhaustedCard.AfterUnordered: decision #746).
    /// </summary>
    private static void HandCopiesGo(SimPlayer player, SimCopyPile to)
    {
        var copies = player.Copies;
        if (copies == null || !copies.Any(copy => copy.Pile == SimCopyPile.Hand)) return;
        if (to != SimCopyPile.Exhaust)
        {
            player.Copies = Ordered(copies.Select(copy => copy.Pile == SimCopyPile.Hand ? copy with { Pile = to } : copy));
            return;
        }
        var list = player.ExhaustCards ?? SimExhaustList.Followed;
        var first = true;
        foreach (var copy in copies)
        {
            if (copy.Pile != SimCopyPile.Hand) continue;
            list = list.Appended(ExhaustedCopy(list, copy.Card) with { AfterUnordered = !first });
            first = false;
        }
        player.ExhaustCards = list;
        var rest = copies.Where(copy => copy.Pile != SimCopyPile.Hand).ToList();
        player.Copies = rest.Count > 0 ? rest : null;
    }

    /// <summary>
    /// A followed copy as it joins its owner's exhaust pile's list (decision #746), its own profile <paramref name="card"/>: what it is there its exhausted
    /// profile where the list is read whole (unread where it carries none), else its own.
    /// </summary>
    private static SimExhaustedCard ExhaustedCopy(SimExhaustList list, SimDrawCard card) =>
        new(list.Whole ? card.Exhausted ?? SimExhaustedCard.UnreadListed : card.Exhausted ?? card) { Pile = card };

    /// <summary>The copies held in a player's hand (RunLeaveHand: cards the simulation follows there).</summary>
    private static int HandCopies(SimPlayer player) => player.Copies?.Count(copy => copy.Pile == SimCopyPile.Hand) ?? 0;

    /// <summary>
    /// A card of a followed class played from its owner's hand: it's in the play pile while it's played (CardModel.OnPlayWrapper's CardPileCmd.Add to
    /// PileType.Play), the copy of its class held in their hand.
    /// </summary>
    private static void CopyPlayed(SimPlayer player, CardPlayAction cardPlayAction)
    {
        var card = cardPlayAction.Play.Card.Name;
        var copies = player.Copies;
        if (!FollowsCopies(card) || copies == null) return;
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
    /// <returns>The copy's profile where it went to the exhaust pile (it joins that pile's list there: PlayedIntoExhaustPile), else null.</returns>
    private static SimDrawCard? PlayedCopyResolves(SimState state, CardPlayAction cardPlayAction)
    {
        var owner = cardPlayAction.Play.Owner;
        var card = cardPlayAction.Play.Card.Name;
        if (FightOver(state) || !FollowsCopies(card)) return null;
        var played = state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Play && copy.Card.Listens == card);
        if (played == null) return null;
        var player = state.MutablePlayer(owner);
        CopyLeaves(player, played);
        switch (state.PlayResultLocation)
        {
            case SimResultLocation.HandTop: CopyGoes(player, played with { Pile = SimCopyPile.Hand }); break;
            case SimResultLocation.Exhaust: return played.Card;
            // Into the draw or discard pile as its profile (PlayedOntoDrawPile, PlayedIntoDiscardPile), listed there; one not read is a copy not followed.
            case SimResultLocation.DrawTop or SimResultLocation.Default when cardPlayAction.PileProfile?.Listens != card || !DrawsFromPile(state, owner):
                CopyGoes(player, played with { Pile = SimCopyPile.Unknown });
                break;
        }
        return null;
    }

    /// <summary>
    /// A card of a followed class auto-played from a pile (PlayFromPile): in the play pile while it plays (one from the exhaust pile already left that
    /// pile's list: decision #746). False for one not followed.
    /// </summary>
    private static bool PileCopyPlays(SimState state, int owner, SimDrawCard card)
    {
        if (!FollowsCopies(card.Listens) || state.Player(owner) == null) return false;
        CopyGoes(state.MutablePlayer(owner), new SimFollowedCopy(card, SimCopyPile.Play));
        return true;
    }

    /// <summary>
    /// A card of a followed class auto-played from a pile resolved (PlayFromPile): out of the play pile to where its play sent it, the draw and discard piles
    /// holding it as its profile (its caller's), the exhaust pile's list too (its caller's: decision #746); into the hand, held here.
    /// </summary>
    private static void PileCopyResolves(SimState state, int owner, SimDrawCard card, SimResultLocation location)
    {
        var played = state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Play && copy.Card.Key == card.Key);
        if (played == null) return;
        var player = state.MutablePlayer(owner);
        CopyLeaves(player, played);
        if (FightOver(state)) CopyGoes(player, played);
        else if (location == SimResultLocation.HandTop) CopyGoes(player, played with { Pile = SimCopyPile.Hand });
        else if (location == SimResultLocation.Exhaust) { }
        else if (location is not (SimResultLocation.DrawTop or SimResultLocation.Default)) CopyGoes(player, played with { Pile = SimCopyPile.Unknown });
        // Into a draw or discard pile not followed by card (decision #553: a teammate's).
        else if (player.Draw == null) CopyGoes(player, played with { Pile = SimCopyPile.Unfollowed });
    }

    /// <summary>
    /// A card of a followed class auto-played from a pile that went to the discard pile unplayed (PlayFromPile: CardCmd.AutoPlay's MoveToResultPileWithoutPlaying,
    /// a listener's ShouldPlay saying no or no enemy to aim at): the discard pile holding it as its profile, or one not followed by card holding it as a copy
    /// in one of its owner's piles not followed (decision #553: a teammate's).
    /// </summary>
    private static void PileCopyUnplayed(SimState state, int owner, SimDrawCard card)
    {
        if (!FollowsCopies(card.Listens) || state.Player(owner) is not { Draw: null }) return;
        CopyGoes(state.MutablePlayer(owner), new SimFollowedCopy(card, SimCopyPile.Unfollowed));
    }

    /// <summary>
    /// A card of a followed class in its owner's hand auto-played from there that goes to the discard pile unplayed (AutoPlays' PlayFromHand: a ShouldPlay
    /// saying no, no enemy to aim at) or whose play isn't built. One unplayed goes to the discard pile as <paramref name="landsAs"/> (decision #820:
    /// UnplayedIntoDiscardPile), held there where that's its profile and the pile is followed by card, as a played one is (CopyPlayed); anywhere else, and
    /// for a play not built (<paramref name="landsAs"/> null), where it goes after isn't followed. One that plays is followed as a hand card's play.
    /// </summary>
    private static void HandCopyAutoPlayed(SimPlayer player, string card, SimDrawCard? landsAs)
    {
        if (!FollowsCopies(card)) return;
        var held = player.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Hand && copy.Card.Listens == card);
        if (held == null) return;
        CopyLeaves(player, held);
        if (landsAs?.Listens != card || player.Draw == null) CopyGoes(player, held with { Pile = SimCopyPile.Unknown });
    }

    /// <summary>
    /// A card in its owner's hand an auto-play didn't play that exhausts itself (LeavesHandUnplayed, decision #822): into their exhaust pile as a played one
    /// goes there (IntoExhaustPile), its exhausted profile <paramref name="profile"/>; a followed copy of its class held in their hand joins the pile's list
    /// as itself.
    /// </summary>
    private static void HandCardIntoExhaustPile(SimState state, int owner, string card, SimDrawCard? profile, SimDrawCard? pileProfile)
    {
        if (state.Player(owner) == null) return;
        SimDrawCard? copy = null;
        var player = state.MutablePlayer(owner);
        var held = FollowsCopies(card) ? player.Copies?.FirstOrDefault(handCopy => handCopy.Pile == SimCopyPile.Hand && handCopy.Card.Listens == card) : null;
        if (held != null)
        {
            CopyLeaves(player, held);
            copy = held.Card;
        }
        IntoExhaustPile(state, owner, profile, pileProfile, copy);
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
            if (!FollowsCopies(card.Listens)) continue;
            var gone = state.Player(owner)?.Copies?.FirstOrDefault(copy => copy.Pile == SimCopyPile.Unknown && copy.Card.Key == card.Key);
            if (gone == null) continue;
            CopyLeaves(state.MutablePlayer(owner), gone);
        }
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
