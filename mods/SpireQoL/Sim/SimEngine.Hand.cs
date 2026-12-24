namespace SpireQoL.Sim;

/// <summary>A card in a player's hand changed by a power's or relic's code, and what it costs (decompile v0.114.0).</summary>
public static partial class SimEngine
{
    /// <summary>
    /// CardCmd.Exhaust of every card in <paramref name="player"/>'s hand, in turn (ExhaustHandStep, decision #486: Pael's Eye's BeforeSideTurnEndEarly):
    /// each an exhaust its listeners hear (Feel No Pain, Charon's Ashes, Forgotten Soul react to each); then nothing is left in that hand to act, exhaust as
    /// Ethereal or be picked as the turn ends. Where the hand an end-of-turn pick takes from holds every card in it by its read facts (KnownHand: decision
    /// #614), each exhaust is about its card, in the hand's order, so a listener testing its type (Burning Sticks) is followed; elsewhere its card isn't known.
    /// </summary>
    internal static IEnumerable<SimState> ExhaustWholeHand(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (simPlayer is not { HandCount: > 0 }) return new[] { state };
        var cards = ReadsHandSize(state, simPlayer).HandCount;
        var known = KnownHand(state, simPlayer, cards);
        // The cards it exhausts are the hand as the loop starts (its ToList): what they'd do as the turn ends is gone, and a card a listener puts into the hand
        // as one exhausts (Burning Sticks' copy) stays there. Each leaves the hand before its exhaust is told (CardCmd.Exhaust moves it, then the hook).
        var emptied = state.MutablePlayer(player);
        emptied.Fading = 0;
        emptied.FadingCleared();
        emptied.TurnEndCards = new();
        if (emptied.AutoHand is { Count: > 0 }) emptied.AutoHand = new();
        if (emptied.UnplayableHand is { Count: > 0 }) emptied.UnplayableHand = new();
        emptied.HandListsStale = false;
        HandCopiesGo(emptied, SimCopyPile.Exhaust);
        IEnumerable<SimState> exhausted = new[] { state };
        for (var i = 0; i < cards; i++)
        {
            var card = known?[i];
            exhausted = Then(exhausted, branch =>
            {
                var leaving = branch.MutablePlayer(player);
                leaving.HandCount = Math.Max(0, leaving.HandCount - 1);
                return ProcCardEvent(branch, CardEvent.Exhausted, count: 1, player, indirect: false, card: card);
            });
        }
        return exhausted.ToList();
    }

    /// <summary>
    /// Every card in a player's hand as an exhaust's card (decision #614), where the hands an end-of-turn pick takes from hold them all (SimPlayer.AutoHand and
    /// UnplayableHand: the cards read at the board, and the drawn and made cards a read profile names, decisions #591 and #606; <paramref name="cards"/> of them,
    /// none in play, nothing joining that they don't follow, no card gone that they may still hold: SimPlayer.HandListsStale, decision #615): each card as what
    /// the simulation follows of it (SimCard.Picked: its type and Ethereal, its class and anything else a test asks unknown). Null where a card can't be named.
    /// </summary>
    private static IReadOnlyList<SimCard>? KnownHand(SimState state, SimPlayer simPlayer, int cards)
    {
        var playable = simPlayer.AutoHand;
        if (state.AutoPlaysUnknown || playable == null || simPlayer.PlayingFromHand > 0 || simPlayer.HandListsStale) return null;
        var unplayable = simPlayer.UnplayableHand ?? (IReadOnlyList<SimHandCard>)Array.Empty<SimHandCard>();
        if (playable.Count + unplayable.Count != cards) return null;
        var known = new List<SimCard>(cards);
        foreach (var handCard in playable.Concat(unplayable))
        {
            var facts = handCard.Card;
            if (facts is not { Type: not SimCardType.None }) return null;
            known.Add(new SimCard("", facts.Type) { Picked = true, Ethereal = facts.Ethereal });
        }
        return known;
    }

    /// <summary>
    /// CardCmd.Upgrade of a player's cards in <paramref name="piles"/> (UpgradeCardsAction; <paramref name="source"/> names what upgrades them). The command
    /// runs no hook (UpgradeInternal, FinalizeUpgradeInternal on each card), so what it changes is what the simulator reads of an upgraded card later:
    /// in the hand (UpgradeInHand); in the draw and discard piles, a card drawn or taken from there, or played off the top, whose profile an upgrade
    /// could change (SimDrawCard.Upgradable: SimPlayer.PilesUpgraded makes that unknown); in the exhaust pile, a card that plays itself from there as the
    /// turn ends (Howl from Beyond: a copy there whose own hook plays it, SimDrawCard.PlaysItself, decision #553) that can be upgraded, its upgraded profile where
    /// it's read and every card there is upgraded (decision #734). I Am Invincible on top of a draw pile not followed by card (SimPlayer.InvincibleTop) the same:
    /// its upgraded profile, unknown where random cards are upgraded or that isn't read (decision #734); on one followed, it plays as any card played from that
    /// pile does (its upgraded profile where read, else unknown: decision #657).
    /// </summary>
    internal static void UpgradeCards(SimState state, int player, UpgradedPiles piles, string source, bool random = false, bool picked = false, UnseenUpgrade? unseen = null,
        Func<int, int>? givenBack = null)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null) return;
        // Every card of a teammate's hand: the ones it could hold are upgraded there, where the board read them so (decision #922). Else which of them are isn't
        // followed (decision #892).
        if (unseen != null && simPlayer.Unseen is { Unknown: null } held && held.SameAs(unseen.Before)) state.MutablePlayer(player).Unseen = unseen.After;
        else UnseenChanged(state, player);
        // A card of your hand you pick (decision #615): an end-of-turn pick among the hand's lists one of whose cards could be it isn't known.
        if (picked)
        {
            // The pick may be a card whose upgrade gives it Retain (decision #709).
            if (piles.HasFlag(UpgradedPiles.Hand) && simPlayer.RetainIfUpgraded > 0)
            {
                var given = state.MutablePlayer(player);
                given.MayRetain++;
                given.RetainIfUpgraded--;
            }
            if (simPlayer.AutoHand?.Any(card => card.Card?.Upgradable != false) == true || simPlayer.UnplayableHand?.Any(card => card.Card?.Upgradable != false) == true)
                state.AutoPlaysUnknown = true;
            return;
        }
        if (piles.HasFlag(UpgradedPiles.Hand)) UpgradeInHand(state, player, source, every: !random, givenBack);
        if ((piles & (UpgradedPiles.Draw | UpgradedPiles.Discard)) != 0)
        {
            // I Am Invincible alone in a draw pile not followed by card (decision #734): every card there upgraded, its upgraded profile where it's read; one
            // that can't be upgraded changes nothing; else unknown (random ones, or its upgrade not read).
            if (piles.HasFlag(UpgradedPiles.Draw) && simPlayer.InvincibleTop is { Upgradable: true } top && simPlayer.Draw == null)
            {
                if (!random && top.UpgradedTo is { } upgradedTop) state.MutablePlayer(player).InvincibleTop = upgradedTop;
                else state.Unmodelled ??= $"{source} upgrades your draw pile, and I Am Invincible plays from its top as the turn ends";
            }
            // Every card there upgraded, each one an upgrade could change read upgraded at the board (decision #363: SimDrawCard.UpgradedTo): its profile
            // now that one. Random cards, or one whose upgrade isn't read: what's drawn, taken or played from there that could have been isn't known.
            if (simPlayer.Draw != null && !simPlayer.PilesUpgraded)
            {
                if (!random && simPlayer.Draw.WithUpgraded(piles.HasFlag(UpgradedPiles.Draw), piles.HasFlag(UpgradedPiles.Discard)) is { } upgraded)
                    state.MutablePlayer(player).Draw = upgraded;
                else state.MutablePlayer(player).PilesUpgraded = true;
            }
        }
        // A copy there that plays itself as the turn ends (Howl from Beyond, decision #553): every card there upgraded, the copies whose upgraded profile is read
        // are that profile now (decision #734); random ones, or one whose upgrade isn't read, unknown.
        if (piles.HasFlag(UpgradedPiles.Exhaust) && simPlayer.ExhaustCards is { } exhaustList)
        {
            if (!random && exhaustList.Cards.Any(card => card.IsCopy && card.Pile is { Upgradable: true, UpgradedTo: not null }))
                state.MutablePlayer(player).ExhaustCards = exhaustList = exhaustList.With(exhaustList.Cards.Select(card =>
                    card.IsCopy && card.Pile is { Upgradable: true, UpgradedTo: { } upgraded } ? card with { Pile = upgraded, Listed = ReferenceEquals(card.Listed, card.Pile) ? upgraded : card.Listed } : card).ToList());
            if (exhaustList.Cards.Any(card => card.IsCopy && card.Pile!.PlaysItself != null && card.Pile.Upgradable))
                state.Unmodelled ??= $"{source} upgrades your exhaust pile, and a card there that can be upgraded plays itself as the turn ends";
        }
        // The exhaust pile's cards a card auto-plays (decision #360): every card there upgraded, each listed one an upgrade could change is its upgraded profile
        // where that's read (SimDrawCard.UpgradedTo, decision #363), as the copies there are (decision #734). Random ones, or one whose upgrade isn't read: one
        // that can be upgraded isn't known once played from there (ExhaustUpgraded).
        if (piles.HasFlag(UpgradedPiles.Exhaust) && state.Player(player)!.ExhaustCards is { Whole: true, Upgraded: false } listed)
            state.MutablePlayer(player).ExhaustCards = random ? listed with { Upgraded = true } : ExhaustListUpgraded(listed);
    }

    /// <summary>
    /// Every card of the exhaust pile's list upgraded (decision #744): each one an upgrade could change (SimDrawCard.Upgradable) its upgraded profile where
    /// it's read, the list unknown for the rest (SimExhaustList.Upgraded) where one's isn't.
    /// </summary>
    private static SimExhaustList ExhaustListUpgraded(SimExhaustList listed)
    {
        List<SimExhaustedCard>? upgraded = null;
        var unread = false;
        for (var i = 0; i < listed.Cards.Count; i++)
        {
            if (!listed.Cards[i].Listed.Upgradable) continue;
            var upgradedTo = listed.Cards[i].Listed.UpgradedTo;
            if (upgradedTo == null)
            {
                unread = true;
                continue;
            }
            upgraded ??= listed.Cards.ToList();
            upgraded[i] = upgraded[i] with { Listed = upgradedTo };
        }
        return (upgraded == null ? listed : listed.With(upgraded)) with { Upgraded = unread };
    }

    /// <summary>
    /// CardCmd.Upgrade of <paramref name="count"/> random cards of a player's discard pile among those that can be upgraded (decision #683: Drain Power's
    /// TakeRandom of the pile's IsUpgradable cards), each way the roll can go a branch: a draw of that many without replacement over the pile's groups that can
    /// be upgraded (a followed card that can, SimDrawCard.Upgradable; a plain one that can, PlainUpgradable), each with its multivariate hypergeometric chance,
    /// the cards it takes their upgraded profile (UpgradedTo); fewer such cards than the count, all of them. A followed copy upgraded leaves the pile's order of
    /// followed copies unknown (which copy isn't known). Where the roll's population isn't read (a card there of unknown kind, the piles already upgraded
    /// unknown) or a card it takes has no upgraded profile read, that branch is as an upgrade of random cards was before (UpgradeCards: what's taken from the
    /// pile that could have been upgraded is unknown).
    /// </summary>
    internal static IEnumerable<SimState> UpgradeRandomDiscarded(SimState state, int player, int count, string source)
    {
        if (count <= 0) return new[] { state };
        var simPlayer = state.Player(player);
        if (simPlayer == null) return new[] { state };
        var pile = simPlayer.Draw;
        if (pile == null || simPlayer.PilesUpgraded || pile.Discard.Exists(group => group.Card.Unread != null))
        {
            UpgradeCards(state, player, UpgradedPiles.Discard, source, random: true);
            return new[] { state };
        }
        var rolled = new List<int>();
        var total = 0;
        for (var i = 0; i < pile.Discard.Count; i++)
        {
            if (!pile.Discard[i].Card.Upgradable && !pile.Discard[i].Card.PlainUpgradable) continue;
            rolled.Add(i);
            total += pile.Discard[i].Count;
        }
        var taken = Math.Min(count, total);
        if (taken == 0) return new[] { state };
        var ways = WaysToTake(total, taken);
        var weight = state.Weight;
        var allocations = new List<int[]>();
        void Allocate(int at, int left, int[] each)
        {
            if (at == rolled.Count)
            {
                if (left == 0) allocations.Add((int[])each.Clone());
                return;
            }
            for (var take = Math.Min(left, pile.Discard[rolled[at]].Count); take >= 0; take--)
            {
                each[at] = take;
                Allocate(at + 1, left - take, each);
            }
        }
        Allocate(at: 0, taken, new int[rolled.Count]);
        var result = new List<SimState>(allocations.Count);
        for (var way = 0; way < allocations.Count; way++)
        {
            var each = allocations[way];
            var branch = way == allocations.Count - 1 ? state : state.Clone();
            var chance = 1.0;
            for (var i = 0; i < rolled.Count; i++) chance *= WaysToTake(pile.Discard[rolled[i]].Count, each[i]);
            branch.Weight = weight * chance / ways;
            branch.MutablePlayer(player).Draw = UpgradedDiscards(pile, rolled, each) ?? pile;
            if (ReferenceEquals(branch.Player(player)!.Draw, pile)) branch.MutablePlayer(player).PilesUpgraded = true;
            result.Add(branch);
        }
        return result;
    }

    /// <summary>
    /// The pile with <paramref name="each"/> cards of each rolled discard group upgraded (their UpgradedTo, merged into a group of that profile where there is
    /// one); null where one taken has no upgraded profile read.
    /// </summary>
    private static SimDrawPile? UpgradedDiscards(SimDrawPile pile, List<int> rolled, int[] each)
    {
        var groups = new List<SimDrawGroup>(pile.Discard);
        var orderKept = true;
        var upgraded = new List<SimDrawGroup>();
        for (var i = 0; i < rolled.Count; i++)
        {
            if (each[i] == 0) continue;
            var group = pile.Discard[rolled[i]];
            var to = group.Card.UpgradedTo;
            if (to == null) return null;
            groups[rolled[i]] = group with { Count = group.Count - each[i] };
            upgraded.Add(new SimDrawGroup(to, each[i]));
            if (group.Card.Listens != null && FollowsCopies(group.Card.Listens)) orderKept = false;
        }
        groups.RemoveAll(group => group.Count == 0);
        foreach (var added in upgraded)
        {
            var at = groups.FindIndex(group => group.Card.Key == added.Card.Key);
            if (at >= 0) groups[at] = groups[at] with { Count = groups[at].Count + added.Count };
            else groups.Add(added);
        }
        return new SimDrawPile { Top = pile.Top, Rest = pile.Rest, Discard = groups, DiscardOrder = orderKept ? pile.DiscardOrder : null };
    }

    /// <summary>The ways to choose <paramref name="taken"/> of <paramref name="cards"/> (a binomial coefficient, as a double).</summary>
    private static double WaysToTake(int cards, int taken)
    {
        var ways = 1.0;
        for (var i = 0; i < taken; i++) ways = ways * (cards - i) / (i + 1);
        return ways;
    }

    /// <summary>
    /// A card of a player's hand they pick made Ethereal (EtherealInHandAction; decision #348): one there that isn't Ethereal on its own (the pick's filter,
    /// Sculpting Strike's), none when there's none (the pick finds nothing). It exhausts as the turn ends (SimPlayer.Fading); a card already fading only
    /// through a keyword pass (Hex's Hexed cards, not Ethereal of their own: KeywordSources.Local), is picked only when no other is left, and then fades on
    /// its own (the pass no longer decides it: SimPlayer.KeywordFading). What depends on which card it is (one acting in hand as the turn ends, which doesn't
    /// exhaust) isn't simulated (decision #188).
    /// </summary>
    internal static void EtherealInHand(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null) return;
        var inHand = simPlayer.HandCount - simPlayer.PlayingFromHand;
        if (inHand - (simPlayer.Fading - simPlayer.KeywordFading.Count) <= 0) return;
        var changed = state.MutablePlayer(player);
        if (inHand - simPlayer.Fading > 0) { changed.Fading++; changed.FadingJoins(SimCardType.None); }
        else changed.KeywordFadingLeaves(card: null);
    }

    /// <summary>
    /// A card of a player's hand they pick given Retain (RetainInHandAction; decision #707: Snap's): one more card that may keep Retain through the hand's
    /// flush as the turn ends (SimPlayer.MayRetain), none when the hand holds none (the pick finds nothing). Which card is a pick (decision #188).
    /// </summary>
    internal static void RetainInHand(SimState state, int player)
    {
        if (state.Player(player) is not { } simPlayer || simPlayer.HandCount - simPlayer.PlayingFromHand <= 0) return;
        state.MutablePlayer(player).MayRetain++;
    }

    /// <summary>
    /// Retain given to the cards the play drew (RetainInHandAction.Drawn, decision #709: main's Expertise): each card its play drew so far may keep it
    /// through the flush (the play's log of its draws, its replays' included: never fewer than the cards given it).
    /// </summary>
    internal static void RetainDrawn(SimState state, int player)
    {
        var drawn = state.Fired[SimKeys.PlayEvent(CardEvent.Drawn)];
        if (drawn > 0 && state.Player(player) != null) state.MutablePlayer(player).MayRetain += drawn;
    }

    /// <summary>
    /// <paramref name="count"/> cards of <paramref name="card"/>'s profile joined <paramref name="player"/>'s hand (drawn, taken, made, brought back: decision
    /// #709): each may keep Retain through the flush as the turn ends (SimPlayer.MayRetain) where its profile isn't read (none, or Unread), keeps Retain
    /// (SimDrawCard.Retains), or something on its owner gives a card Retain as it joins (RetainGivenAsItJoins); else, one whose upgrade gives it Retain
    /// counts among the cards an upgrade of the hand would (SimPlayer.RetainIfUpgraded), and any other can't keep it.
    /// </summary>
    internal static void RetainJoins(SimState state, int player, SimDrawCard? card, int count = 1)
    {
        if (count <= 0) return;
        var simPlayer = state.Player(player);
        if (simPlayer == null) return;
        // One whose upgrade gives it Retain, from piles some of whose cards were upgraded (random ones, or ones whose upgrade isn't read), may be upgraded.
        if (card == null || card.Unread != null || card.Retains || card.RetainsUpgraded && simPlayer.PilesUpgraded || RetainGivenAsItJoins(state, player))
            state.MutablePlayer(player).MayRetain += count;
        else if (card.RetainsUpgraded) state.MutablePlayer(player).RetainIfUpgraded += count;
    }

    /// <summary>
    /// A listener of <paramref name="player"/>'s gives a card of theirs Retain as it joins their hand (decision #709: ReadModel.GivesRetain, read from its
    /// code: Phantom Blades' keyword pass on its owner's Shivs on beta, its AfterCardEnteredCombat on main), so a card joining may keep Retain whatever its
    /// profile (which card the pass reaches isn't asked of it).
    /// </summary>
    private static bool RetainGivenAsItJoins(SimState state, int player)
    {
        foreach (var (model, owner) in Listeners(state))
            if (owner == player && model is ReadModel { GivesRetain: true }) return true;
        return false;
    }

    /// <summary>
    /// A power that gives its owner's cards Retain landed on a player (decision #709: ReadModel.GivesRetain, Phantom Blades: beta's keyword pass reaches the
    /// Shivs in their hand from now on, main's AfterApplied gives each Retain): which cards in the hand it reaches isn't followed, so each may keep Retain
    /// (the card being played from it aside).
    /// </summary>
    internal static void RetainWholeHand(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null) return;
        var inHand = simPlayer.HandCount - simPlayer.PlayingFromHand;
        if (simPlayer.MayRetain < inHand) state.MutablePlayer(player).MayRetain = inHand;
    }

    /// <summary>
    /// CardCmd.Upgrade of cards in a player's hand (every one, or random ones: TunePower's; a card you pick is a card, decision #188): followed while
    /// no card in that hand that can be upgraded acts later in a way the simulator reads from the board (SimPlayer.UpgradableAtTurnEnd: Ethereal, or
    /// acting in hand as the turn ends: Burn), and no card Stampede or Simpleton could auto-play from it can be (their plays are built at the
    /// board: SimState.AutoPlaysUnknown then). Anything else of a hand card's (its numbers) is read when it's played, a later decision.
    /// </summary>
    /// <param name="givenBack">The upgrades each card of the hand takes, by its id there, where that's read (decision #924: Dampen's cards); null: which it
    /// upgrades isn't known.</param>
    internal static void UpgradeInHand(SimState state, int player, string source, bool every = false, Func<int, int>? givenBack = null)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null) return;
        // A card there whose upgrade gives it Retain (decision #709: its OnUpgrade's AddKeyword, Dredge's, Scrawl's) may keep it through the flush now; of
        // random ones, any may be one.
        if (simPlayer.RetainIfUpgraded > 0)
        {
            var given = state.MutablePlayer(player);
            given.MayRetain += given.RetainIfUpgraded;
            given.RetainIfUpgraded = 0;
            simPlayer = given;
        }
        if (simPlayer.UpgradableAtTurnEnd > (givenBack != null ? simPlayer.GiveBackRead : 0))
            state.Unmodelled ??= $"{source} upgrades cards in hand, and one that acts as the turn ends could be one";
        // A copy there that plays itself from the exhaust pile as the turn ends (Howl from Beyond, decision #553): every card upgraded, one whose upgraded
        // profile is read is that profile now (decision #734). Otherwise its play of itself is its profile's, built at the board, not its upgraded copy's:
        // one that could be upgraded has none from now, unknown if it plays (SimEngine.CopyPlaysItself).
        if (every && simPlayer.Copies?.Any(copy => copy.Pile == SimCopyPile.Hand && copy.Card is { Upgradable: true, UpgradedTo: not null }) == true)
            state.MutablePlayer(player).Copies = UpgradedCopies(simPlayer.Copies, SimCopyPile.Hand);
        if (state.Player(player)!.Copies is { } copies && copies.Any(UpgradesItsPlayOfItself))
            state.MutablePlayer(player).Copies = copies.Select(copy => UpgradesItsPlayOfItself(copy) ? copy with { Card = copy.Card with { PlaysItself = null } } : copy).ToList();
        if (givenBack != null)
        {
            GiveBackInHand(state, player, source, givenBack);
            return;
        }
        if (!every)
        {
            // Random ones (Tune's): which isn't known, so one whose upgrade changes what it does as the turn ends (read at the board) isn't either.
            if (simPlayer.TurnEndCards.Any(card => card.Upgraded is { } upgraded && upgraded.Amount != card.Amount))
                state.Unmodelled ??= $"{source} upgrades random cards in hand, and one that acts as the turn ends could be one";
            if (simPlayer.AutoHand?.Any(card => card.Card?.Upgradable != false) == true || simPlayer.UnplayableHand?.Any(card => card.Card?.Upgradable != false) == true)
                state.AutoPlaysUnknown = true;
            return;
        }
        // Every card (decision #363): each read upgraded at the board is that one now (TurnEndCard.Upgraded, SimHandCard.Upgraded); an auto-play's pick
        // among cards one of which could be upgraded but isn't read isn't known.
        var changed = state.MutablePlayer(player);
        if (simPlayer.TurnEndCards.Any(card => card.Upgraded != null)) changed.TurnEndCards = simPlayer.TurnEndCards.Select(card => card.Upgraded ?? card).ToList();
        if (simPlayer.AutoHand is { } hand)
        {
            if (hand.Any(card => card.Upgraded == null && card.Card?.Upgradable != false)) state.AutoPlaysUnknown = true;
            else changed.AutoHand = hand.Select(card => card.Upgraded ?? card).ToList();
        }
        // An Unplayable card's upgraded copy isn't read (only its cost is followed, for Mummified Hand's pick): one that could change makes the pick unknown.
        if (simPlayer.UnplayableHand?.Any(card => card.Card?.Upgradable != false) == true) state.AutoPlaysUnknown = true;
    }

    /// <summary>
    /// The cards of a hand that get back the upgrades a power took off them (decision #924: Dampen's removal, CardCmd.Upgrade of each as many times as it had): one
    /// Stampede or Simpleton could pick is its upgraded copy (SimHandCard.Upgraded, one upgrade), and one that acts as the turn ends does what it did (SimPlayer.GiveBackRead:
    /// no card of the game's that acts in hand can be upgraded, so an Ethereal one still Ethereal). One not read, or one that joined the hand since (which of the pile's cards it was isn't followed), isn't known where an upgrade could change it.
    /// </summary>
    private static void GiveBackInHand(SimState state, int player, string source, Func<int, int> givenBack)
    {
        var hand = state.MutablePlayer(player);
        if (hand.TurnEndCards.Exists(card => card.Upgraded is { } upgraded && upgraded.Amount != card.Amount))
            state.Unmodelled ??= $"{source} upgrades random cards in hand, and one that acts as the turn ends could be one";
        bool Changes(SimHandCard card) => card.Card?.Upgradable != false && (card.Id <= 0 || givenBack(card.Id) > 0);
        if (hand.AutoHand is { } auto && auto.Exists(Changes))
        {
            if (auto.Exists(card => Changes(card) && (card.Upgraded == null || givenBack(card.Id) != 1))) state.AutoPlaysUnknown = true;
            else hand.AutoHand = auto.ConvertAll(card => Changes(card) ? card.Upgraded! : card);
        }
        if (hand.UnplayableHand?.Any(Changes) == true) state.AutoPlaysUnknown = true;
    }

    /// <summary>The followed copies with each one in <paramref name="pile"/> that can be upgraded and whose upgraded profile is read as that profile (decision #734).</summary>
    private static List<SimFollowedCopy> UpgradedCopies(IReadOnlyList<SimFollowedCopy> copies, SimCopyPile pile) =>
        copies.Select(copy => copy.Pile == pile && copy.Card is { Upgradable: true, UpgradedTo: { } upgraded } ? copy with { Card = upgraded } : copy).ToList();

    private static bool UpgradesItsPlayOfItself(SimFollowedCopy copy) => copy.Pile == SimCopyPile.Hand && copy.Card.PlaysItself != null && copy.Card.Upgradable;

    /// <summary>
    /// A hand card's live energy cost (CardEnergyCost.GetWithModifiers(CostModifiers.All), decision #334): its cost before global modifiers
    /// (SimHandCard.LocalCost), then Hook.ModifyEnergyCostInCombat on it: every listener's TryModifyEnergyCostInCombat in the game's order on the
    /// cost so far, then every listener's Late pass (Curious' Powers 1 less, Borrowed Time's 1 more, Corruption's Skills 0), at least 0. A cost
    /// below 0 stays (no cost: the hooks are skipped). An X cost is <see cref="XCost"/> (SimpletonPower orders it last). Null where it isn't known:
    /// a cost pass on the board the simulator doesn't run (SimState.CostsUnknown). A card read before the rule (no LocalCost: an old replay
    /// case) costs what the game showed then. <paramref name="pile"/>: the card's pile (your hand; the play pile while it's played).
    /// <paramref name="without"/>: listeners left out by name (the free-card powers, for the energy one saves: Procs/FreeCards), or none.
    /// </summary>
    internal static int? HandCost(SimState state, int player, SimHandCard card, SimCardPile pile = SimCardPile.Hand, IReadOnlyCollection<string>? without = null)
    {
        if (card.Cost == XCost) return XCost;
        var facts = card.Card;
        if (card.LocalCost == null || facts == null) return card.Cost;
        var cost = card.LocalCost.Value;
        if (card.CostUnknown != null) return MaskedCost(state, player, facts, pile, without);
        if (card.RolledCosts is { } rolled)
        {
            // A roll not yet read (decision #533): known where the passes give every outcome the same (a mask on it), else read where it's rolled.
            var first = LiveCost(state, player, rolled[0], facts, pile, without);
            for (var i = 1; i < rolled.Length && first != null; i++)
                if (LiveCost(state, player, rolled[i], facts, pile, without) != first) return null;
            return first;
        }
        return LiveCost(state, player, cost, facts, pile, without);
    }

    /// <summary>
    /// A hand card's live cost by its chance (decision #533): one cost certain, or each a rolled card's outcomes give with its share of them (each
    /// outcome as likely). Null where it isn't known (HandCost's null for a card with no roll).
    /// </summary>
    private static List<(int Cost, double Chance)>? HandCostChances(SimState state, int player, SimHandCard card)
    {
        var rolled = card.RolledCosts;
        var facts = card.Card;
        if (rolled == null || card.Cost == XCost || facts == null)
            return HandCost(state, player, card) is { } cost ? new List<(int, double)> { (cost, 1) } : null;
        var chances = new List<(int Cost, double Chance)>(rolled.Length);
        foreach (var local in rolled)
        {
            var liveCost = LiveCost(state, player, local, facts);
            if (liveCost == null) return null;
            var live = liveCost.Value;
            var at = chances.FindIndex(chance => chance.Cost == live);
            if (at >= 0) chances[at] = (live, chances[at].Chance + 1.0 / rolled.Length);
            else chances.Add((live, 1.0 / rolled.Length));
        }
        return chances;
    }

    /// <summary>
    /// The live cost of a hand card whose cost before global modifiers you don't know (SimHandCard.CostUnknown, decision #531): what the passes give
    /// whatever it is (a free power or Brilliant Scarf still masking it: 0), else null. Every cost pass in the game adds or takes away a number, sets
    /// 0 or clamps at 0 (Hook.ModifyEnergyCostInCombat's listeners, both decompiles), so a cost they give the same at 0 and at <see cref="FarAboveAnyCost"/>
    /// they give at every cost between.
    /// </summary>
    private static int? MaskedCost(SimState state, int player, SimCard facts, SimCardPile pile, IReadOnlyCollection<string>? without)
    {
        var low = LiveCost(state, player, 0, facts, pile, without);
        return low != null && low == LiveCost(state, player, FarAboveAnyCost, facts, pile, without) ? low : null;
    }

    private const int FarAboveAnyCost = 99;

    /// <summary>Why a hand card's live cost (HandCost) is null: a cost pass the simulator doesn't run, or a cost you don't know that no mask covers.</summary>
    private static string CostUnknownWhy(SimState state, SimHandCard card) =>
        state.CostsUnknown ?? card.CostUnknown ?? (card.RolledCosts != null ? RolledCostUnread : CostChangeUnknown);

    internal const string RolledCostUnread = "a cost in your hand rolled at random (Snecko Oil), read where the simulator doesn't branch on its roll";
    internal const string RolledCostReadAgain = "a cost in your hand rolled at random (Snecko Oil), read again after Simpleton's pick of the cheapest, which its roll took part in";

    /// <summary>
    /// <see cref="HandCost"/> of a card by its cost before global modifiers and its facts (a hand card's, or a drawn card's once in your hand:
    /// SimDrawCard.LocalCost, Costed). Null where it isn't known (SimState.CostsUnknown).
    /// </summary>
    internal static int? LiveCost(SimState state, int player, int cost, SimCard facts, SimCardPile pile = SimCardPile.Hand, IReadOnlyCollection<string>? without = null)
    {
        if (cost < 0) return cost;
        if (state.CostsUnknown != null) return null;
        var costed = new SimCostedCard(facts, player, pile);
        var listeners = Listeners(state);
        // The out value is the cost from here on, whatever the answer (the game's loop passes modifiedCost on).
        foreach (var (model, owner) in listeners)
            if (without == null || !without.Contains(model.Name)) model.TryModifyEnergyCostInCombat(state, owner, costed, cost, out cost);
        foreach (var (model, owner) in listeners)
            if (without == null || !without.Contains(model.Name)) model.TryModifyEnergyCostInCombatLate(state, owner, costed, cost, out cost);
        return Math.Max(0, cost);
    }

    /// <summary>
    /// A hand card's live star cost (CardModel.GetStarCostWithModifiers, decision #386): its star cost before the listeners' pass (SimHandCard.LocalStarCost:
    /// CurrentStarCost), then Hook.ModifyStarCost on it: every listener's TryModifyStarCost in the game's order on the cost so far. 0 for a card that
    /// costs no stars (no star cost, X stars, or a card read before the rule). Null where it isn't known: a cost pass on the board the simulator doesn't
    /// run (SimState.CostsUnknown). <paramref name="pile"/>: the card's pile (your hand; the play pile while it's played).
    /// </summary>
    internal static int? HandStarCost(SimState state, int player, SimHandCard card, SimCardPile pile = SimCardPile.Hand)
    {
        var facts = card.Card;
        if (card.LocalStarCost == null || facts == null) return 0;
        var cost = card.LocalStarCost.Value;
        if (state.CostsUnknown != null) return null;
        var costed = new SimCostedCard(facts, player, pile);
        // The out value is the cost from here on, whatever the answer (the game's loop passes modifiedCost on).
        foreach (var (model, owner) in Listeners(state)) model.TryModifyStarCost(state, owner, costed, cost, out cost);
        return cost;
    }

    /// <summary>Why Mummified Hand's pick is unknown where the Unplayable cards it picks among may hold one that left your hand (SimPlayer.HandListsStale).</summary>
    internal const string StaleHandPick = "Mummified Hand picks among your Unplayable cards, and one may have left your hand by a pick of yours";

    /// <summary>Why Mummified Hand's pick is unknown where your hand holds a card the cards it picks among don't (an Unplayable card joined it with Simpleton).</summary>
    internal const string UnlistedHandPick = "Mummified Hand picks among your whole hand, and a card joined it whose cost isn't followed";

    /// <summary>
    /// CardModel.SetToFreeThisTurn on the game's random pick among the cards in <paramref name="player"/>'s hand that cost energy or stars
    /// (CostsEnergyOrStars: an X cost doesn't), each at its live cost (HandCost) and live star cost (HandStarCost), as Mummified Hand picks
    /// (FreeInHandStep): first among those whose cost before any modifier or base star cost is above 0 (SimHandCard.CostsBeforeModifiers, decision
    /// #389), else among them all. What reads a hand card's cost in a simulation is the pick of the cheapest at the turn's end (SimpletonPower), from the hand
    /// as AutoHand holds it, which is then every playable card; the pick is among those and the Unplayable cards beside them (UnplayableHand, decision
    /// #393), as the game's is among your whole hand: a branch per card there that costs energy or stars, each equally likely, that card
    /// free (its local cost and star cost 0, the listeners' passes still on them). Otherwise nothing a simulation reads changes. A cost that isn't
    /// known makes the branch unknown (SimState.CostsUnknown). A rolled cost not yet read (decision #533) that costs in some outcomes and not in others
    /// is a branch each way first (SplitRolledCosting).
    /// <paramref name="played"/> is the card in play (SimCard.HandId), no longer in the hand.
    /// </summary>
    internal static IEnumerable<SimState> FreeInHand(SimState state, int player, int played)
    {
        var simPlayer = state.Player(player);
        var hand = simPlayer?.AutoHand;
        if (hand == null) UnseenCostsChanged(state, player); // a teammate's: which of the cards their hand could hold is free isn't known
        if (state.AutoPlaysUnknown || simPlayer is not { Simpleton: > 0 } || hand == null) return new[] { state };
        var costing = new List<SimHandCard>();
        var narrowed = new List<SimHandCard>();
        // The game picks among your whole hand (PileType.Hand's cards): its Unplayable cards too (UnplayableHand), whose being free changes nothing a
        // simulation reads, but takes the pick from the others.
        var unplayable = state.Player(player)!.UnplayableHand;
        // The Unplayable cards it picks among may hold one that has left your hand (decision #615: a take of yours not followed card by card).
        if (unplayable is { Count: > 0 } && state.Player(player)!.HandListsStale)
        {
            state.Unmodelled ??= StaleHandPick;
            return new[] { state };
        }
        // A card in your hand neither list holds (an Unplayable card drawn or made with Simpleton: its profile keeps no costs) could be the pick (decision #615).
        var holder = state.Player(player)!;
        if (hand.Count(card => card.Id != played) + (unplayable?.Count(card => card.Id != played) ?? 0) < holder.HandCount - holder.PlayingFromHand)
        {
            state.Unmodelled ??= UnlistedHandPick;
            return new[] { state };
        }
        List<SimHandCard>? split = null;
        foreach (var card in unplayable == null ? hand : hand.Concat(unplayable))
        {
            if (card.Id == played) continue;
            var chances = HandCostChances(state, player, card);
            var stars = chances == null ? null : HandStarCost(state, player, card);
            if (chances == null || stars == null)
            {
                state.Unmodelled ??= CostUnknownWhy(state, card);
                return new[] { state };
            }
            // A rolled cost (decision #533) that costs in some outcomes and not in others: whether it's among the cards the pick is from is a branch.
            if (stars <= 0 && chances.Exists(chance => chance.Cost is > 0 and < XCost) && !chances.TrueForAll(chance => chance.Cost is > 0 and < XCost))
            {
                (split ??= new List<SimHandCard>()).Add(card);
                continue;
            }
            if (chances[0].Cost is not (> 0 and < XCost) && stars <= 0) continue;
            costing.Add(card);
            if (card.CostsBeforeModifiers != false) narrowed.Add(card);
        }
        if (split != null) return SplitRolledCosting(state, player, played, split);
        // Its pick looks first among the cards that cost before any modifier (CostsBeforeModifiers: a card that costs only through a global modifier,
        // Borrowed Time's, isn't one), then among every card that costs now; its last two fallbacks pick a card that costs nothing now, whose being
        // free changes nothing a simulation reads.
        if (narrowed.Count > 0) costing = narrowed;
        if (costing.Count == 0) return new[] { state };
        var result = new List<SimState>(costing.Count);
        var weight = state.Weight / costing.Count;
        foreach (var free in costing)
        {
            var branch = costing.Count == 1 ? state : state.Clone();
            branch.Weight = weight;
            if (unplayable != null && unplayable.Contains(free))
                branch.MutablePlayer(player).UnplayableHand = unplayable.Select(card => card.Id == free.Id ? card.FreeCopy() : card).ToList();
            else branch.MutablePlayer(player).AutoHand = hand.Select(card => card.Id == free.Id ? card.FreeCopy() : card).ToList();
            result.Add(branch);
        }
        return result;
    }

    /// <summary>
    /// Mummified Hand's pick (FreeInHand) where rolled costs (decision #533) decide which cards it's among: a branch per way the <paramref name="split"/>
    /// cards could cost or not (each card's own chance, apart from the others'), each card held to the outcomes that give it (SimHandCard.WithRolledCosts),
    /// then the pick in each. More such cards than <see cref="MostRolledCostingSplit"/> (2^n branches before the pick): unknown, with the reason.
    /// </summary>
    private static IEnumerable<SimState> SplitRolledCosting(SimState state, int player, int played, List<SimHandCard> split)
    {
        if (split.Count > MostRolledCostingSplit)
        {
            state.Unmodelled ??= RolledCostingTooMany;
            return new[] { state };
        }
        var costing = new SimHandCard[split.Count];
        var notCosting = new SimHandCard[split.Count];
        var costingChance = new double[split.Count];
        for (var i = 0; i < split.Count; i++)
        {
            var card = split[i];
            var outcomes = card.RolledCosts!;
            var costs = outcomes.Where(local => LiveCost(state, player, local, card.Card!) is > 0 and < XCost).ToArray();
            costing[i] = card.WithRolledCosts(costs);
            notCosting[i] = card.WithRolledCosts(outcomes.Where(local => !costs.Contains(local)).ToArray());
            costingChance[i] = (double)costs.Length / outcomes.Length;
        }
        var result = new List<SimState>();
        var ways = 1 << split.Count;
        var weight = state.Weight;
        for (var way = 0; way < ways; way++)
        {
            var branch = way == ways - 1 ? state : state.Clone();
            var chance = 1.0;
            var holder = branch.MutablePlayer(player);
            for (var i = 0; i < split.Count; i++)
            {
                var costs = (way >> i & 1) == 1;
                chance *= costs ? costingChance[i] : 1 - costingChance[i];
                var held = costs ? costing[i] : notCosting[i];
                var id = split[i].Id;
                if (holder.AutoHand!.Exists(card => card.Id == id)) holder.AutoHand = holder.AutoHand!.Select(card => card.Id == id ? held : card).ToList();
                else holder.UnplayableHand = holder.UnplayableHand!.Select(card => card.Id == id ? held : card).ToList();
            }
            branch.Weight = weight * chance;
            result.AddRange(FreeInHand(branch, player, played));
        }
        return result;
    }

    /// <summary>The most cards whose rolled cost decides whether Mummified Hand's pick is among them that the simulation splits on (64 branches before the pick).</summary>
    private const int MostRolledCostingSplit = 6;

    internal const string RolledCostingTooMany = "more cards in your hand whose rolled cost (Snecko Oil) decides Mummified Hand's pick than the simulator splits on";

    /// <summary>
    /// SimpletonPower's pick: the playable cards in <paramref name="player"/>'s hand at the lowest live cost (GetResolved, an X cost last), the
    /// game's random pick among them; where a cost was rolled and not yet read (Snecko Oil's, decision #533), each card's exact chance of being the
    /// pick. Unknown where a cost isn't (SimState.CostsUnknown): the branch is marked, and the costs the game showed when the hand was read stand for
    /// the pick.
    /// </summary>
    private static HandPick Cheapest(SimState state, int player, List<SimHandCard> hand)
    {
        // A rolled cost not yet read (decision #533) is each of its outcomes by its chance: each card's exact chance of the pick (CheapestByChance).
        if (hand.Count == 0) return HandPick.Even(hand);
        var chances = new List<(int Cost, double Chance)>[hand.Count];
        var rolled = false;
        for (var i = 0; i < hand.Count; i++)
        {
            if (HandCostChances(state, player, hand[i]) is { } known) chances[i] = known;
            else
            {
                state.Unmodelled ??= CostUnknownWhy(state, hand[i]);
                chances[i] = new List<(int, double)> { (hand[i].Cost, 1) };
            }
            rolled |= chances[i].Count > 1;
        }
        if (!rolled)
        {
            var lowest = chances.Min(only => only[0].Cost);
            return HandPick.Even(hand.Where((_, index) => chances[index][0].Cost == lowest).ToList());
        }
        return new HandPick(CheapestByChance(hand, chances), RollsRead: true);
    }

    /// <summary>
    /// SimpletonPower's pick among cards whose live costs are each by its chance, apart from the others' (a roll per card: decision #533): each card's
    /// chance of being picked, the game's random pick among the cheapest. For card i at each cost c it could have, the chance the others all cost c or
    /// more with t of them at c, the pick then its with 1/(t + 1): worked out card by card over the others (how many at c so far), never over every
    /// outcome of every roll together. Only the cards with a chance above 0.
    /// </summary>
    internal static List<(SimHandCard Card, double Share)> CheapestByChance(List<SimHandCard> hand, List<(int Cost, double Chance)>[] chances)
    {
        var picks = new List<(SimHandCard, double)>(hand.Count);
        var tied = new double[hand.Count + 1];
        for (var i = 0; i < hand.Count; i++)
        {
            var share = 0.0;
            foreach (var (cost, chance) in chances[i])
            {
                Array.Clear(tied);
                tied[0] = 1;
                var others = 0;
                for (var j = 0; j < hand.Count; j++)
                {
                    if (j == i) continue;
                    double atCost = 0, above = 0;
                    foreach (var (otherCost, otherChance) in chances[j])
                        if (otherCost == cost) atCost += otherChance;
                        else if (otherCost > cost) above += otherChance;
                    others++;
                    for (var count = others; count >= 0; count--) tied[count] = tied[count] * above + (count > 0 ? tied[count - 1] * atCost : 0);
                }
                for (var count = 0; count <= others; count++) share += chance * tied[count] / (count + 1);
            }
            if (share > 0) picks.Add((hand[i], share));
        }
        return picks;
    }

    /// <summary>
    /// A play's change to other cards' energy cost (ChangeCostsAction, decision #435: a local modifier after their others, CardEnergyCost). What reads a
    /// hand card's cost in a simulation is the cheapest card an auto-play picks from the hand and Mummified Hand's pick (SimPlayer.AutoHand and
    /// UnplayableHand, kept while one could act): every card there the change goes to costs what the modifier leaves (LocalCostModifier.Modify on its
    /// cost before global modifiers, at least 0; an X cost or one below 0 before any modifier keeps its own, as CardEnergyCost.GetWithModifiers does);
    /// a roll's outcomes are each as likely (decision #533: SimHandCard.RolledCosts); where its new cost isn't known (a cost raised from 0, which may stand below 0 before the clamp), unknown. Your pick from your hand is a
    /// branch per card it could be (decision #437: PickInHand); your pick from a pile goes to the card your play's take puts into your hand next
    /// (SimState.PlayPickedCost: Liquid Memories' card free as it joins). A card the play makes of a class it names: where a draw later in the turn reads
    /// that class's cost from its profile (SimPlayer.MadeCards), unknown; elsewhere a made card's cost is read nowhere (one joining a hand an auto-play
    /// could pick from makes those picks unknown: AddToHand). Where nothing reads the hand's costs, nothing the simulation follows changes.
    /// </summary>
    internal static IEnumerable<SimState> ChangeCosts(SimState state, ChangeCostsAction action)
    {
        var player = action.Player ?? state.CurrentPlay?.Owner ?? Who.You;
        var holder = state.Player(player);
        if (holder == null) return new[] { state };
        UnseenCostsChanged(state, player);
        if (action.Of == CostsOf.MadeOfAClass)
        {
            if (action.Made is { } made && holder.MadeCards?.TryGetValue(made, out var profile) == true && (profile.LocalCost != null || profile.Free != null))
                state.Unmodelled ??= $"the cost of a {made} the play makes changed, which a draw later this turn reads";
            return new[] { state };
        }
        var hand = holder.AutoHand;
        var unplayable = holder.UnplayableHand;
        if (hand is not { Count: > 0 } && unplayable is not { Count: > 0 }) return new[] { state };
        if (action.Of == CostsOf.Picked)
        {
            if (action.FromPile)
            {
                state.PlayPickedCost = action;
                return new[] { state };
            }
            // A card made free that costs nothing already changes nothing: not one the pick is offered (Touch of Insanity's filter, CostsEnergyOrStars).
            return PickInHand(state, player, (branch, picked) => ChangedPick(branch, player, picked, action),
                skip: action.Change == CostChange.Free ? card => ChangedCost(card, action) is { } changed && changed.Key == card.Key : null);
        }
        string? unknown = null;
        List<SimHandCard>? Changed(List<SimHandCard>? cards)
        {
            if (cards == null || unknown != null) return cards;
            var result = new List<SimHandCard>(cards.Count);
            foreach (var card in cards)
            {
                if (action.Type is { } type && card.Card?.Type != type)
                {
                    if (card.Card == null) unknown = CostChangeUnknown;
                    result.Add(card);
                    continue;
                }
                var changed = ChangedCost(card, action);
                if (changed == null)
                {
                    unknown = CostChangeUnknown;
                    return cards;
                }
                result.Add(changed);
            }
            return result;
        }
        var newHand = Changed(hand);
        var newUnplayable = Changed(unplayable);
        if (unknown != null)
        {
            state.Unmodelled ??= unknown;
            return new[] { state };
        }
        var changedPlayer = state.MutablePlayer(player);
        changedPlayer.AutoHand = newHand;
        changedPlayer.UnplayableHand = newUnplayable;
        return new[] { state };
    }

    /// <summary>The cost change on the card picked from the hand (<paramref name="picked"/>, its id; 0: one the simulation doesn't follow, which changes nothing).</summary>
    private static IEnumerable<SimState> ChangedPick(SimState state, int player, int picked, ChangeCostsAction action)
    {
        if (picked == 0) return new[] { state };
        var holder = state.Player(player)!;
        foreach (var unplayable in new[] { false, true })
        {
            var cards = unplayable ? holder.UnplayableHand : holder.AutoHand;
            if (cards == null) continue;
            var index = cards.FindIndex(card => card.Id == picked);
            if (index < 0) continue;
            var changed = ChangedCost(cards[index], action);
            if (changed == null)
            {
                state.Unmodelled ??= CostChangeUnknown;
                return new[] { state };
            }
            var changedCards = new List<SimHandCard>(cards) { [index] = changed };
            if (unplayable) state.MutablePlayer(player).UnplayableHand = changedCards;
            else state.MutablePlayer(player).AutoHand = changedCards;
        }
        return new[] { state };
    }

    /// <summary>
    /// The card a play's pick from its player's hand takes (CardSelectCmd.FromHand: Transfigure's, Touch of Insanity's), where what follows reads it: the
    /// player's later decision (decision #167), followed as a branch per card it could be (decision #437: Choose), each card the simulation follows there
    /// (SimPlayer.AutoHand, UnplayableHand; copies alike one option) and, when the hand holds others, one of those (0: what's done to it changes nothing
    /// followed). <paramref name="skip"/>: cards the pick isn't offered, where another is. Every change the play's code makes to its pick lands on the one
    /// card (SimState.PlayPicked: Transfigure's cost and replay), and a replay of the play picks again. No card to pick: nothing.
    /// </summary>
    internal static IEnumerable<SimState> PickInHand(SimState state, int player, Func<SimState, int, IEnumerable<SimState>> apply, Func<SimHandCard, bool>? skip = null)
    {
        if (state.PlayPicked is { } already) return apply(state, already);
        var holder = state.Player(player)!;
        var playing = state.CurrentPlay?.Card.HandId ?? 0;
        var followed = new List<SimHandCard>();
        if (holder.AutoHand != null) followed.AddRange(holder.AutoHand.Where(card => card.Id != playing));
        if (holder.UnplayableHand != null) followed.AddRange(holder.UnplayableHand);
        var others = Math.Max(0, holder.HandCount - holder.PlayingFromHand) > followed.Count;
        var offered = skip == null ? followed : followed.Where(card => !skip(card)).ToList();
        if (offered.Count == 0 && !others) offered = followed;
        var options = offered.DistinctBy(card => card.Key).Select(card => card.Id).ToList();
        if (others) options.Add(0);
        if (options.Count == 0) return new[] { state };
        // Each option the hand's cards it stands for (the copies alike), so the play audit can tell which one you picked (decision #438).
        var kinds = options.Select(id => id == 0 ? null : SimChoiceOption.InHand(offered.Where(card => card.Key == offered.First(other => other.Id == id).Key)
            .Select(card => card.Id).ToList())).ToList();
        return Choose(state, kinds, (branch, option) =>
        {
            branch.PlayPicked = options[option];
            return apply(branch, options[option]);
        });
    }

    /// <summary>
    /// A hand card with a cost change on it (LocalCostModifier.Modify after its other modifiers, then at least 0; a roll's outcomes, decision #533), or
    /// null where its new cost isn't known (a card read before the rule with no cost before global modifiers, a cost raised from 0 that may stand below it before the clamp).
    /// </summary>
    private static SimHandCard? ChangedCost(SimHandCard card, ChangeCostsAction action)
    {
        if (card.Cost == XCost) return card;
        if (card.LocalCost == null) return null;
        var cost = card.LocalCost.Value;
        // Its cost below 0 before any modifier (Unplayable): GetWithModifiers gives it whatever its modifiers are, and SetToFree adds none (Canonical < 0).
        if (cost < 0) return card;
        // A roll (decision #533: Snecko Oil's SetThisTurnOrUntilPlayed(NextInt(n))): each of 0 to n - 1 as likely, rolled where it's read.
        if (action.Change == CostChange.Roll)
            return action.Amount > 0 && !action.ReduceOnly ? card.WithRolledCosts(Enumerable.Range(0, action.Amount).ToArray()) : null;
        // A change after a roll not yet read: added to, or lowered to a number only where it's higher, it works on each outcome; anything else sets it.
        if (card.RolledCosts is { } rolled && (action.Change == CostChange.Add || action.Change == CostChange.Set && action.ReduceOnly))
        {
            var changedCosts = new int[rolled.Length];
            for (var i = 0; i < rolled.Length; i++)
            {
                var changed = ChangedKnownCost(card, rolled[i], action);
                if (changed is not { LocalCost: not null }) return null;
                var changedCost = changed.LocalCost.Value;
                changedCosts[i] = changedCost;
            }
            return card.WithRolledCosts(changedCosts);
        }
        // A cost you don't know (decision #531) stays one where the change works on it (added to, or lowered to a number only where it's higher).
        if (card.CostUnknown != null && (action.Change == CostChange.Add || action.Change == CostChange.Set && action.ReduceOnly)
            && ChangedKnownCost(card, cost, action) is { } stillUnknown)
        {
            stillUnknown.CostUnknown = card.CostUnknown;
            return stillUnknown;
        }
        return ChangedKnownCost(card, cost, action);
    }

    private static SimHandCard? ChangedKnownCost(SimHandCard card, int cost, ChangeCostsAction action)
    {
        switch (action.Change)
        {
            case CostChange.Free: return card.FreeCopy();
            case CostChange.Set: return card.WithLocalCost(Math.Max(0, action.ReduceOnly ? Math.Min(cost, action.Amount) : action.Amount));
            case CostChange.Add:
                // A cost of 0 may be one below 0 before the clamp (an earlier modifier took more than it had): raised, what's left isn't known.
                if (action.Amount > 0 && cost == 0) return null;
                return card.WithLocalCost(Math.Max(0, action.ReduceOnly ? Math.Min(cost, cost + action.Amount) : cost + action.Amount));
            default: return null;
        }
    }

    internal const string CostChangeUnknown = "a cost change on cards in your hand the simulator doesn't work out, which an auto-play or a cost from your hand could meet this turn";

    /// <summary>An X cost in a hand card's Cost (SimHandCard.Cost: SimpletonPower orders X costs last).</summary>
    private const int XCost = 999999999;

    /// <summary>
    /// An auto-play's pick from a hand (AutoPlayFromHand): each card it could take with its share of the branch, and whether the pick read rolled costs
    /// (decision #533), which leaves the roll of every other card it could have taken depending on what it took.
    /// </summary>
    private readonly record struct HandPick(List<(SimHandCard Card, double Share)> Cards, bool RollsRead)
    {
        /// <summary>The game's random pick among <paramref name="cards"/>, each as likely (CombatCardSelection.NextItem).</summary>
        public static HandPick Even(List<SimHandCard> cards) => new(cards.ConvertAll(card => (card, 1.0 / cards.Count)), RollsRead: false);
    }
}
