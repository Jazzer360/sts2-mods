namespace SpireQoL.Sim;

public static partial class SimEngine
{
    // ------------------------------------------------------------------ card plays

    /// <summary>
    /// A card play (CardModel.OnPlayWrapper): per play, BeforeCardPlayed, the play started, its body (OnPlay, then the
    /// enchantment's and affliction's), the play finished, AfterCardPlayed. The turn counters follow the game's history
    /// entries (CardPlayStarted after BeforeCardPlayed; CardPlayFinished before AfterCardPlayed).
    /// </summary>
    private static void RunCardPlay(BranchSet branches, CardPlayAction cardPlayAction)
    {
        // Played from your hand: it has left it until it resolves (SimPlayer.PlayingFromHand), and no exhaust can take it from there.
        if (cardPlayAction.FromHand)
            branches.Do(branch =>
            {
                // The card this play took from the hand an end-of-turn pick takes from, as it was there (decision #606): none until it's found.
                branch.PlayedFromAutoHand = null;
                if (branch.Player(cardPlayAction.Play.Owner) == null) return;
                var player = branch.MutablePlayer(cardPlayAction.Play.Owner);
                player.PlayingFromHand++;
                if (player.ExhaustingInHand.Any(card => card.HandCard == cardPlayAction.HandCard))
                    player.ExhaustingInHand = player.ExhaustingInHand.Where(card => card.HandCard != cardPlayAction.HandCard).ToList();
                // Nor can an auto-play from the hand pick it (decision #360: The Fool's, Cho Chorus'): the game moved it to the play pile. Kept, for a
                // power that sends it back there (decision #606: Feral).
                if (player.AutoHand?.FirstOrDefault(card => card.Id == cardPlayAction.HandCard) is { } played)
                {
                    player.AutoHand = player.AutoHand.Where(card => card.Id != cardPlayAction.HandCard).ToList();
                    branch.PlayedFromAutoHand = played;
                }
                // A copy whose own hooks act wherever it is is in the play pile now (decision #549).
                CopyPlayed(player, cardPlayAction);
            });
        // Each filtered take's cards in the hand as the card play starts (decision #189): its plays follow them from here.
        var matching = NamedCounts.Empty;
        foreach (var take in Flattened(cardPlayAction.Body).OfType<TakeFromHandAction>())
            if (take.Filter != null && !matching.Has(take.Filter)) matching = matching.With(take.Filter, take.Matching);
        // And each condition's on the kind of cards in your hand (decision #190: Impatience's Attacks), followed the same way.
        foreach (var counted in HandFilters(cardPlayAction.Body))
            if (!matching.Has(counted.Filter!)) matching = matching.With(counted.Filter!, counted.Matching);
        branches.Do(branch =>
        {
            branch.TakeMatching = matching;
            // Not from the hand: it took no card from it (an outer play's isn't this one's).
            if (!cardPlayAction.FromHand) branch.PlayedFromAutoHand = null;
        });
        // Decided once, before the first play (OnPlayWrapper): where the card goes after (Feral), then how many times it plays (Echo Form).
        branches.Do(branch => DecideCardPlay(branch, cardPlayAction));
        var most = branches.States.Count == 0 ? 1 : branches.States.Max(branch => branch.PlayCountNow);
        for (var i = 0; i < most; i++)
        {
            var index = i;
            // Branches whose card play has fewer plays are over (each its own count: a branch's ledger can differ), and so are those whose fight
            // is ending (OnPlayWrapper's loop breaks once CombatManager.IsOverOrEnding: decision #301).
            bool Over(SimState branch) => branch.PlayCountNow <= index || index > 0 && FightOver(branch);
            var over = branches.States.Where(Over).ToList();
            if (over.Count > 0)
            {
                branches.States = branches.States.Where(branch => !Over(branch)).ToList();
                branches.Aside += over.Count;
            }
            try
            {
                // A play after one that upgraded the card is its upgraded copy's (CardCmd.Upgrade changes the card itself: the next OnPlay reads it):
                // the branches whose card was upgraded play that copy, the others the card as it was.
                if (cardPlayAction.Upgraded is not { } upgraded || branches.States.All(branch => branch.PlayUpgrades == 0))
                {
                    if (index > 0) branches.Do(branch => { if (branch.PlayUpgrades > 0) branch.Unmodelled ??= UpgradedUnread; });
                    PlayOnce(branches, cardPlayAction.Play, cardPlayAction.Body, index);
                }
                else if (branches.States.All(branch => branch.PlayUpgrades > 0)) PlayOnce(branches, cardPlayAction.Play with { Card = upgraded.Card }, upgraded.Body, index);
                else
                {
                    var upgradedBranches = branches.States.Where(branch => branch.PlayUpgrades > 0).ToList();
                    branches.States = branches.States.Where(branch => branch.PlayUpgrades == 0).ToList();
                    branches.Aside += upgradedBranches.Count;
                    PlayOnce(branches, cardPlayAction.Play, cardPlayAction.Body, index);
                    branches.Aside -= upgradedBranches.Count;
                    var plain = branches.States;
                    branches.States = upgradedBranches;
                    branches.Aside += plain.Count;
                    try { PlayOnce(branches, cardPlayAction.Play with { Card = upgraded.Card }, upgraded.Body, index); }
                    finally
                    {
                        branches.Aside -= plain.Count;
                        branches.States.AddRange(plain);
                    }
                }
            }
            finally
            {
                if (over.Count > 0)
                {
                    branches.Aside -= over.Count;
                    branches.States.AddRange(over);
                }
            }
        }
        // Its plays grew its numbers for its later plays (decision #609): each play adds its growth to every card of its class (Claw's AllCards.OfType<Claw>()),
        // or to itself, which a later play in this simulation of a card read before adds (GrownBy: one in your hand an end-of-turn pick plays, Feral's return).
        if (cardPlayAction.Play.Card is { Grows: not 0m } grower && SimKeys.Grown(grower) is { } grown)
            branches.Do(branch =>
            {
                if (branch.Player(cardPlayAction.Play.Owner) == null) return;
                var player = branch.MutablePlayer(cardPlayAction.Play.Owner);
                player.Fields = player.Fields.With(grown, player.Fields[grown] + (int)(grower.Grows * branch.PlayCountNow));
            });
        // Sent to the exhaust pile by a model (Corruption's Skills) or by the card that played it (Havoc's ExhaustOnNextPlay): its own exhaust sets
        // off what reacts to exhausts, then its own reaction (Drum of Battle's energy). One that exhausts itself has its exhaust in the play's After
        // actions.
        if (!cardPlayAction.Play.Card.ExhaustsSelf && branches.States.Any(branch => branch.PlayResultLocation == SimResultLocation.Exhaust))
        {
            var others = branches.States.Where(branch => branch.PlayResultLocation != SimResultLocation.Exhaust).ToList();
            branches.States = branches.States.Where(branch => branch.PlayResultLocation == SimResultLocation.Exhaust).ToList();
            branches.Aside += others.Count;
            try
            {
                Run(branches, new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = cardPlayAction.Play.Card, Indirect = cardPlayAction.ExhaustOnNextPlay });
                if (cardPlayAction.Play.Card.ExhaustEnergy > 0)
                    Run(branches, new ExhaustedEnergyAction(cardPlayAction.Play.Card, cardPlayAction.Play.Card.ExhaustEnergy, cardPlayAction.Play.Owner));
            }
            finally
            {
                branches.Aside -= others.Count;
                branches.States.AddRange(others);
            }
        }
        // One that exhausts itself, where something sends it elsewhere (Feral back to your hand): it isn't exhausted.
        var sentElsewhere = cardPlayAction.OwnExhaust is { Count: > 0 } ? branches.States.Where(branch => branch.PlayResultLocation != SimResultLocation.Exhaust).ToList() : null;
        // The card goes where the shape said (CardPlay.ResultPile): back on top of its owner's hand (Feral), keeping its slot; one from your hand on top of
        // its owner's draw pile (Rebound, Nostalgia), into their discard pile, or into their exhaust pile. One auto-played from a pile keeps its location for
        // the pile move after it (SimEngine.PlayFromPile; the frame it puts back clears it).
        // Once the fight is ending, the move does nothing (CardPileCmd.Add into a combat pile returns while CombatManager.IsEnding): the card stays in the
        // play pile (a dev review: Mourning Blow's kill left it out of your hand).
        branches.Do(branch =>
        {
            // Sent back to a hand the play filled: CardPileCmd.Add puts it in the discard pile instead, as any card a full hand has no room for.
            if (branch.PlayResultLocation == SimResultLocation.HandTop && !FightOver(branch) && branch.Player(cardPlayAction.Play.Owner) is { } sentBackTo && RoomFor(branch, sentBackTo, wanted: 1) == 0)
            {
                branch.PlayResultLocation = SimResultLocation.Default;
                GivenToHand(branch, cardPlayAction.Play.Owner, joined: 0, turnedAway: 1);
            }
            var exhaustedCopy = cardPlayAction is { FromHand: true, FromPile: false } ? PlayedCopyResolves(branch, cardPlayAction) : null;
            if (FightOver(branch)) { }
            // Back in its owner's hand (Feral): the card it was there, unless the play changed it (an upgrade, a keyword, its own numbers in a way not read:
            // Thrash's, decision #609: what a pick would play isn't read). Its growth that is read is in its owner's fields (GrownBy).
            else if (branch.PlayResultLocation == SimResultLocation.HandTop)
                AddToHand(branch, cardPlayAction.Play.Owner, count: 1,
                    returned: branch.PlayChanges.IsNone && !cardPlayAction.Play.Card.GrowthUnread ? branch.PlayedFromAutoHand : null);
            else if (cardPlayAction is { FromHand: true, FromPile: false })
                switch (branch.PlayResultLocation)
                {
                    case SimResultLocation.DrawTop: PlayedOntoDrawPile(branch, cardPlayAction); break;
                    case SimResultLocation.Default: PlayedIntoDiscardPile(branch, cardPlayAction); break;
                    case SimResultLocation.Exhaust: PlayedIntoExhaustPile(branch, cardPlayAction, exhaustedCopy); break;
                }
            // The play's context goes (decision #527), but where a card auto-played from a pile goes (its frame put back after) and the hand's changes a
            // card play around it keeps: those are a card play's own, and one played inside it (an auto-play) leaves them to it (decision #440).
            branch.EndCardPlay(cardPlayAction.FromPile);
        });
        if (cardPlayAction.OwnExhaust is not { Count: > 0 }) return;
        if (sentElsewhere!.Count > 0) branches.States = branches.States.Where(branch => !sentElsewhere.Contains(branch)).ToList();
        branches.Aside += sentElsewhere.Count;
        try { foreach (var action in cardPlayAction.OwnExhaust) Run(branches, action); }
        finally
        {
            branches.Aside -= sentElsewhere.Count;
            branches.States.AddRange(sentElsewhere);
        }
    }

    /// <summary>
    /// A card played from your hand goes on top of its owner's draw pile (OnPlayWrapper's CardPileCmd.Add at its result location: Rebound's, Nostalgia's),
    /// as its profile (CardPlayAction.PileProfile), so a draw later in the simulation draws it (Unceasing Top's, a draw a later play makes). One whose
    /// profile isn't read (a play built before the board's piles are) is there as a card of unknown kind (SimDrawCard.Unread): drawn or taken, the
    /// branch is unknown. Without a draw pile the simulator follows (SimPlayer.Draw), only the hand's count moves (CardResolved).
    /// </summary>
    private static void PlayedOntoDrawPile(SimState state, CardPlayAction cardPlayAction)
    {
        var owner = cardPlayAction.Play.Owner;
        if (!DrawsFromPile(state, owner))
        {
            IntoCountedDrawPile(state, owner, count: 1); // a teammate's piles by count (decision #730)
            return;
        }
        OnTop(state, owner,cardPlayAction.PileProfile ?? new SimDrawCard(UnreadOnTop) { Unread = UnreadOnTop });
    }

    private const string UnreadOnTop = "a card played from your hand went on top of your draw pile, and what it is there isn't read";

    /// <summary>
    /// A card played from your hand goes to its owner's discard pile (OnPlayWrapper's CardPileCmd.Add at its result location, the discard pile when nothing
    /// changed it), as its profile (CardPlayAction.PileProfile), so a shuffle later in the simulation (a draw from an empty draw pile) or a take or play from
    /// there has it. One whose profile isn't read is there as a card of unknown kind (SimDrawCard.Unread). Without a draw pile the simulator follows, nothing.
    /// </summary>
    private static void PlayedIntoDiscardPile(SimState state, CardPlayAction cardPlayAction)
    {
        var owner = cardPlayAction.Play.Owner;
        if (!DrawsFromPile(state, owner))
        {
            IntoCountedDiscardPile(state, owner, count: 1); // a teammate's piles by count (decision #730)
            return;
        }
        Discarded(state, owner,cardPlayAction.PileProfile ?? new SimDrawCard(UnreadDiscarded) { Unread = UnreadDiscarded });
    }

    private const string UnreadDiscarded = "a card played from your hand went to your discard pile, and what it is there isn't read";

    /// <summary>
    /// A card played from your hand goes to its owner's exhaust pile (CardCmd.Exhaust at its result location: one that exhausts itself, Corruption's Skills)
    /// at the end of that pile's listed cards, where they're followed one by one (SimPileAutoPlays.ExhaustCards: Eidolon's and Knife Trap's plays from
    /// there), as its exhausted profile (CardPlayAction.ExhaustProfile). One whose profile isn't read isn't listed: the pile's count (SimPlayer.ExhaustPile,
    /// counted by its exhaust) then differs from its list, and a play from there is unknown.
    /// </summary>
    private static void PlayedIntoExhaustPile(SimState state, CardPlayAction cardPlayAction, SimDrawCard? copy) =>
        IntoExhaustPile(state, cardPlayAction.Play.Owner, cardPlayAction.ExhaustProfile, cardPlayAction.PileProfile, copy);

    /// <summary>
    /// A card from its owner's hand into their exhaust pile (PlayedIntoExhaustPile; one an auto-play didn't play: HandCardIntoExhaustPile), as
    /// <paramref name="profile"/> there, <paramref name="pileProfile"/> in their other piles; a followed copy (<paramref name="copy"/>) as PlayedIntoExhaustPile says.
    /// </summary>
    private static void IntoExhaustPile(SimState state, int owner, SimDrawCard? profile, SimDrawCard? pileProfile, SimDrawCard? copy)
    {
        var player = state.Player(owner);
        if (player == null) return;
        // A followed copy (decision #746: its own profile, which it was in your hand) joins the list wherever the pile is followed for it.
        if (copy != null)
        {
            var list = player.ExhaustCards ?? SimExhaustList.Followed;
            state.MutablePlayer(owner).ExhaustCards = list.Appended(list.Whole && profile != null ? new SimExhaustedCard(profile) { Pile = copy } : ExhaustedCopy(list, copy));
            return;
        }
        var listed = player.ExhaustCards;
        if (profile == null || listed == null) return;
        state.MutablePlayer(owner).ExhaustCards = listed.Appended(new SimExhaustedCard(profile) { Pile = pileProfile });
    }

    /// <summary>
    /// Cards exhausted as the cards they are (decision #735: a pick's, a roll's or a whole hand's of your hand; Cleanse's of your draw pile; one auto-played
    /// from your draw or discard pile that exhausts) go to the end of your exhaust pile's listed cards (SimPileAutoPlays.ExhaustCards), each as its exhausted
    /// profile (SimDrawCard.Exhausted), so Eidolon's or Knife Trap's play from there later in the simulation has them. In the order they go where it's held
    /// (<paramref name="inOrder"/>: one card, a roll's in the order rolled); in an order
    /// not held (several you pick, your whole hand) only where every card an auto-play of that pile may list is alike, so any order lists the same cards.
    /// Otherwise, or where one's exhausted profile isn't read, none: the pile's list falls behind its count, and a play from there is unknown, as before.
    /// </summary>
    /// <param name="every"><paramref name="cards"/> are every card exhausted (else only the followed copies among them join: decision #746).</param>
    /// <param name="copiesIn">The followed copies among them joined already (HandCopiesGo: a whole hand), the others go with them.</param>
    /// <param name="exhaustOnNextPlay">They go there still carrying Havoc's ExhaustOnNextPlay (decision #825: exhausted unplayed by its auto-play).</param>
    internal static void ExhaustedIntoPile(SimState state, int owner, IReadOnlyList<SimDrawCard> cards, bool inOrder, bool every = true, bool copiesIn = false,
        bool exhaustOnNextPlay = false)
    {
        if (cards.Count == 0) return;
        var player = state.Player(owner);
        if (player == null) return;
        var list = player.ExhaustCards;
        if (list == null && !AnyFollowed(cards)) return;
        // Every card as what it is there, where the list is every card of the pile and each one's exhausted profile is read; in an order not held, only where
        // the ones an auto-play of that pile may list are alike, so any order lists the same cards (decision #735).
        var all = every && list is { Whole: true };
        string? listedKey = null;
        foreach (var card in cards)
        {
            if (!all) break;
            if (card.Exhausted is not { } exhausted) all = false;
            else if (inOrder || !card.ListedOnceExhausted) continue;
            else if (listedKey == null) listedKey = exhausted.Key;
            else if (listedKey != exhausted.Key) all = false;
        }
        // The followed copies among them join it in any case (decision #746), as what they are there: the list behind its count where the rest don't.
        var appended = list ?? SimExhaustList.Followed;
        var after = copiesIn && AnyFollowed(cards);
        var changed = false;
        foreach (var card in cards)
        {
            var copy = FollowsCopies(card.Listens);
            if (copy ? copiesIn : !all) continue;
            var joins = copy ? ExhaustedCopy(appended, card) : new SimExhaustedCard(card.Exhausted!) { Pile = card.ListedOnceExhausted ? card : null };
            appended = appended.Appended(joins with { AfterUnordered = !inOrder && after, ExhaustOnNextPlay = exhaustOnNextPlay });
            after = true;
            changed = true;
        }
        if (changed) state.MutablePlayer(owner).ExhaustCards = appended;
    }

    /// <summary>
    /// One play of a card play (CardModel.OnPlayWrapper's loop body): BeforeCardPlayed, the play started, its body (OnPlay), its enchantment's
    /// OnPlay, the play finished, AfterCardPlayed, its enchantment's AfterCardPlayed, AfterCardPlayedLate; <paramref name="play"/>'s card as the plays before
    /// left it.
    /// </summary>
    private static void PlayOnce(BranchSet branches, SimCardPlay play, IReadOnlyList<SimAction> body, int index)
    {
        // The card play's serial: its first play's, kept by its later ones (a card play inside it has its own, and the frame gives this one back).
        var keepsJoined = KeepsHandChanges(body);
        branches.Do(branch => { branch.CurrentPlay = play with { Card = WithKeywords(play.Card, branch.PlayChanges.Keywords), PlayIndex = index, PlayCount = branch.PlayCountNow,
            Serial = index > 0 && branch.CurrentPlay is { Serial: > 0 } earlier ? earlier.Serial : ++branch.CardPlaysStarted }; branch.PlayLogged = NamedCounts.Empty; branch.PlayEvents = CardEventCounts.None; branch.PlayTaken = 0; branch.AttackKilled = false; branch.PlayTests = NamedCounts.Empty;
            branch.PlayPicked = null; branch.PlayPickedCost = null;
            // How the hand changes during the card play is kept for a pick from it onto the draw pile's top (decision #439): from its first play to its end,
            // so a replay's pick finds what the earlier plays put back gone, and a card play inside another keeps adding to the outer one's (decision #440).
            if (keepsJoined && branch.PlayHandChanges == null) (branch.PlayHandChanges, branch.PlayHandChangesBy) = (Array.Empty<SimDrawGroup>(), branch.CurrentPlay.Serial); });
        HookStep(branches, nameof(SimModel.BeforeCardPlayed), (model, owner, branch) => model.BeforeCardPlayed(branch, owner, branch.CurrentPlay!));
        branches.Do(branch => Count(branch, branch.CurrentPlay!, PlayStage.Started));
        if (play.Card.CostsX || play.Card.StarCostX) branches.Do(XPassesActed);
        foreach (var action in body) Run(branches, action);
        // Its enchantment's OnPlay, after the card's own (CardModel.OnPlayWrapper), read from its code (decision #217), whether or not the card's own
        // ended the fight (the wrapper asks IsOverOrEnding only before each play): each of its commands stops there as the game's does (decisions
        // #301, #469: Corrupted's CreatureCmd.Damage of its owner still lands).
        RunEnchantment(branches, play.Card, HookName.OnPlay);
        // Then its affliction's (CardModel.OnPlayWrapper: Affliction.OnPlay after the enchantment's): none has one to run (decision #225); one whose
        // code a game update made unreadable makes the play unknown.
        if (play.Card.Affliction is not (SimAffliction.None or SimAffliction.Other) && SimModels.UnreadReason(play.Card.Affliction.ToString()) is { } afflictionUnread)
            branches.Do(branch => branch.Unmodelled ??= afflictionUnread);
        branches.Do(branch => Count(branch, branch.CurrentPlay!, PlayStage.Finished));
        HookStep(branches, nameof(SimModel.AfterCardPlayed), (model, owner, branch) => model.AfterCardPlayed(branch, owner, branch.CurrentPlay!));
        // Its enchantment hears its own card's play (Swift and Sown turn themselves off): it's a listener among its card's pile's cards, after
        // its owner's powers and relics, and no other listener reads its state, so it runs once the play's listeners have.
        RunEnchantment(branches, play.Card, HookName.AfterCardPlayed);
        // Then Hook.AfterCardPlayed's second pass, every listener's AfterCardPlayedLate (decision #549: Make It So and Right Hand Hand back to their owner's hand).
        HookStep(branches, nameof(SimModel.AfterCardPlayedLate), (model, owner, branch) => model.AfterCardPlayedLate(branch, owner, branch.CurrentPlay!));
    }

    private const string UpgradedUnread = "the card was upgraded during its play and its upgraded copy wasn't read: its later plays aren't known";

    /// <summary>
    /// The X passes of a play of an X-cost card (decision #489): its OnPlay resolves its X (CardModel.ResolveEnergyXValue: Hook.ModifyXValue on the energy
    /// it captured; ResolveStarXValue: on the stars it spent), each listener in turn on what the ones before it left. The X the play's program uses is the
    /// game's own, read live (ProgramEvaluator.XValue); a listener whose pass changes it acts on that play (logged as its firing: Chemical X's tab), on
    /// each play of a replay, as each one's OnPlay resolves it again.
    /// </summary>
    private static void XPassesActed(SimState state)
    {
        var play = state.CurrentPlay;
        if (play == null) return;
        var xValue = play.Card.CostsX ? play.Card.Energy : play.Card.Stars;
        foreach (var (model, owner) in Listeners(state))
        {
            if (!model.Overrides(nameof(SimModel.ModifyXValue))) continue;
            var before = xValue;
            xValue = model.ModifyXValue(state, owner, play, xValue);
            if (xValue != before) state.LogFired(model.Name, amount: 0, owner);
        }
    }

    /// <summary>
    /// CardCmd.Upgrade of the card in play (cardPlay.Card): a card that can still be upgraded is (UpgradeInternal), so its later plays in this card
    /// play are its upgraded copy's (CardPlayAction.Upgraded); one that can't is left as it is (the command's !IsUpgradable). A card upgraded a
    /// second time in one card play (a card with more than one upgrade) makes its later plays unknown: only one upgraded copy is read. The card
    /// itself changes (UpgradeInternal on it), so the listeners after this one in the same play see it upgraded.
    /// </summary>
    internal static void UpgradeCardInPlay(SimState state)
    {
        var play = state.CurrentPlay;
        if (play is not { Card.Upgradable: true }) return;
        state.PlayChanges = state.PlayChanges with { Upgrades = state.PlayChanges.Upgrades + 1 };
        if (state.PlayChanges.Upgrades > 1) state.Unmodelled ??= "the card was upgraded twice during its play: its later plays aren't known";
        else if (state.PlayChanges.Upgraded is { } upgraded) state.CurrentPlay = play with { Card = WithKeywords(upgraded.Card, state.PlayChanges.Keywords) };
    }

    /// <summary>
    /// CardCmd.ApplyKeyword of the card in play (cardPlay.Card: Master Planner's Sly): it has it from now on, for the listeners after this one and
    /// its later plays in this card play (card.AddKeyword). Of the keywords, the simulator's card carries Ethereal (SimCard.Ethereal, a hook's
    /// fact); nothing in a play reads the others, so nothing is kept for them (Sly acts as the card is discarded; Exhaust doesn't send it to the
    /// exhaust pile: its result pile was decided before its first play, CardModel.GetResultLocationForCardPlay).
    /// </summary>
    internal static void KeywordCardInPlay(SimState state, string keyword)
    {
        var play = state.CurrentPlay;
        if (keyword != EtherealKeyword || play == null || state.PlayChanges.Keywords.Has(keyword)) return;
        state.PlayChanges = state.PlayChanges with { Keywords = state.PlayChanges.Keywords.With(keyword, amount: 1) };
        state.CurrentPlay = play with { Card = WithKeywords(play.Card, state.PlayChanges.Keywords) };
    }

    /// <summary>The card with the keywords a play added that the simulator's card carries (Ethereal).</summary>
    private static SimCard WithKeywords(SimCard card, NamedCounts keywords) =>
        keywords.Has(EtherealKeyword) && !card.Ethereal ? card with { Ethereal = true } : card;

    private const string EtherealKeyword = "Ethereal";

    /// <summary>
    /// One of a card's enchantment's programs on each branch (decision #217: SimModels.Enchantment, read from its class's code). An enchantment whose
    /// code read whole at the reviewed builds and doesn't now makes the play unknown (decision #92); one with nothing to run, or whose code the
    /// reader never read, does nothing here (its card's damage and block math is the game's own, called live by the adapter).
    /// </summary>
    private static void RunEnchantment(BranchSet branches, SimCard card, HookName hook)
    {
        var enchantment = card.Enchantment;
        if (enchantment == null) return;
        if (SimModels.Enchantment(enchantment.Name) is { } read)
        {
            if (read.Runs(hook)) branches.Each(branch => read.RunEnchantment(hook, branch, branch.CurrentPlay!));
            return;
        }
        if (SimModels.UnreadReason(enchantment.Name) is { } why) branches.Do(branch => branch.Unmodelled ??= why);
    }

    /// <summary>
    /// A card play's shape, before its first play (CardModel.OnPlayWrapper): Hook.ModifyCardPlayResultLocation over every listener in
    /// order, then AfterModifyingCardPlayResultLocation for each that changed it; then its play count: the action's own, or (CountByModels)
    /// that through Hook.ModifyCardPlayCount, then AfterModifyingCardPlayCount for each that changed it.
    /// </summary>
    private static void DecideCardPlay(SimState state, CardPlayAction cardPlayAction)
    {
        var play = cardPlayAction.Play with { PlayIndex = 0 };
        // Its own result pile first (CardModel.GetResultLocationForCardPlay): nowhere for a Power or a copy, the exhaust pile for one that
        // exhausts itself or whose ExhaustOnNextPlay was set (Havoc's), else the discard pile.
        var location = play.Card.Type == SimCardType.Power || play.Card.Dupe ? SimResultLocation.Nowhere
            : play.Card.ExhaustsSelf || cardPlayAction.ExhaustOnNextPlay ? SimResultLocation.Exhaust : SimResultLocation.Default;
        // A card whose own code changes it (decision #412: Mourning Blow and Particle Wall back to your hand, Shining Strike onto your draw pile).
        if (cardPlayAction.OwnResult is { } own)
        {
            if (own.TryGetValue(location, out var its)) location = its;
            else state.Unmodelled ??= cardPlayAction.OwnResultUnknown ?? "where the card's own code sends it once played isn't read";
        }
        List<(SimModel Model, int Owner)>? moved = null;
        foreach (var (model, owner) in Listeners(state))
        {
            var before = location;
            location = model.ModifyCardPlayResultLocation(state, owner, play, location);
            if (location != before) (moved ??= new()).Add((model, owner));
        }
        if (moved != null) foreach (var (model, owner) in moved) model.AfterModifyingCardPlayResultLocation(state, owner, play, location);
        state.PlayResultLocation = location;
        var count = Math.Max(1, play.PlayCount);
        if (cardPlayAction.CountByModels)
        {
            List<(SimModel Model, int Owner, int Before)>? counted = null;
            foreach (var (model, owner) in Listeners(state))
            {
                var before = count;
                count = model.ModifyCardPlayCount(state, owner, play, count);
                if (count != before) (counted ??= new()).Add((model, owner, before));
            }
            if (counted != null) foreach (var (model, owner, before) in counted) model.AfterModifyingCardPlayCount(state, owner, play, before);
        }
        state.PlayCountNow = Math.Max(1, count);
        state.PlayChanges = SimState.CardChanges.None with { Upgraded = cardPlayAction.Upgraded };
    }

    /// <summary>
    /// A count the action reads on the state as it runs (decision #189): the number it gives, the cards the play's last take took, or the
    /// room in the play owner's hand now (<paramref name="handOf"/>'s, where the cards are for another player).
    /// </summary>
    internal static int CountOf(SimState state, SimCount from, int given, int? handOf = null)
    {
        switch (from)
        {
            case SimCount.CardsTaken: return state.PlayTaken;
            case SimCount.HandRoom:
                var owner = handOf ?? state.CurrentPlay?.Owner ?? Who.You;
                return state.Player(owner) is { } player ? Math.Min(given, RoomFor(state, player, given)) : given;
            default: return given;
        }
    }

    /// <summary>The most any branch counts (CountOf): how many rounds an action with a count per branch runs, each branch its own.</summary>
    private static int MostOf(BranchSet branches, SimCount from, int given) =>
        from == SimCount.Given ? given : branches.States.Count == 0 ? 0 : branches.States.Max(branch => CountOf(branch, from, given));

    /// <summary>
    /// Cards a play takes from its owner's hand (TakeFromHandAction, decision #189), on the state as it runs: every card of its collection
    /// there now, or a pick's or a roll's most of the ones it can take. They leave (the whole hand: what was followed in it goes with it),
    /// then each sets off its event and the take's per-card actions, one card after another; how many is the play's CardsTaken.
    /// </summary>
    private static void RunTakeFromHand(BranchSet branches, TakeFromHandAction take)
    {
        var acting = take.ActingWhenExhausted;
        if (acting == null)
        {
            branches.Each(branch => TakeFromHand(branch, take));
            return;
        }
        var rest = take with { ActingWhenExhausted = null };
        branches.Each(branch => TakeAfterActing(branch, rest, acting));
    }

    private static IEnumerable<SimState> TakeFromHand(SimState state, TakeFromHandAction take)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        var player = state.Player(owner);
        if (player == null) return new[] { state };
        if (take.AnyNumber) return TakeAnyNumber(state, owner, take);
        int count;
        CardEvent? cardEvent = take.Event;
        if (take.FromDrawPile)
        {
            // A pick from the draw pile (Cleanse): as many as it holds (with no pile read, the adapter's count, less what's been taken).
            var inPile = player.Draw?.Count ?? Math.Max(0, take.Matching - state.TakeMatching[TakenKey(take)]);
            if (ChosenCount(state, take, inPile)) return new[] { state };
            count = Math.Min(take.Most, inPile);
            if (player.Draw == null) state.TakeMatching = state.TakeMatching.Add(TakenKey(take), count);
            state.PlayTaken = count;
            return ExhaustChosenFromDrawPile(state, owner, take, cardEvent, left: count, count, Array.Empty<SimDrawCard>());
        }
        if (take.FromEveryPile) return TakeFromEveryPile(state, owner, take);
        var inHand = Math.Max(0, player.HandCount - player.PlayingFromHand);
        var known = take.Filter == null || state.TakeMatching.DataOf(take.Filter) == 0;
        var matching = take.Filter == null ? inHand : Math.Min(inHand, state.TakeMatching[take.Filter]);
        if (take.Filter != null && !known && take.EventIfNot == null)
        {
            // Cards joined the hand whose kind wasn't read: how many it takes isn't known.
            state.Unmodelled ??= "it takes cards of a kind from your hand, and cards joined it whose kind wasn't read";
            return new[] { state };
        }
        var pool = take.EventIfNot != null ? inHand : matching;
        if (ChosenCount(state, take, pool)) return new[] { state };
        TakeReadsHandSize(state, player, pool, take.Most, every: take.Way == HandTakeWay.Each);
        count = take.Way == HandTakeWay.Each ? pool : Math.Min(take.Most, pool);
        // A filtered take over your hand's cards by profile (decision #448): the filter's test of each card is its profile's, so every card it lets through
        // (or, for a pick its test sends either way, every card of your hand) is followed as the card it is.
        var filtered = take.PickedFrom is { } filteredFrom && take.Filter != null && known && take.Leaves && count >= 1
            && (take.Way == HandTakeWay.Each ? cardEvent is null or CardEvent.Discarded or CardEvent.Exhausted
                : take.Way is HandTakeWay.Pick or HandTakeWay.Random && cardEvent is CardEvent.Discarded or CardEvent.Exhausted)
            ? FilteredHand(state, owner, take, WithChanges(filteredFrom, state.PlayHandChanges), inHand, matching) : null;
        // Random cards of the hand by profile (decision #445), of the cards a filter lets through (decision #450: Thrash's Attacks): where the hand isn't held,
        // as before (what acts when exhausted at random among the cards it can take, then the cards taken as cards, not known).
        var rollable = take.Way == HandTakeWay.Random && take.PickedFrom != null && take.EventIfNot == null && take.Leaves && count >= 1
            && cardEvent is CardEvent.Discarded or CardEvent.Exhausted;
        var rolled = rollable && take.Filter == null ? WithChanges(take.PickedFrom!, state.PlayHandChanges) : null;
        // The play's read of the hand no longer holds it (a card made or drawn into it outside this card play): the cards an end-of-turn pick takes from,
        // where they're every card in it (decision #616). An exhaust only: a card discarded joins your discard pile as its profile, which these don't make whole.
        if (rolled != null && cardEvent == CardEvent.Exhausted && !HandHeld(state, owner, rolled, Math.Max(0, player.HandCount - player.PlayingFromHand))
            && ListedHand(state, owner, Math.Max(0, player.HandCount - player.PlayingFromHand)) is { } listed)
            rolled = listed;
        if (rollable && (rolled != null ? !HandHeld(state, owner, rolled, Math.Max(0, player.HandCount - player.PlayingFromHand)) : filtered == null))
        {
            var unrolled = take with { PickedFrom = null };
            var unfollowed = take.UnfollowedExhaust ?? (take.Filter == null ? RandomExhaust : null);
            return cardEvent == CardEvent.Exhausted && unfollowed != null
                ? TakeAfterActing(state, unrolled, unfollowed)
                : TakeFromHand(state, unrolled);
        }
        if (take.EventIfNot != null)
        {
            // A pick its test sends one way or the other: the event is certain only when every card it could take goes the same way. Where its cards are
            // followed, each way of picking sends its own card its own way (PickFromHand).
            if (filtered == null)
            {
                cardEvent = !known ? null : matching >= inHand ? take.Event : matching == 0 ? take.EventIfNot : null;
                if (take.Filter != null && count > 0)
                    state.TakeMatching = cardEvent == take.Event ? state.TakeMatching.Add(take.Filter, -count)
                        : cardEvent == take.EventIfNot ? state.TakeMatching : state.TakeMatching.With(take.Filter, matching, data: 1);
            }
        }
        else if (take.Filter != null && count > 0) state.TakeMatching = state.TakeMatching.Add(take.Filter, -count);
        // The cards it takes that act in your hand as the turn ends (TakeFromHandAction.TurnEndTaken, read as the play starts): they don't once taken,
        // transformed where they are too (Compact's Wither, made Fuel). Each entry once, matched by class and amount; a later play finds them gone. Cards
        // followed as they are leave what the hand follows of them themselves (LeaveHandAs).
        if (take.TurnEndTaken is { Count: > 0 } turnEndTaken && count > 0 && filtered == null)
        {
            var taker = state.MutablePlayer(owner);
            foreach (var gone in turnEndTaken)
                if (taker.TurnEndCards.FindIndex(card => card.Card == gone.Card && card.Amount == gone.Amount) is var at and >= 0)
                    taker.TurnEndCards = taker.TurnEndCards.Where((_, index) => index != at).ToList();
        }
        // The cards in your hand it could pick, before they leave: which go on top of your draw pile (TakeFromHandAction.OntoDrawTop).
        var candidates = Math.Max(0, player.HandCount - player.PlayingFromHand);
        // Cards picked onto your draw pile's top, each in turn, where which one changes what's followed: a branch per card it could be (decision #437), the
        // cards the play drew among them (decision #439).
        var onTopHand = take.OntoDrawTop is { } onTop && count >= 1 && take.Leaves && take.Way == HandTakeWay.Pick ? WithChanges(onTop, state.PlayHandChanges) : null;
        var onTopOptions = onTopHand != null ? OntoTopOptions(state, owner, onTopHand, candidates) : null;
        // Cards picked to discard or exhaust, where the hand's cards are read: each way of picking (decision #441).
        var pickedHand = take.PickedFrom is { } handCards && onTopHand == null && count >= 1 && take.Leaves && take.Way == HandTakeWay.Pick && take.Filter == null
            && take.EventIfNot == null && cardEvent is CardEvent.Discarded or CardEvent.Exhausted ? WithChanges(handCards, state.PlayHandChanges) : null;
        var pickedOptions = pickedHand != null ? OntoTopOptions(state, owner, pickedHand, candidates) : null;
        if (take.Leaves && count > 0)
        {
            var wholeHand = take.Way == HandTakeWay.Each && take.Filter == null;
            RunLeaveHand(state, new LeaveHandAction(count) { Whole = wholeHand }, picked: onTopOptions != null || pickedOptions != null || rolled != null || filtered != null,
                wholeTo: cardEvent == CardEvent.Exhausted && take.EventIfNot == null ? SimCopyPile.Exhaust : SimCopyPile.Unknown);
            // A take of some cards of the hand: the other filtered takes' cards may be among them (only a take of one kind follows its own).
            if (!wholeHand && take.Filter == null && state.Player(owner) is { } after)
                foreach (var entry in state.TakeMatching.Items)
                {
                    var most = Math.Min(entry.Amount, Math.Max(0, after.HandCount - after.PlayingFromHand));
                    // A condition's count (decision #190) is exact or not known: the cards taken may or may not have been the ones it counts.
                    var exact = !IsConditionFilter(entry.Name) || most == Math.Max(0, entry.Amount - count);
                    state.TakeMatching = state.TakeMatching.With(entry.Name, most, exact ? entry.Data : 1);
                }
            if (wholeHand) state.TakeMatching = ZeroedMatching(state.TakeMatching);
        }
        // Cards transformed where they are (Compact's): the hand's lists (AutoHand, UnplayableHand) don't follow what they become, so a pick among them
        // isn't known (decision #615).
        if (!take.Leaves && count > 0 && ListedCount(player) > 0) state.AutoPlaysUnknown = true;
        if (!take.Leaves && count > 0) UnseenChanged(state, owner);
        state.PlayTaken = count;
        // Cards discarded from the hand go to the discard pile (decision #442); a pick's ways put their own cards there (PickedGo).
        // Every card of the hand taken, where they're read (decision #445): each card's event tells its card.
        var wholeHandCards = take.Way == HandTakeWay.Each && take.Leaves && count > 0 ? WholeHandTaken(state, take, count) : Array.Empty<SimDrawCard>();
        // The Sly cards a discard of your whole hand takes (decision #579): each is put into your discard pile by its own play, after the draws.
        var slyCards = take.SlyInHand && cardEvent == CardEvent.Discarded && take.Way == HandTakeWay.Each && take.Filter == null && take.Leaves && count > 0
            ? SlyDiscarded(state, wholeHandCards, count) : null;
        if (cardEvent == CardEvent.Discarded && take.Leaves && count > 0 && pickedOptions == null && rolled == null && filtered == null)
        {
            IntoDiscardPile(state, owner, slyCards is { Count: > 0 } ? wholeHandCards.Where(card => !card.Sly).ToList() : wholeHandCards, count - (slyCards?.Count ?? 0));
            HandCopiesDiscarded(state, owner, wholeHandCards);
        }
        if (slyCards != null)
            return SlyDiscardsPlay(TakenEvents(new[] { state }, take, cardEvent, count, wholeHandCards.Count > 0 ? wholeHandCards : null), owner, take, slyCards);
        if (filtered is var (filteredCards, filteredCount))
            return take.Way switch
            {
                HandTakeWay.Each => EachFilteredGoes(state, owner, take, cardEvent, filteredCards, count),
                HandTakeWay.Random => RollFromHand(state, owner, take, cardEvent!.Value, filteredCards, filteredCount, count, count, Array.Empty<SimDrawCard>()),
                _ => PickFromHand(state, owner, take, cardEvent!.Value, filteredCards, filteredCount, count, count, Array.Empty<SimDrawCard>()),
            };
        if (onTopOptions != null) return TakenEvents(PickOntoTop(state, owner, onTopHand!, candidates, count), take, cardEvent, count);
        if (pickedOptions != null) return PickFromHand(state, owner, take, cardEvent!.Value, pickedHand!, candidates, count, count, Array.Empty<SimDrawCard>());
        if (rolled != null) return RollFromHand(state, owner, take, cardEvent!.Value, rolled, candidates, count, count, Array.Empty<SimDrawCard>());
        if (take.OntoDrawTop is { } handProfiles && count > 0) PutOntoDrawTop(state, owner, onTopHand ?? handProfiles, candidates, count);
        // Your whole hand exhausted, where its cards are read (Fiend Fire): each joins your exhaust pile's listed cards as it is there (decision #735).
        if (cardEvent == CardEvent.Exhausted && count > 0 && wholeHandCards.Count == count) ExhaustedIntoPile(state, owner, wholeHandCards, inOrder: count == 1, copiesIn: take.EventIfNot == null);
        return TakenEvents(new[] { state }, take, cardEvent, count, wholeHandCards.Count > 0 ? wholeHandCards : null);
    }

    /// <summary>
    /// Every pile's cards a take's filter lets through (Flak Cannon's statuses in your hand, draw and discard piles: decision #889), its hand's share gone
    /// already by the take before it (what it took: PlayTaken). The game lists them first, your hand's, then your draw pile's from the top, then your discard
    /// pile's (PlayerCombatState.AllCards), then takes one after another, each leaving the pile it's in then: a status a draw between them brings into your
    /// hand (Joss Paper's) is still in the list, and the next of your draw pile's, since those above it are gone. How many is the list's, whatever is drawn
    /// or made meanwhile. Your piles say which cards they are as each play of the card finds them, so a replay takes what's been made since (Personal Hive's
    /// Dazed); where the piles aren't followed, only how many (what the play started with and made).
    /// </summary>
    private static IEnumerable<SimState> TakeFromEveryPile(SimState state, int owner, TakeFromHandAction take)
    {
        var filter = take.Filter!;
        var kind = filter[SimDrawCard.EveryPile.Length..];
        var counted = state.TakeMatching[filter];
        var countKnown = state.TakeMatching.DataOf(filter) == 0;
        var fromHand = state.PlayTaken;
        state.TakeMatching = state.TakeMatching.With(filter, amount: 0, data: 0);
        var pile = state.Player(owner)!.Draw;
        if (pile == null)
        {
            if (!countKnown) state.Unmodelled ??= "it takes cards of a kind from every pile, and cards were made whose kind wasn't read";
            state.PlayTaken = counted;
            return TakenEvents(new[] { state }, take, take.Event, counted);
        }
        var top = 0;
        var unread = false;
        foreach (var card in pile.Top)
        {
            if (card.TakenByFilter(kind) == true) top++;
            unread |= card.Unread != null || card.TakenByFilter(kind) == null;
        }
        foreach (var group in pile.Rest) unread |= group.Card.Unread != null || group.Card.TakenByFilter(kind) == null;
        foreach (var group in pile.Discard) unread |= group.Card.Unread != null || group.Card.TakenByFilter(kind) == null;
        var fromDraw = top + CountTaken(pile.Rest, kind);
        var count = fromHand + fromDraw + CountTaken(pile.Discard, kind);
        // The card play's first take finds the cards the board counted as it started, unless some were made since.
        if (unread || count < counted)
        {
            state.Unmodelled ??= "it takes cards of a kind from every pile, and which cards of your piles they are isn't read";
            state.PlayTaken = counted;
            return TakenEvents(new[] { state }, take, take.Event, counted);
        }
        state.PlayTaken = count;
        if (count == 0) return new[] { state };
        var joinedBefore = state.PlayHandChanges?.Count ?? 0;
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++)
        {
            var at = i;
            states = Then(states, branch =>
            {
                if (at >= fromHand) NextOfEveryPileGoes(branch, owner, kind, left: count - at, ofDraw: at < fromHand + fromDraw, joinedBefore);
                return TakenEvents(new[] { branch }, take, take.Event, count: 1);
            });
        }
        return Then(states, branch =>
        {
            RestWithoutGone(branch, owner);
            return new[] { branch };
        });
    }

    private static int CountTaken(IReadOnlyList<SimDrawGroup> groups, string filter)
    {
        var count = 0;
        foreach (var group in groups) if (group.Card.TakenByFilter(filter) == true) count += group.Count;
        return count;
    }

    /// <summary>
    /// The next card of a take of every pile's leaves the pile it's in (TakeFromEveryPile): one drawn since it was listed your hand
    /// (<paramref name="joinedBefore"/>: how many changes of the hand came before the take); your draw pile's its known top, else the first of its kind in the
    /// unordered rest; your discard pile's the discard pile, or, once shuffled into the draw pile, any of its kind there. <paramref name="left"/>: how many
    /// of the list are left, this one among them.
    /// </summary>
    private static void NextOfEveryPileGoes(SimState state, int owner, string kind, int left, bool ofDraw, int joinedBefore)
    {
        var pile = state.Player(owner)!.Draw!;
        var joinedHand = state.TakeMatching[kind];
        if (joinedHand > 0)
        {
            var joined = WithChanges(Array.Empty<SimDrawGroup>(), state.PlayHandChanges?.Skip(joinedBefore).ToList());
            var drawn = joined.FirstOrDefault(group => group.Card.TakenByFilter(kind) == true)?.Card;
            // One made since the take listed its cards isn't in the list, and which of them this is isn't kept.
            var inPiles = pile.Top.Count(card => card.TakenByFilter(kind) == true) + CountTaken(pile.Rest, kind) - (pile.Gone?.Count ?? 0) + CountTaken(pile.Discard, kind);
            if (drawn == null || joinedHand + inPiles > left)
            {
                state.Unmodelled ??= "it takes cards of a kind from every pile, and one joined your hand meanwhile that isn't known to be among them";
                return;
            }
            state.TakeMatching = state.TakeMatching.Add(kind, -1);
            state.MutablePlayer(owner).HandCount--;
            LeaveHandAs(state, owner, drawn, SimCopyPile.Exhaust);
            PutBack(state, drawn);
            return;
        }
        var discarded = ofDraw ? -1 : pile.Discard.FindIndex(group => group.Card.TakenByFilter(kind) == true);
        var top = discarded >= 0 ? -1 : pile.Top.FindIndex(card => card.TakenByFilter(kind) == true);
        var gone = pile.Gone ?? new SimGoneFromRest(kind, First: 0, Anywhere: 0);
        state.MutablePlayer(owner).Draw = discarded >= 0 ? pile.WithoutOneDiscarded(discarded)
            : top >= 0 ? pile.WithoutTopAt(top)
            : pile.WithGone(ofDraw ? gone with { First = gone.First + 1 } : gone with { Anywhere = gone.Anywhere + 1 });
    }

    /// <summary>
    /// A take of every pile's cards is over: the cards of the draw pile's rest it took (SimDrawPile.Gone) are every one of their kind there, unless some were
    /// made meanwhile (Biiig Hug's Soot as a draw between them shuffled): of one profile, the rest of them stay; of several, which stayed isn't kept.
    /// </summary>
    private static void RestWithoutGone(SimState state, int owner)
    {
        var pile = state.Player(owner)?.Draw;
        var gone = pile?.Gone;
        if (pile == null || gone == null) return;
        var left = CountTaken(pile.Rest, gone.Filter) - gone.Count;
        var rest = new List<SimDrawGroup>(pile.Rest.Count);
        var profiles = 0;
        foreach (var group in pile.Rest)
        {
            if (group.Card.TakenByFilter(gone.Filter) != true) rest.Add(group);
            else if (left > 0 && profiles++ == 0) rest.Add(group with { Count = left });
        }
        if (profiles > 1) state.Unmodelled ??= "it takes cards of a kind from every pile, and which of those left in your draw pile were made meanwhile isn't kept";
        state.MutablePlayer(owner).Draw = pile.WithRest(rest);
    }

    /// <summary>What acts when exhausted among the cards of the hand, one at random (a random exhaust whose hand isn't held: as before decision #445).</summary>
    private static readonly ExhaustFromHandAction RandomExhaust = new(ExhaustPick.Random);

    /// <summary>
    /// The hand's cards by profile (<paramref name="groups"/>) are the cards in it now (<paramref name="inHand"/>), each followed as the card it is: the draw
    /// pile followed, the counts the same, no Unplayable card the hand's lists don't hold (SimPlayer.UnplayableHand).
    /// </summary>
    private static bool HandHeld(SimState state, int owner, IReadOnlyList<SimDrawGroup> groups, int inHand) =>
        groups.Count > 0 && DrawsFromPile(state, owner) && inHand == groups.Sum(group => group.Count) && state.Player(owner)!.UnplayableHand is not { Count: > 0 };

    /// <summary>
    /// The hand by profile from the cards an end-of-turn pick takes from (decision #616), where the play's read of the hand (TakeFromHandAction.PickedFrom
    /// with its changes) no longer holds it: a card made or drawn into it earlier in the simulation, outside this card play. Each card of SimPlayer.AutoHand
    /// as a profile of its own (its type and Ethereal, its act when exhausted by its id in your hand, the card itself for the lists: SimDrawCard.Auto), the
    /// copies alike one group. Null unless those cards are every card in <paramref name="owner"/>'s hand (<paramref name="inHand"/> of them, no Unplayable
    /// card listed, none it may have lost: SimPlayer.HandListsStale, no pick left unknown) and nothing else the hand follows card by card needs a card they
    /// can't name (a card acting as the turn ends, one Ethereal only through a keyword pass, a copy whose own hooks act there).
    /// </summary>
    private static IReadOnlyList<SimDrawGroup>? ListedHand(SimState state, int owner, int inHand)
    {
        var player = state.Player(owner);
        var hand = player?.AutoHand;
        if (state.AutoPlaysUnknown || player is not { HandListsStale: false } || hand == null || hand.Count != inHand || inHand == 0) return null;
        if (player.UnplayableHand is { Count: > 0 } || player.TurnEndCards.Count > 0 || player.KeywordFading.Count > 0 || player.Copies?.Any(copy => copy.Pile == SimCopyPile.Hand) == true) return null;
        if (player.ExhaustingInHand.Any(exhausting => hand.TrueForAll(card => card.Id != exhausting.HandCard))) return null;
        if (hand.Count(card => card.Card?.Ethereal == true) != player.Fading) return null;
        var groups = new List<SimDrawGroup>();
        foreach (var card in hand)
        {
            var facts = card.Card;
            if (facts is not { Type: not SimCardType.None }) return null;
            var exhausting = player.ExhaustingInHand.Find(entry => entry.HandCard == card.Id);
            var profile = new SimDrawCard($"listed:{card.Key}{(exhausting == null ? "" : $"/{exhausting.Energy}/{exhausting.Times}")}")
            {
                Type = facts.Type, Fading = facts.Ethereal, Pickable = true, Auto = card, Exhausting = exhausting,
            };
            var at = groups.FindIndex(group => group.Card.Key == profile.Key);
            if (at >= 0) groups[at] = groups[at] with { Count = groups[at].Count + 1 };
            else groups.Add(new SimDrawGroup(profile, Count: 1));
        }
        return groups;
    }

    /// <summary>
    /// <paramref name="left"/> random cards of the hand to discard or exhaust (a roll: True Grit's CombatCardSelection.NextItem of your hand, decision #445),
    /// one after another among the cards left: a branch per profile by its share of the cards (each card equally likely), the card leaving what the hand
    /// follows of it; once every card is taken, what they do as they go (PickedGo: Drum of Battle's energy, each card's event about its card).
    /// </summary>
    private static IEnumerable<SimState> RollFromHand(SimState state, int owner, TakeFromHandAction take, CardEvent cardEvent, IReadOnlyList<SimDrawGroup> groups,
        int inHand, int left, int count, IReadOnlyList<SimDrawCard> taken)
    {
        if (left <= 0 || inHand <= 0) return PickedGo(state, owner, take, cardEvent, count, taken);
        var total = groups.Sum(group => group.Count);
        var result = new List<SimState>();
        var weight = state.Weight;
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            // The last option is the branch it rolls from (decision #502: a copy fewer, as every roll's; each copy is made from it before it changes).
            var branch = state.Branch(last: i == groups.Count - 1);
            branch.Weight = weight * group.Count / total;
            LeaveHandAs(branch, owner, group.Card, cardEvent == CardEvent.Exhausted ? SimCopyPile.Exhaust : SimCopyPile.Discard);
            result.AddRange(RollFromHand(branch, owner, take, cardEvent, LessOne(groups, group.Card.Key), inHand - 1, left - 1, count, [..taken, group.Card]));
        }
        return result;
    }

    /// <summary>
    /// <paramref name="left"/> cards picked from the hand onto the draw pile's top, one after another (CardPileCmd.Add puts each of the cards picked on top
    /// in turn): each pick a branch per card it could be (OntoTopOptions, Choose), the card leaving what the hand follows of it and going on top, then the
    /// next pick among the cards left (<paramref name="groups"/> less that one). Where a pick's cards aren't followed one by one, PutOntoDrawTop's.
    /// </summary>
    private static IEnumerable<SimState> PickOntoTop(SimState state, int owner, IReadOnlyList<SimDrawGroup> groups, int inHand, int left)
    {
        if (left <= 0 || inHand <= 0) return new[] { state };
        var options = OntoTopOptions(state, owner, groups, inHand);
        if (options == null)
        {
            PutOntoDrawTop(state, owner, groups, inHand, left);
            return new[] { state };
        }
        return Choose(state, ProfileOptions(options), (branch, option) =>
        {
            var picked = options[option];
            LeaveHandAs(branch, owner, picked, SimCopyPile.Draw);
            OnTop(branch, owner, picked);
            PutBack(branch, picked);
            return PickOntoTop(branch, owner, LessOne(groups, picked.Key), inHand - 1, left - 1);
        });
    }

    /// <summary>
    /// <paramref name="left"/> cards picked from the hand to discard or exhaust (TakeFromHandAction.PickedFrom, decision #441), one after another: each pick a
    /// branch per way of picking (OntoTopOptions, WaysOfPicking, Choose), the card leaving what the hand follows of it; once every card is picked, what they
    /// do as they go (PickedGo).
    /// </summary>
    private static IEnumerable<SimState> PickFromHand(SimState state, int owner, TakeFromHandAction take, CardEvent cardEvent, IReadOnlyList<SimDrawGroup> groups,
        int inHand, int left, int count, IReadOnlyList<SimDrawCard> picked)
    {
        if (left <= 0 || inHand <= 0) return PickedGo(state, owner, take, cardEvent, count, picked);
        var options = OntoTopOptions(state, owner, groups, inHand);
        if (options == null)
        {
            state.Unmodelled ??= UnheldPick;
            return PickedGo(state, owner, take, cardEvent, count, picked);
        }
        return Choose(state, ProfileOptions(options), (branch, option) =>
        {
            var card = options[option];
            var goes = take is { EventIfNot: { } otherwise, Filter: { } sent } && card.TakenByFilter(sent) != true ? otherwise : cardEvent;
            LeaveHandAs(branch, owner, card, goes == CardEvent.Exhausted ? SimCopyPile.Exhaust : SimCopyPile.Discard);
            PutBack(branch, card);
            // A pick its test sends either way (The Hermit): a card the filter lets through is one fewer of its cards in your hand (decision #448).
            if (take is { EventIfNot: not null, Filter: { } filter } && card.TakenByFilter(filter) == true) branch.TakeMatching = branch.TakeMatching.Add(filter, -1);
            return PickFromHand(branch, owner, take, cardEvent, LessOne(groups, card.Key), inHand - 1, left - 1, count, [..picked, card]);
        });
    }

    private const string UnheldPick = "you pick cards of your hand to discard or exhaust, and the cards left to pick from aren't held";

    /// <summary>
    /// A filtered take's cards in your hand by profile (decision #448): the ones its filter lets through, each by its profile's test (SimDrawCard.TakenByFilter),
    /// and how many; every card of your hand for a pick its test sends either way (The Hermit), each card's event its own (PickedGo). Null where the hand's
    /// cards aren't the ones it holds (HandHeld), a card's test couldn't be read, or the cards let through aren't as many as the take counts (a card made into
    /// your hand during the play): the take as before decision #448.
    /// </summary>
    private static (IReadOnlyList<SimDrawGroup> Cards, int Count)? FilteredHand(SimState state, int owner, TakeFromHandAction take, IReadOnlyList<SimDrawGroup> hand,
        int inHand, int matching)
    {
        if (!HandHeld(state, owner, hand, inHand)) return null;
        var through = new List<SimDrawGroup>(hand.Count);
        var passed = 0;
        for (var i = 0; i < hand.Count; i++)
            switch (hand[i].Card.TakenByFilter(take.Filter!))
            {
                case null: return null;
                case true:
                    through.Add(hand[i]);
                    passed += hand[i].Count;
                    break;
            }
        if (passed != matching) return null;
        return take.EventIfNot != null ? (hand, inHand) : (through, passed);
    }

    /// <summary>
    /// Every card of your hand a filtered take lets through (decision #448: Second Wind's non-Attacks, Optimism's Sadness, Flak Cannon's statuses), each as
    /// the card it is: it leaves what your hand follows of it (its Ethereal exhaust, its Burn; what acts when exhausted already went, its energy given, by the
    /// play's ExhaustFromHandAction), is put into your discard pile where it's discarded, and its card event tells it (TakenEvents).
    /// </summary>
    private static IEnumerable<SimState> EachFilteredGoes(SimState state, int owner, TakeFromHandAction take, CardEvent? cardEvent, IReadOnlyList<SimDrawGroup> groups, int count)
    {
        var cards = new List<SimDrawCard>(count);
        for (var i = 0; i < groups.Count; i++)
            for (var copy = 0; copy < groups[i].Count; copy++) cards.Add(groups[i].Card);
        foreach (var card in cards)
        {
            LeaveHandAs(state, owner, cardEvent == CardEvent.Exhausted && card.Exhausting != null ? card with { Exhausting = null } : card,
                cardEvent == CardEvent.Exhausted ? SimCopyPile.Exhaust : cardEvent == CardEvent.Discarded ? SimCopyPile.Discard : SimCopyPile.Unknown);
            PutBack(state, card);
        }
        if (cardEvent == CardEvent.Discarded) IntoDiscardPile(state, owner, cards, count);
        if (cardEvent == CardEvent.Exhausted) ExhaustedIntoPile(state, owner, cards, inOrder: count == 1, every: cards.Count == count);
        return TakenEvents(new[] { state }, take, cardEvent, count, cards);
    }

    /// <summary>
    /// The cards picked from the hand go (decision #441): each card's event, then what it gives as it's exhausted where it acts then (Drum of Battle's energy:
    /// its own AfterCardExhausted, after your powers' and relics': decision #732), and the take's per-card actions (TakenEvents); a discard's Sly cards then
    /// play themselves, one after another (CardCmd.DiscardAndDraw's AutoPlay of each once every card is discarded), as their play from the discard pile is
    /// built (SimDrawCard.FromPile), or unknown where it isn't.
    /// </summary>
    private static IEnumerable<SimState> PickedGo(SimState state, int owner, TakeFromHandAction take, CardEvent cardEvent, int count, IReadOnlyList<SimDrawCard> picked)
    {
        // A pick its test sends either way (The Hermit's loop: a Curse exhausted, any other card discarded), every card known: each card in turn, its own way
        // (decision #448).
        if (take is { EventIfNot: { } otherwise, Filter: { } filter } && count > 0 && picked.Count == count)
        {
            IEnumerable<SimState> states = new[] { state };
            foreach (var card in picked)
            {
                var each = card.TakenByFilter(filter) == true ? cardEvent : otherwise;
                IReadOnlyList<SimDrawCard> one = new[] { card };
                states = Then(states, branch => PickedCardsGo(branch, owner, take, each, count: 1, one));
            }
            return states;
        }
        return PickedCardsGo(state, owner, take, cardEvent, count, picked);
    }

    /// <summary>Any of <paramref name="cards"/> is a followed copy (decision #549).</summary>
    private static bool AnyFollowed(IReadOnlyList<SimDrawCard> cards)
    {
        for (var i = 0; i < cards.Count; i++)
            if (FollowsCopies(cards[i].Listens)) return true;
        return false;
    }

    /// <summary>
    /// Of the cards picked, the ones exhausted: every one, but for a pick its test sends either way (The Hermit: decision #448) only the ones it lets through
    /// (each left your hand for where its test sent it: PickFromHand).
    /// </summary>
    private static IReadOnlyList<SimDrawCard> ExhaustedOf(TakeFromHandAction take, IReadOnlyList<SimDrawCard> picked) =>
        take is { EventIfNot: not null, Filter: { } filter } ? picked.Where(card => card.TakenByFilter(filter) == true).ToList() : picked;

    /// <summary>The cards picked go, all with one event (PickedGo).</summary>
    private static IEnumerable<SimState> PickedCardsGo(SimState state, int owner, TakeFromHandAction take, CardEvent cardEvent, int count, IReadOnlyList<SimDrawCard> picked)
    {
        // The cards discarded go to the discard pile (decision #442), each as the card it is; a Sly card is put there by its own play from the pile after.
        if (cardEvent == CardEvent.Discarded) IntoDiscardPile(state, owner, picked.Where(card => !card.Sly).ToList(), count - picked.Count(card => card.Sly));
        // Each card's event then, exhausted, its own energy (Drum of Battle's, decision #732): a roll's cards in the order rolled; several you pick, in an
        // order not held. Each exhausted joins your exhaust pile's listed cards first (decision #735).
        var inOrder = take.Way == HandTakeWay.Random || count <= 1;
        if (cardEvent == CardEvent.Exhausted) ExhaustedIntoPile(state, owner, ExhaustedOf(take, picked), inOrder, every: picked.Count == count);
        var states = TakenEvents(new[] { state }, take, cardEvent, count, picked, giveActing: true, inOrder: inOrder);
        if (cardEvent == CardEvent.Discarded)
            foreach (var card in picked)
                if (card.Sly) states = Then(states, branch => SlyPlays(branch, owner, card));
        return states;
    }

    /// <summary>
    /// <paramref name="count"/> cards discarded from the hand into the discard pile (CardCmd.Discard: decision #442), where the pile is followed: the
    /// cards in <paramref name="known"/> as they are, the rest as cards of unknown kind (SimDrawCard.Unread: drawn after a shuffle, the branch is unknown).
    /// </summary>
    private static void IntoDiscardPile(SimState state, int owner, IReadOnlyList<SimDrawCard> known, int count)
    {
        if (count <= 0 || !DrawsFromPile(state, owner)) return;
        var pile = state.Player(owner)!.Draw!;
        // The cards go in the hand's order, which isn't kept: copies followed through the piles of more than one profile among them land in an order not
        // known (decision #550).
        string? followed = null;
        var orderKnown = true;
        foreach (var card in known)
        {
            if (!FollowsCopies(card.Listens)) continue;
            if (followed != null && followed != card.Key) orderKnown = false;
            followed = card.Key;
        }
        for (var i = 0; i < count; i++)
            pile = pile.WithDiscarded(i < known.Count ? known[i] : new SimDrawCard(UnreadHandDiscard) { Unread = UnreadHandDiscard }, orderKnown);
        state.MutablePlayer(owner).Draw = pile;
    }

    /// <summary>
    /// The cards a take of your whole hand takes, as they are: what a discard puts into your discard pile (decision #442) and what each card's event tells
    /// (decision #445). The hand's cards as the play started (TakeFromHandAction.PickedFrom) with what joined or left it since (SimState.PlayHandChanges),
    /// where they are all <paramref name="count"/> of them; a hand known only in part names those (the rest unknown), one holding more than it takes names none.
    /// </summary>
    private static IReadOnlyList<SimDrawCard> WholeHandTaken(SimState state, TakeFromHandAction take, int count)
    {
        var hand = take.PickedFrom;
        if (take.Way != HandTakeWay.Each || take.Filter != null || hand == null) return Array.Empty<SimDrawCard>();
        var cards = new List<SimDrawCard>();
        foreach (var group in WithChanges(hand, state.PlayHandChanges))
            for (var i = 0; i < group.Count; i++) cards.Add(group.Card);
        return cards.Count <= count ? cards : Array.Empty<SimDrawCard>();
    }

    private const string UnreadHandDiscard = "a card discarded from your hand went to your discard pile, and what it is there isn't read";

    /// <summary>A Sly card discarded from the hand plays itself (CardCmd.AutoPlay, AutoPlayType.SlyDiscard): its play from the discard pile, where it's built.</summary>
    private static IEnumerable<SimState> SlyPlays(SimState state, int owner, SimDrawCard card)
    {
        if (FightOver(state)) return new[] { state };
        if (card.FromPile == null)
        {
            state.Unmodelled ??= SlyUnbuilt;
            return new[] { state };
        }
        return PlayFromPile(state, owner, card, forceExhaust: false, upgrade: false);
    }

    private const string SlyUnbuilt = "a Sly card you discard plays itself, and its play isn't built";

    /// <summary>
    /// The Sly cards among the cards a discard of your whole hand takes (TakeFromHandAction.SlyInHand, decision #579), as your hand's profiles have them
    /// (SimDrawCard.Sly: CardModel.IsSlyThisTurn as the play starts). Where those cards aren't every card it takes (your hand's cards not read, or a card
    /// joined it that isn't), which of them play themselves isn't known: none, the branch unknown.
    /// </summary>
    private static List<SimDrawCard> SlyDiscarded(SimState state, IReadOnlyList<SimDrawCard> taken, int count)
    {
        if (taken.Count != count)
        {
            state.Unmodelled ??= SlyUnfollowed;
            return new List<SimDrawCard>();
        }
        return taken.Where(card => card.Sly).ToList();
    }

    /// <summary>The reason a whole-hand discard's Sly cards aren't followed (the adapter's too, where your hand's cards aren't read).</summary>
    public const string SlyUnfollowed = "a Sly card in your hand it discards plays itself";

    /// <summary>
    /// After a discard of your whole hand (decision #579: CardCmd.DiscardAndDraw): its draws (TakeFromHandAction.ThenDraws), then each Sly card it took plays
    /// itself in turn (SlyPlays: its play from your discard pile, at a random enemy where it's aimed). A draw that shuffled your discard pile into your draw
    /// pile took the Sly cards with it, which the simulation doesn't follow: unknown.
    /// </summary>
    private static IEnumerable<SimState> SlyDiscardsPlay(IEnumerable<SimState> states, int owner, TakeFromHandAction take, List<SimDrawCard> slyCards) =>
        Then(states, branch =>
        {
            var shuffles = branch.PlayEvents[CardEvent.Shuffled];
            IEnumerable<SimState> drawn = new[] { branch };
            if (take.ThenDraws is { Count: > 0 } draws)
            {
                var sub = new BranchSet(branch, nested: true);
                foreach (var action in draws) Run(sub, action);
                drawn = sub.States;
            }
            if (slyCards.Count == 0) return drawn;
            var result = new List<SimState>();
            foreach (var after in drawn)
            {
                if (after.PlayEvents[CardEvent.Shuffled] > shuffles)
                {
                    after.Unmodelled ??= SlyShuffled;
                    result.Add(after);
                    continue;
                }
                IEnumerable<SimState> played = new[] { after };
                foreach (var card in slyCards) played = Then(played, playing => SlyPlays(playing, owner, card));
                result.AddRange(played);
            }
            return result;
        });

    private const string SlyShuffled = "a Sly card it discards was shuffled into your draw pile before it played itself";

    /// <summary>A card picked from the hand onto the draw pile's top is gone from the hand the card play keeps (decision #440: a replay's later pick).</summary>
    private static void PutBack(SimState state, SimDrawCard card)
    {
        if (state.PlayHandChanges is { } changes) state.PlayHandChanges = new List<SimDrawGroup>(changes) { new(card, Count: -1) };
    }

    /// <summary>The hand's cards by profile with one of <paramref name="key"/> gone.</summary>
    private static List<SimDrawGroup> LessOne(IReadOnlyList<SimDrawGroup> groups, string key)
    {
        var result = new List<SimDrawGroup>(groups.Count);
        var removed = false;
        foreach (var group in groups)
        {
            if (!removed && group.Card.Key == key)
            {
                removed = true;
                if (group.Count > 1) result.Add(group with { Count = group.Count - 1 });
                continue;
            }
            result.Add(group);
        }
        return result;
    }

    /// <summary>
    /// The hand's cards by profile as the play started (<paramref name="hand"/>) with how it changed since (SimState.PlayHandChanges, decisions #439, #440:
    /// the cards that joined it from the piles, the cards an earlier pick of the card play put back): the cards a pick from it now could take. Null
    /// changes: the card play keeps none, the hand as it started.
    /// </summary>
    private static IReadOnlyList<SimDrawGroup> WithChanges(IReadOnlyList<SimDrawGroup> hand, IReadOnlyList<SimDrawGroup>? changes)
    {
        if (changes is not { Count: > 0 }) return hand;
        var result = new List<SimDrawGroup>(hand);
        foreach (var change in changes)
        {
            var at = result.FindIndex(group => group.Card.Key == change.Card.Key);
            if (at >= 0) result[at] = result[at] with { Count = result[at].Count + change.Count };
            else if (change.Count > 0) result.Add(change);
        }
        result.RemoveAll(group => group.Count <= 0);
        return result;
    }

    /// <summary>
    /// The cards one pick from the hand onto the draw pile's top could be (<paramref name="handProfiles"/>: as the play started, with how the card play
    /// changed it since: decisions #439, #440), each a way of picking (WaysOfPicking, decision #440). Null where the cards in the hand aren't the ones
    /// they hold (<paramref name="inHand"/> another count: a card made into it, or one that left it some other way), where the draw pile isn't followed,
    /// or where an Unplayable card's leaving would be one the hand's lists don't hold (SimPlayer.UnplayableHand).
    /// </summary>
    private static List<SimDrawCard>? OntoTopOptions(SimState state, int owner, IReadOnlyList<SimDrawGroup> handProfiles, int inHand)
    {
        if (!HandHeld(state, owner, handProfiles, inHand)) return null;
        // Each way of picking is followed as its card leaves (decision #439: all the hand's cards alike, Burns, leave one fewer).
        return WaysOfPicking(handProfiles);
    }

    /// <summary>
    /// The ways of picking one card among <paramref name="groups"/> (a pile's or a hand's cards by profile), decision #440: each card the simulation follows
    /// (a profile that isn't plain), and one it doesn't (the first plain profile) where there is one, in the groups' order. A plain card is never taken for
    /// you where a followed one could be picked instead (decision #167's rule, replaced), and one that plays itself from the top (I Am Invincible) is one
    /// of the followed cards (decision #410's exception, folded in). One way: the pick takes it.
    /// </summary>
    internal static List<SimDrawCard> WaysOfPicking(IReadOnlyList<SimDrawGroup> groups)
    {
        var ways = new List<SimDrawCard>(groups.Count);
        var plain = false;
        for (var i = 0; i < groups.Count; i++)
        {
            var card = groups[i].Card;
            if (groups[i].Count <= 0) continue;
            if (card.Plain)
            {
                if (plain) continue;
                plain = true;
            }
            else if (ways.Exists(way => way.Key == card.Key)) continue;
            ways.Add(card);
        }
        return ways;
    }

    /// <summary>
    /// The body has a pick from the hand whose cards are read by profile (onto the draw pile's top, TakeFromHandAction.OntoDrawTop, or to discard or
    /// exhaust, PickedFrom), its conditions' too: the card play keeps how its hand changes for it (SimState.PlayHandChanges: Acrobatics draws first).
    /// </summary>
    private static bool KeepsHandChanges(IReadOnlyList<SimAction> body) => HasTake(body, onTop: true) || HasTake(body, onTop: false) || MovesHandIn(body);

    /// <summary>The body shuffles the hand it moved into your draw pile (Reboot: ShuffleDrawPileAction.HandIn), so a later play moves the hand it finds (decision #728).</summary>
    private static bool MovesHandIn(IReadOnlyList<SimAction> body)
    {
        for (var i = 0; i < body.Count; i++)
            if (body[i] is ShuffleDrawPileAction { HandIn.Count: > 0 }) return true;
        return false;
    }

    /// <summary>
    /// The cards a play moved from its owner's hand into their draw pile before its shuffle (Reboot's CardPileCmd.Add of every card in the hand, decision
    /// #728): the hand as the card play started (<paramref name="handIn"/>, the board read's) with how it changed since (SimState.PlayHandChanges: a replay's
    /// later plays find the cards the earlier ones drew), as many as the take moved (SimState.PlayTaken); a card that joined it unread (one made whose
    /// profile isn't read) as a card of unknown kind, drawn later unknown. They've left the hand: a later play doesn't find them there.
    /// </summary>
    internal static IReadOnlyList<SimDrawGroup> HandMovedIn(SimState state, IReadOnlyList<SimDrawGroup> handIn)
    {
        if (handIn.Count == 0) return handIn;
        var moved = WithChanges(handIn, state.PlayHandChanges);
        var known = moved.Sum(group => group.Count);
        if (known != state.PlayTaken)
        {
            var exact = new List<SimDrawGroup>(moved.Count + 1);
            exact.AddRange(moved);
            if (known < state.PlayTaken) exact.Add(new SimDrawGroup(UnreadHandMoved, state.PlayTaken - known));
            else state.Unmodelled ??= UnreadHandMovedWhy;
            moved = exact;
        }
        if (state.PlayHandChanges is { } changes)
        {
            var left = new List<SimDrawGroup>(changes);
            foreach (var group in moved) left.Add(group with { Count = -group.Count });
            state.PlayHandChanges = left;
        }
        return moved;
    }

    private static readonly SimDrawCard UnreadHandMoved = new(UnreadHandMovedWhy) { Unread = UnreadHandMovedWhy };

    private const string UnreadHandMovedWhy = "a card of your hand moved into your draw pile, and what it is there isn't read";

    /// <summary>
    /// The body has a pick from the hand to discard or exhaust whose ways of picking are followed (TakeFromHandAction.PickedFrom, decision #441), its
    /// conditions' too: what the play audit asks before excusing a pick's card.
    /// </summary>
    internal static bool FollowsPickedCards(IReadOnlyList<SimAction> body) => HasTake(body, onTop: false);

    /// <summary>The body has a take from the hand onto the draw pile's top (<paramref name="onTop"/>) or one with its hand's cards read: by index, no enumerator.</summary>
    private static bool HasTake(IReadOnlyList<SimAction> body, bool onTop)
    {
        for (var i = 0; i < body.Count; i++)
            switch (body[i])
            {
                case TakeFromHandAction take when onTop ? take.OntoDrawTop != null : take.PickedFrom != null: return true;
                case WhenAction conditioned when HasTake(conditioned.Then, onTop): return true;
                case FirstPlayOnly firstPlayOnly when HasTake(firstPlayOnly.Actions, onTop) || firstPlayOnly.LaterPlays != null && HasTake(firstPlayOnly.LaterPlays, onTop): return true;
            }
        return false;
    }

    /// <summary>
    /// A pick's options that are cards by their draw-pile profiles, as Choose names them (decision #438): a plain one is another card (null: any card none
    /// of the others is, decision #440), so the play audit's pick of any card the simulation doesn't follow is that way of picking.
    /// </summary>
    internal static List<SimChoiceOption?> ProfileOptions(IReadOnlyList<SimDrawCard> cards) =>
        cards.Select(card => card.Plain ? null : (SimChoiceOption?)SimChoiceOption.OfProfile(card.Key)).ToList();

    /// <summary>
    /// A card of the hand by its draw-pile profile leaves it (the inverse of JoinHand): what the hand follows of it goes (its act as the turn ends, its act
    /// when exhausted, its Ethereal fade, the copy an auto-play could pick). One the hand's lists don't hold makes the branch unknown.
    /// </summary>
    private static void LeaveHandAs(SimState state, int owner, SimDrawCard card, SimCopyPile to)
    {
        var player = state.MutablePlayer(owner);
        // A copy whose own hooks act wherever it is (decision #549) goes where it goes: the draw and discard piles hold it as its profile (the caller's).
        var held = CopyLeavesHand(player, card, to);
        if (card.TurnEnd is { } turnEnd)
        {
            var at = player.TurnEndCards.FindIndex(other => other.Card == turnEnd.Card && other.Amount == turnEnd.Amount);
            if (at >= 0) player.TurnEndCards = player.TurnEndCards.Where((_, index) => index != at).ToList();
            else held = false;
        }
        if (card.Exhausting is { } exhausting)
        {
            var at = player.ExhaustingInHand.FindIndex(other => other.Energy == exhausting.Energy && other.Type == exhausting.Type && other.Times == exhausting.Times);
            if (at >= 0) player.ExhaustingInHand = player.ExhaustingInHand.Where((_, index) => index != at).ToList();
            else held = false;
        }
        if (card.Fading)
        {
            if (player.Fading > 0) { player.Fading--; player.FadingLeaves(card.Type); }
            else held = false;
        }
        if (card.KeywordFading != null) player.KeywordFadingLeaves(card.KeywordFading);
        if (card.Auto is { } auto && player.AutoHand is { } hand)
        {
            var at = hand.FindIndex(other => other.Key == auto.Key);
            if (at >= 0) player.AutoHand = hand.Where((_, index) => index != at).ToList();
            else held = false;
        }
        else if (card.Pickable && player.AutoHand != null) held = false;
        // A card no pick takes, known by its profile alone (no Auto: Stampede's non-Attacks): the lists may hold it as a card read at the board, which this
        // one may be (decision #615), so they no longer hold just the cards in your hand.
        else if (ListedCount(player) > PickFollowed(player)) player.HandListsStale = true;
        if (!held) state.Unmodelled ??= UnheldHandPick;
    }

    private const string UnheldHandPick = "you pick a card of your hand, and what the simulation follows of it there isn't held";

    /// <summary>
    /// Where a simulation stops at a count you choose (decision #406: Purity's exhausts; Neow's Fury's take into your hand): your pick inside the play,
    /// a decision of its own (decision #578, the owner's call), so the audits have nothing to check past it.
    /// </summary>
    public const string ChosenCountFromHand = "you choose how many cards it takes from your hand", ChosenCountIntoHand = "you choose how many cards it takes into your hand";

    /// <summary>
    /// A take whose count you choose (TakeFromHandAction.ChoosesHowMany: decision #406) with a card it could take: how many is your later decision, so
    /// what follows is unknown (the simulation carries why), as Neow's Fury's take into your hand is. None to take: it takes none, certainly. The play's
    /// log counts the most it could take, its "up to" count (Purity's exhausts: the play audit holds the cards it took to that).
    /// </summary>
    private static bool ChosenCount(SimState state, TakeFromHandAction take, int pool)
    {
        if (!take.ChoosesHowMany || pool <= 0 || take.Most <= 0) return false;
        state.Unmodelled ??= ChosenCountFromHand;
        if (take.Event is { } cardEvent)
            for (var i = 0; i < Math.Min(take.Most, pool); i++) state.LogFired(SimKeys.PlayEvent(cardEvent));
        return true;
    }

    /// <summary>
    /// Each card taken in turn: its event, then the take's per-card actions. The cards a pick, a roll or a take of the whole hand took (<paramref name="picked"/>:
    /// decisions #444, #445) are each event's card, as their profiles have them (PickedCard), so a listener testing the card exhausted or discarded tests that
    /// one; a take of one type tells that type (TakeFromHandAction.TakenType); any other card, none (a listener testing its type is unknown).
    /// <paramref name="giveActing"/>: an exhausted card of <paramref name="picked"/> that acts when exhausted gives its energy (Drum of Battle's own
    /// AfterCardExhausted, after your powers' and relics': decision #732) right after its own event where the cards go <paramref name="inOrder"/> (one card,
    /// a roll's in the order rolled), else after every card's (WatchEnergyLoss: unknown where an energy loss among them stopped at 0).
    /// </summary>
    private static IEnumerable<SimState> TakenEvents(IEnumerable<SimState> states, TakeFromHandAction take, CardEvent? cardEvent, int count, IReadOnlyList<SimDrawCard>? picked = null,
        bool giveActing = false, bool inOrder = true)
    {
        var acting = giveActing && cardEvent == CardEvent.Exhausted && picked != null && picked.Any(card => card.Exhausting != null);
        if (count == 0 || cardEvent == null && take.EachCard.Count == 0) return states;
        var ofType = take.TakenType != SimCardType.None ? new SimCard("", take.TakenType) { Picked = true, EtherealUnread = true } : null;
        var afterAll = acting && !inOrder && count > 1;
        var result = new List<SimState>();
        foreach (var state in states)
        {
            var owner = state.CurrentPlay?.Owner ?? Who.You;
            var watching = afterAll && WatchEnergyLoss(state);
            var sub = new BranchSet(state, nested: true);
            for (var i = 0; i < count; i++)
            {
                if (cardEvent is { } each)
                {
                    var card = each == CardEvent.Generated ? take.Made : picked != null && i < picked.Count ? PickedCard(picked[i]) : ofType;
                    RunCardEvent(sub, new CardEventAction(each, Count: 1) { Indirect = true, Card = card });
                }
                if (acting && !afterAll && i < picked!.Count && picked[i].Exhausting is { } exhausting) sub.Each(branch => ExhaustedEnergy(branch, owner, exhausting));
                foreach (var action in take.EachCard) Run(sub, action);
            }
            if (afterAll)
            {
                IEnumerable<SimState> after = watching ? WatchedEnergyLoss(sub.States, onlySeveralTaken: false) : sub.States;
                result.AddRange(ActingGive(after, owner, picked!.Take(count).Select(card => card.Exhausting).OfType<ExhaustingCard>().ToList()));
            }
            else result.AddRange(sub.States);
        }
        return result;
    }

    /// <summary>
    /// A card a pick took as a card event's card (decision #444): what its profile carries of it, its type where a listener on the board reads it (SimDrawCard.Type,
    /// a card that acts when exhausted its own), Ethereal where it fades (only through a keyword pass, with its affliction, where the profile holds it so:
    /// decision #819); its class not known (SimCard.Picked: a test of it, or of a type not carried, is unknown).
    /// </summary>
    internal static SimCard PickedCard(SimDrawCard profile) =>
        new("", profile.Type != SimCardType.None ? profile.Type : profile.Exhausting?.Type ?? SimCardType.None)
        {
            Picked = true, Ethereal = profile.Fading || profile.Ethereal,
            // Ethereal only through a keyword pass, with the affliction the pass asks (decision #819: a copy of it is so while the pass makes it so).
            EtherealByPasses = profile.KeywordFading != null, Affliction = profile.KeywordFading?.Affliction ?? SimAffliction.None,
        };

    /// <summary>
    /// The facts a keyword pass asks of a copy of <paramref name="card"/> (decision #819), where the card is Ethereal only through a pass (Hex's on a Hexed card:
    /// SimCard.EtherealByPasses): a clone keeps the card's local keywords and its affliction, never a pass's (CardModel.DeepCloneFields, both branches), so the
    /// copy is Ethereal only while the pass makes it so, its type, tags, upgrade and affliction the card's (as SimReaders.CostedFacts reads a hand card's).
    /// Null where the card isn't Ethereal, or is of its own.
    /// </summary>
    internal static SimCard? CopiedByPasses(SimCard? card) =>
        card is { Ethereal: true, EtherealByPasses: true }
            ? new SimCard("", card.Type) { Tags = card.Tags, Affliction = card.Affliction, Upgraded = card.Upgraded, Ethereal = true }
            : null;

    /// <summary>The count of cards a take from your draw pile took, kept with no pile read.</summary>
    private static string TakenKey(TakeFromHandAction take) => "taken:" + (take.Filter ?? "draw pile");

    /// <summary>The whole hand gone: no filtered take has a card left there, and what joins after is counted from none.</summary>
    private static NamedCounts ZeroedMatching(NamedCounts matching)
    {
        foreach (var entry in matching.Items) matching = matching.With(entry.Name, amount: 0, data: 0);
        return matching;
    }

    /// <summary>
    /// A card joins its owner's hand during a card play: each filtered take it would be taken by counts it (SimDrawCard.TakenBy); with no
    /// profile read (null), whether it would isn't known.
    /// </summary>
    internal static void JoinsTakes(SimState state, IReadOnlyList<string>? takenBy, bool known, bool intoHand, bool made)
    {
        if (state.TakeMatching.Count == 0) return;
        foreach (var entry in state.TakeMatching.Items)
        {
            if (entry.Name.StartsWith("taken:", StringComparison.Ordinal)) continue;
            // A take of every pile counts what's made anywhere (a card moving from a pile into the hand was counted already); a take of
            // the hand what joins the hand.
            var everyPile = entry.Name.StartsWith(SimDrawCard.EveryPile, StringComparison.Ordinal);
            if (everyPile ? !made : !intoHand) continue;
            if (!known) state.TakeMatching = state.TakeMatching.With(entry.Name, entry.Amount, data: 1);
            else if (takenBy?.Contains(entry.Name) == true) state.TakeMatching = state.TakeMatching.With(entry.Name, entry.Amount + 1, entry.Data);
        }
    }

    /// <summary>The cards of a player's hand lists (AutoHand, UnplayableHand) an end-of-turn pick takes: every playable one with Simpleton or a hand auto-play, else its Attacks (Stampede's).</summary>
    private static int PickFollowed(SimPlayer player) =>
        player.AutoHand == null ? 0 : player.Simpleton > 0 || player.PileAutoPlays?.FromHand == true ? player.AutoHand.Count : player.AutoHand.Count(handCard => handCard.IsAttack);

    /// <summary>The cards a player's hand lists hold (AutoHand and UnplayableHand).</summary>
    private static int ListedCount(SimPlayer player) => (player.AutoHand?.Count ?? 0) + (player.UnplayableHand?.Count ?? 0);

    /// <summary>
    /// Cards leaving the playing player's hand mid-play (what it discards and exhausts from there): the hand is that much smaller from
    /// now, so a draw after it has their room and what reads the hand at the end of the turn counts what's left (Cloak Clasp, Regret).
    /// The whole hand: what was in it is gone too (its Burns, its Ethereal cards, what Stampede could pick, what acts when exhausted).
    /// Which cards go when it isn't the whole hand isn't kept, but how many is.
    /// </summary>
    private static void RunLeaveHand(SimState state, LeaveHandAction leave, bool picked = false, SimCopyPile wholeTo = SimCopyPile.Unknown, int? owner = null)
    {
        var handOf = owner ?? state.CurrentPlay?.Owner ?? Who.You;
        if (state.Player(handOf) == null) return;
        var player = state.MutablePlayer(handOf);
        var inHand = Math.Max(0, player.HandCount - player.PlayingFromHand);
        player.HandCount -= leave.Whole ? inHand : Math.Min(leave.Count, inHand);
        if (!leave.Whole)
        {
            // The cards it takes are the ones that change nothing the simulation follows (decision #167: a choice inside the play is
            // your later decision): there are enough of them unless the cards it follows in your hand (acting at the end of your turn,
            // acting when exhausted, Ethereal, what Stampede or Simpleton could pick) may be all that's left to take.
            var picks = PickFollowed(player);
            var followed = player.TurnEndCards.Count + player.ExhaustingInHand.Count + player.Fading + picks + HandCopies(player);
            // A pick followed card by card (decision #437: OntoTopOptions) takes what it takes itself.
            if (picked) return;
            if (inHand - followed < Math.Min(leave.Count, inHand))
                state.Unmodelled ??= "it takes cards from your hand, and the cards the simulation follows there may be all it can take";
            // The cards it took may be ones the hand's lists hold that no pick takes (Stampede's non-Attacks, an Unplayable card: decision #615): which isn't
            // known, so the lists no longer hold just the cards in your hand.
            if (Math.Min(leave.Count, inHand) > 0 && ListedCount(player) > picks) player.HandListsStale = true;
            return;
        }
        player.HandListsStale = false;
        player.TurnEndCards = new();
        player.Fading = 0;
        player.KeywordFading = Array.Empty<SimCard>();
        player.FadingCleared();
        player.ExhaustingInHand = new();
        if (player.AutoHand != null) player.AutoHand = new();
        if (player.UnplayableHand != null) player.UnplayableHand = new();
        // A copy whose own hooks act wherever it is (decision #549) goes with it: exhausted, or into a pile not followed card by card here.
        HandCopiesGo(player, wholeTo);
    }

    /// <summary>
    /// A play exhausting others: the cards that act when exhausted among the ones it can take (ExhaustFromHandAction) give their
    /// energy (Drum of Battle's AfterCardExhausted: PlayerCmd.GainEnergy). All of them; one card at random, a branch per such card by
    /// its share of the cards in the hand and one where another card went. When you choose (decision #167: a choice inside the play
    /// is your later decision), your pick is a card, never a particular one: the play does what any pick would do. Only when every
    /// card you could take acts alike when exhausted is that what any pick does; otherwise nothing that depends on which card is
    /// followed, and nothing is marked unknown. Cleanse's pick from your draw pile is its take's (ExhaustChosenFromDrawPile).
    /// </summary>
    private static IEnumerable<SimState> RunExhaustFromHand(SimState state, ExhaustFromHandAction exhaust)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        var result = new List<SimState>();
        foreach (var (branch, cards) in ActingTaken(state, exhaust)) result.AddRange(ActingGive(new[] { branch }, owner, cards));
        return result;
    }

    /// <summary>
    /// Which cards that act when exhausted a play exhausting others takes (ExhaustFromHandAction), decided from the hand as it is, each taken one leaving
    /// what the hand follows of it: a branch each with its cards, their energy not given yet (RunExhaustFromHand gives it at once; a take gives it once its
    /// cards have gone: TakeAfterActing, decision #732). Every one it can take (All); one at random, a branch per such card by its share of the hand's cards
    /// and one where another card went (Random); your pick only where every card you could take is one, all alike (Chosen, decision #92).
    /// </summary>
    private static List<(SimState Branch, IReadOnlyList<ExhaustingCard> Cards)> ActingTaken(SimState state, ExhaustFromHandAction exhaust)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        var none = new List<(SimState, IReadOnlyList<ExhaustingCard>)> { (state, Array.Empty<ExhaustingCard>()) };
        var player = state.Player(owner);
        if (player == null) return none;
        bool Takes(ExhaustingCard card) => (exhaust.Only == SimCardType.None || card.Type == exhaust.Only) && (exhaust.Except == SimCardType.None || card.Type != exhaust.Except);
        var taken = player.ExhaustingInHand.Where(Takes).ToList();
        if (taken.Count == 0) return none;
        switch (exhaust.Pick)
        {
            case ExhaustPick.Chosen:
            {
                // Your pick is a card (decision #92: never which one): what any pick would do, nothing that depends on which.
                var inHand = player.HandCount - player.PlayingFromHand;
                var filtered = exhaust.Only != SimCardType.None || exhaust.Except != SimCardType.None;
                if (filtered || inHand > taken.Count || taken.Select(card => (card.Energy, card.Type)).Distinct().Count() > 1) return none;
                // Only cards that act when exhausted, all alike: one of them.
                var mine = state.MutablePlayer(owner);
                mine.ExhaustingInHand = mine.ExhaustingInHand.Where(other => other.HandCard != taken[0].HandCard).ToList();
                return new() { (state, new[] { taken[0] }) };
            }
            case ExhaustPick.All:
                state.MutablePlayer(owner).ExhaustingInHand = player.ExhaustingInHand.Where(card => !Takes(card)).ToList();
                return new() { (state, taken) };
            default:
            {
                // One of the cards in the hand, each equally likely (CombatCardSelection.NextItem); of a kind (Thrash), the count of
                // that kind isn't held: unknown.
                if (exhaust.Only != SimCardType.None || exhaust.Except != SimCardType.None)
                {
                    state.Unmodelled ??= "it exhausts a random card of a kind from your hand, and a card that acts when exhausted (Drum of Battle) is one";
                    return none;
                }
                var inHand = Math.Max(taken.Count, player.HandCount - player.PlayingFromHand);
                var result = new List<(SimState, IReadOnlyList<ExhaustingCard>)>();
                foreach (var card in taken)
                {
                    var branch = state.Clone();
                    branch.Weight = state.Weight / inHand;
                    var mine = branch.MutablePlayer(owner);
                    mine.ExhaustingInHand = mine.ExhaustingInHand.Where(other => other.HandCard != card.HandCard).ToList();
                    result.Add((branch, new[] { card }));
                }
                if (inHand > taken.Count)
                {
                    state.Weight = state.Weight * (inHand - taken.Count) / inHand;
                    result.Add((state, Array.Empty<ExhaustingCard>())); // another card went
                }
                return result;
            }
        }
    }

    /// <summary>The energy each of <paramref name="cards"/> gives as it's exhausted (ExhaustedEnergy), one after another, in every branch.</summary>
    private static IEnumerable<SimState> ActingGive(IEnumerable<SimState> states, int owner, IReadOnlyList<ExhaustingCard> cards)
    {
        foreach (var card in cards) states = Then(states, branch => ExhaustedEnergy(branch, owner, card));
        return states;
    }

    /// <summary>
    /// A take whose cards that act when exhausted aren't each followed as the card they are (TakeFromHandAction.ActingWhenExhausted, decision #732): which of
    /// them it takes is decided from the hand it finds (ActingTaken), the take runs, and their energy comes once its cards have gone, after every card's
    /// reactions, as CardCmd.Exhaust's AfterCardExhausted runs your powers and relics (Dark Embrace's draw) before a card's own hook. With one card taken
    /// that's the game's order; with several, where each came among them isn't held, so an energy loss among their reactions that stopped at 0 leaves the
    /// branch unknown (ExhaustOrderUnknown), and any other order gives what this one does.
    /// </summary>
    private static IEnumerable<SimState> TakeAfterActing(SimState state, TakeFromHandAction take, ExhaustFromHandAction acting)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        var result = new List<SimState>();
        foreach (var (branch, cards) in ActingTaken(state, acting))
        {
            if (cards.Count == 0)
            {
                result.AddRange(TakeFromHand(branch, take));
                continue;
            }
            var watching = WatchEnergyLoss(branch);
            var taken = TakeFromHand(branch, take);
            result.AddRange(ActingGive(watching ? WatchedEnergyLoss(taken, onlySeveralTaken: true) : taken, owner, cards));
        }
        return result;
    }

    /// <summary>
    /// Starts watching <paramref name="state"/> for an energy loss stopped at 0 (SimState.EnergyLossWatch, decision #732), unless a watch is on already (an
    /// exhaust inside another's reactions: the outer one's watch holds). Whether this one started it.
    /// </summary>
    private static bool WatchEnergyLoss(SimState state)
    {
        if (state.EnergyLossWatch != 0) return false;
        state.EnergyLossWatch = 1;
        return true;
    }

    /// <summary>
    /// The branches a watch started (WatchEnergyLoss) ends in: unknown where an energy loss stopped at 0 among cards whose order isn't held (ExhaustOrderUnknown),
    /// where <paramref name="onlySeveralTaken"/> only once the take took several (SimState.PlayTaken: one card's reactions are its own); the watch off.
    /// </summary>
    private static List<SimState> WatchedEnergyLoss(IEnumerable<SimState> states, bool onlySeveralTaken)
    {
        var result = states as List<SimState> ?? states.ToList();
        foreach (var state in result)
        {
            if (state.EnergyLossWatch == 2 && (!onlySeveralTaken || state.PlayTaken > 1)) state.Unmodelled ??= ExhaustOrderUnknown;
            state.EnergyLossWatch = 0;
        }
        return result;
    }

    /// <summary>A card that acts when exhausted, exhausted from a pile by a play (ExhaustingCard): its energy as many times as its hook's read shape gives (ExhaustedEnergy).</summary>
    private static IEnumerable<SimState> ExhaustedEnergy(SimState state, int owner, ExhaustingCard card) =>
        ExhaustedEnergy(state, owner, new SimCard("", card.Type), card.Energy, card.Times, replays: card.Replays);

    /// <summary>
    /// A card's energy as it's exhausted (its own AfterCardExhausted), as many times as its hook's shape, read from its code (decision #536:
    /// CardEnergy.ExhaustTimesOf), says: once; or once for each play its own GeneratePlayCount(combatState, null) gives at that moment (Drum of Battle's,
    /// decision #534: how many times it would be played now, its enchantment's replays + 1, then Hook.ModifyCardPlayCount: every listener's
    /// ModifyCardPlayCount for this card in turn, then AfterModifyingCardPlayCount for each that changed it: Burst's or Duplication's charge used up),
    /// PlayerCmd.GainEnergy each time. Nothing to do with how often the card exhausting it is played: each exhaust asks again. A shape not read gives
    /// its energy once and leaves the simulation unknown (<see cref="ExhaustTimesUnread"/>). <paramref name="replays"/>: its enchantment's
    /// (ExhaustingCard.Replays, read live at the board for a card in a pile).
    /// </summary>
    internal static IEnumerable<SimState> ExhaustedEnergy(SimState state, int owner, SimCard card, int energy, SimExhaustTimes times, int replays)
    {
        if (times != SimExhaustTimes.PlayCount)
        {
            if (times == SimExhaustTimes.Unread) state.Unmodelled ??= ExhaustTimesUnread;
            return ProcCardEvent(state, CardEvent.EnergyGained, energy, owner, indirect: false);
        }
        var play = new SimCardPlay(card, owner, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        var count = 1 + replays;
        List<(SimModel Model, int Owner, int Before)>? counted = null;
        foreach (var (model, modelOwner) in Listeners(state))
        {
            var before = count;
            count = model.ModifyCardPlayCount(state, modelOwner, play, count);
            if (count != before) (counted ??= new()).Add((model, modelOwner, before));
        }
        if (counted != null) foreach (var (model, modelOwner, before) in counted) model.AfterModifyingCardPlayCount(state, modelOwner, play, before);
        if (count == 1) return ProcCardEvent(state, CardEvent.EnergyGained, energy, owner, indirect: false);
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => ProcCardEvent(branch, CardEvent.EnergyGained, energy, owner, indirect: false));
        return states;
    }

    internal const string ExhaustTimesUnread =
        "a card that gives energy as it's exhausted whose hook's shape isn't read (neither once nor once for each play its own GeneratePlayCount gives: CardEnergy.ExhaustTimesOf)";

    /// <summary>
    /// Why a card's energy as it's exhausted is unknown where it's one of several cards exhausted whose order isn't held (decision #732): an energy loss
    /// among their reactions stopped at 0 with its energy given after them all, so where it came among them changes what's left.
    /// </summary>
    internal const string ExhaustOrderUnknown =
        "a card that gives energy as it's exhausted (Drum of Battle) was one of several exhausted in an order the simulator doesn't hold, and an energy loss among their reactions stopped at 0";

    internal const string OwnExhaustReplaysUnknown = "a card that acts when exhausted (Drum of Battle) exhausted after its own play, with an enchantment that replays it, which its play may have spent";

    /// <summary>
    /// Cleanse: the card you choose from your draw pile is exhausted, your later decision: a branch per way of picking (decisions #440, #441: WaysOfPicking,
    /// Choose), every card there the simulation follows and a plain one where the pile has one, each card leaving the pile. With no pile read, only its count
    /// is kept. <paramref name="left"/> cards are picked one after another; once all are, each one's event and the take's per-card actions, the cards picked
    /// each event's card (decision #444), and a card that acts when exhausted gives its energy after its event (Drum of Battle: decision #732).
    /// </summary>
    private static IEnumerable<SimState> ExhaustChosenFromDrawPile(SimState state, int owner, TakeFromHandAction take, CardEvent? cardEvent, int left, int count,
        IReadOnlyList<SimDrawCard> picked)
    {
        var pile = state.Player(owner)?.Draw;
        if (left <= 0 || pile is not { Count: > 0 })
        {
            // Each card exhausted joins your exhaust pile's listed cards as it is there (decision #735).
            ExhaustedIntoPile(state, owner, picked, inOrder: count <= 1, every: cardEvent == CardEvent.Exhausted && picked.Count == count);
            return TakenEvents(new[] { state }, take, cardEvent, count, picked, giveActing: true, inOrder: count <= 1);
        }
        var groups = pile.Top.Select(card => new SimDrawGroup(card, Count: 1)).Concat(pile.Rest).ToList();
        var ways = WaysOfPicking(groups);
        return Choose(state, ProfileOptions(ways), (branch, option) =>
        {
            var card = ways[option];
            var simPlayer = branch.MutablePlayer(owner);
            simPlayer.Draw = pile.Rest.FindIndex(group => group.Card.Key == card.Key) is var restIndex and >= 0
                ? pile.WithoutOneOf(restIndex)
                : pile.WithoutTopAt(pile.Top.FindIndex(top => top.Key == card.Key));
            return ExhaustChosenFromDrawPile(branch, owner, take, cardEvent, left - 1, count, [..picked, card]);
        });
    }

    /// <summary>
    /// A card you pick from your discard pile goes on top of your draw pile (Wah Ki, Cosmic Indifference), so a draw after it draws that card, not a
    /// shuffle. Which card is your later decision: a branch per way of picking (decisions #437, #440: WaysOfPicking, Choose), each that card on top: every
    /// card the simulation follows there (I Am Invincible, which plays itself from there as your turn ends, among them), and a plain one where the pile
    /// holds one. None to pick: nothing moves. With no pile read, nothing (only counts would move).
    /// </summary>
    private static IEnumerable<SimState> PickDiscardOntoDrawTop(SimState state)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        if (!DrawsFromPile(state, owner)) return new[] { state };
        var pile = state.Player(owner)!.Draw!;
        if (pile.Discard.Count == 0) return new[] { state };
        // Each way of picking (decision #440): every card the simulation follows there, and a plain one where there is one.
        var options = WaysOfPicking(pile.Discard);
        return Choose(state, ProfileOptions(options), (branch, option) =>
        {
            var picked = pile.Discard.FindIndex(group => group.Card.Key == options[option].Key);
            branch.MutablePlayer(owner).Draw = pile.WithoutOneDiscarded(picked).WithTopAt(index: 0, pile.Discard[picked].Card);
            return new[] { branch };
        });
    }

    /// <summary>
    /// The card a pick takes among <paramref name="groups"/> (a pile's or a hand's cards by profile), as a choice inside a play takes one (decision #167):
    /// a plain one when there is one; else the one profile they hold, unless cards not among them may be picked too (<paramref name="othersMayBePicked"/>:
    /// they joined the hand during the play); else a card of unknown kind (SimDrawCard.Unread, <paramref name="unread"/>: drawn or taken, the branch is
    /// unknown), with no group (-1). Its index among the groups, and the card.
    /// </summary>
    private static (int Index, SimDrawCard Card) PickedProfile(IReadOnlyList<SimDrawGroup> groups, bool othersMayBePicked, string unread)
    {
        for (var i = 0; i < groups.Count; i++)
            if (groups[i].Card.Plain) return (i, groups[i].Card);
        if (groups.Count == 1 && !othersMayBePicked) return (0, groups[0].Card);
        return (-1, new SimDrawCard(unread) { Unread = unread });
    }

    /// <summary>
    /// Cards picked from your hand put on top of your draw pile (TakeFromHandAction.OntoDrawTop: Glimmer, Thinking Ahead, Photon Cut), each above the last,
    /// so a draw later in the simulation draws them, not a shuffle (their AfterCardDrawn listeners hear the card they are). Each is the pick's card among
    /// the hand's cards as the play started (<paramref name="handProfiles"/>, PickedProfile): a card that joined the hand since (<paramref name="inHand"/>
    /// more than they hold: one the play drew) may be the one picked. With no pile read, only the hand's count moved (TakeFromHand).
    /// </summary>
    private static void PutOntoDrawTop(SimState state, int owner, IReadOnlyList<SimDrawGroup> handProfiles, int inHand, int count)
    {
        if (!DrawsFromPile(state, owner)) return;
        var joined = inHand > handProfiles.Sum(group => group.Count);
        for (var i = 0; i < count; i++)
        {
            var (index, card) = PickedProfile(handProfiles, joined, UnreadHandPick);
            OnTop(state, owner, card);
            if (index >= 0) PutBack(state, card);
        }
    }

    private const string UnreadHandPick = "you choose which card of your hand goes on top of your draw pile, and the simulation follows each of them";

    /// <summary>
    /// The play's owner loses every melody they hold (MelodyCmd.LoseAll, v0.115.0: Steady Cadence's, decision #759): where each melody's plays stand now is
    /// where it was lost, in their turn counts (SimKeys.LoseMelodies).
    /// </summary>
    private static void LoseMelodies(SimState state)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        if (state.Player(owner) == null) return;
        var player = state.MutablePlayer(owner);
        player.Turn = SimKeys.LoseMelodies(player.Turn);
    }

    /// <summary>The play's turn counters on its owner (SimPlayer.Turn): all, by type, by tag.</summary>
    private static void Count(SimState state, SimCardPlay play, PlayStage stage)
    {
        if (state.Player(play.Owner) == null) return;
        var player = state.MutablePlayer(play.Owner);
        // What it's the first of this turn, the melodies it gains, and the completion of all three it's in, as it starts (the game's log knows the play
        // itself: MelodyCmd.IsFirstPlayOfMelody, AllMelodiesCompletion).
        if (stage == PlayStage.Started && ReferenceEquals(state.CurrentPlay, play))
            state.CurrentPlay = play with { FirstThisTurn = SimKeys.FirstThisTurn(player.Turn, play.Card), MelodyCompletion = SimKeys.MelodyCompletion(player.Turn, play.Card) };
        player.Turn = SimKeys.CountPlay(player.Turn, stage, play.Card.Type, play.Card.Tags);
        if (state.History.Count > 0) RecordPlay(state, play, stage);
    }

    // ------------------------------------------------------------------ attacks

    /// <summary>
    /// An attack context several damages share, made: its attack's id, no hits yet, and BeforeAttack told of it (AttackContext.CreateAsync). Its damages
    /// are RunAttack's with SimAttackCommand.SharedContext; EndAttackContext closes it (decision #890).
    /// </summary>
    private static void BeginAttackContext(BranchSet branches)
    {
        branches.Do(branch =>
        {
            branch.AttackSerial++;
            branch.CurrentAttack = branch.AttackSerial;
            branch.AttackResults = null;
            branch.CurrentHit = -1;
        });
        HookStep(branches, nameof(SimModel.BeforeAttack), (model, owner, branch) => model.BeforeAttack(branch, owner, ContextAttack(branch)));
    }

    /// <summary>
    /// The shared context's end (AttackContext.DisposeAsync): AfterAttack told of its attack, on the branches where it was made (a fight over before it
    /// made none) and still goes on (a combat hook reaches no one once the fight is ending: HookStep), then no attack under way on any.
    /// </summary>
    private static void EndAttackContext(BranchSet branches)
    {
        HookStep(branches, nameof(SimModel.AfterAttack), (model, owner, branch) => branch.CurrentAttack == 0 ? new[] { branch } : model.AfterAttack(branch, owner, ContextAttack(branch)));
        branches.Do(branch => { branch.CurrentAttack = 0; branch.AttackResults = null; });
    }

    /// <summary>The attack a context's hooks are told of: its card's owner's, ValueProp.Move, aimed at every opponent (new AttackCommand(0).FromCard(card).TargetingAllOpponents).</summary>
    private static AttackInfo ContextAttack(SimState state) =>
        new(state.CurrentAttack, state.CurrentPlay?.Owner ?? Who.You, SimProps.Move, state.CurrentPlay?.Card) { SingleTarget = Who.None };

    private static void RunAttack(BranchSet branches, AttackAction at)
    {
        // A shot with no arrow does nothing: no attack, so no hooks either.
        if (at.NeedsArrow && branches.States.All(branch => branch.ArrowAwayAt < 0)) return;
        // The hittable enemy with the least HP, picked as the attack starts (Memento Mori's MinBy over HittableEnemies), in each branch: an attack
        // at it, with no attack at all when there's no enemy to hit.
        if (at.Mode == SimPlay.Target.LeastHp)
        {
            branches.Each(branch =>
            {
                var target = LeastHp(branch);
                if (target == null) return new[] { branch };
                var aimed = new BranchSet(branch, nested: true);
                RunAttack(aimed, at with { Mode = SimPlay.Target.Single, TargetId = target.Value });
                return aimed.States;
            });
            return;
        }
        // Its hits, each branch its own when it reads them as it runs (decision #189: Fiend Fire's cards taken); none at all: no attack.
        // A count of the fight's log adds hits as the simulation goes (Finisher: decision #191).
        // A calculated hit count kept where its code works it out (Barrage's orbs: decision #669), through the game's hit-count hooks.
        int HitsOf(SimState state) => (at.HitsKept is { } kept ? KeptHits(state, at, kept) : at.HitsFrom == SimCount.Given ? at.Hits : Hooked(at, CountOf(state, at.HitsFrom, at.Hits)))
                                      + (at.HitsLogged is { } logged ? (int)logged.More(state, state.CurrentPlay?.Owner ?? Who.You) : 0);
        if (branches.States.Count == 0) return;
        // An attack of no hits (Finisher with no Attack before it, an X card at 0) runs its hooks all the same: Vigor is spent on it.
        var mostHits = branches.States.Max(HitsOf);
        // AttackCommand's loop stops once its attacker is dead (an enemy's Thorns killing them with a hit: if (Attacker.IsDead) break): a player, or
        // the Osty attacking (FromOsty) once the HP he started it with is gone.
        bool AttackerDead(SimState state) => DealerOf(state) is var attacker
            && (Who.IsPlayer(attacker) ? state.Player(attacker) is { Died: true } : state.AttackingOsty == attacker && PetHp(state, attacker) <= 0);
        bool Hits(SimState state, int hit) => hit < HitsOf(state) && !AttackerDead(state);
        var dealer = at.ByOsty ? Who.YourOsty : Who.You;
        // Only an attack command runs BeforeAttack and AfterAttack: its own (AttackCommand.Execute) or an attack context's (AttackContext.CreateAsync
        // and its disposal); an attack card's CreatureCmd.Damage outside a context is its hits alone (SimAttackCommand.None), what they dealt and
        // killed still the play's. Only Execute sets its attacker attacking (Creature.IsAttacking) and logs the attack (CreatureAttackedEntry): a
        // context does neither, on either branch (decision #768).
        var hasCommand = at.Command is SimAttackCommand.Own or SimAttackCommand.Context;
        // In a context the play's other damages share, its hits are the context's attack's next ones (BeginAttackContext made it).
        var shared = at.Command == SimAttackCommand.SharedContext;
        var executed = at.Command == SimAttackCommand.Own;
        branches.Do(branch =>
        {
            branch.AttackDealt = 0;
            branch.AttackKilled = false;
            if (!hasCommand) return;
            branch.AttackSerial++;
            branch.CurrentAttack = branch.AttackSerial;
            branch.AttackResults = null;
            if (!executed) return;
            // A player's own attack (Creature.IsAttacking): killed during it, they're put out once it's over on beta (SimEngine.AttackOver).
            if (Who.IsPlayer(DealerOf(branch))) branch.AttackingPlayer = DealerOf(branch);
            else if (Who.IsPet(DealerOf(branch)) && PetHp(branch, DealerOf(branch)) > 0) branch.AttackingOsty = DealerOf(branch);
        });
        int DealerOf(SimState state) => state.CurrentPlay?.Owner is { } playOwner ? at.ByOsty ? Who.OstyOf(playOwner) : playOwner : dealer;
        // The attack the hooks are told of, as the game's command is built: aimed at its one target alone where its Targeting set one (Mode Single,
        // Memento Mori's least-HP enemy run as that); an attack context's at every opponent, with ValueProp.Move whatever its hits deal.
        // Made once for the attack and kept while the next branch's is the same (its id, dealer, card and single target), so no listener of no branch
        // makes one (decision #770). Kept in this run of the attack alone: nothing shared between runs (decision #107).
        var inContext = at.Command == SimAttackCommand.Context;
        var props = inContext ? SimProps.Move : at.Damage.Props;
        AttackInfo? told = null;
        AttackInfo Info(SimState state)
        {
            var id = state.CurrentAttack;
            var attacker = DealerOf(state);
            var card = state.CurrentPlay?.Card;
            var single = at.Mode == SimPlay.Target.Single && !inContext ? at.TargetId >= 0 ? at.TargetId : state.CurrentPlay?.Target ?? Who.None : Who.None;
            if (told is { } kept && kept.Id == id && kept.Dealer == attacker && ReferenceEquals(kept.Card, card) && kept.SingleTarget == single) return kept;
            return told = new AttackInfo(id, attacker, props, card) { SingleTarget = single };
        }
        if (hasCommand) HookStep(branches, nameof(SimModel.BeforeAttack), (model, owner, branch) => model.BeforeAttack(branch, owner, Info(branch)));
        for (var i = 0; i < mostHits; i++)
        {
            var hit = i;
            branches.Do(branch => branch.CurrentHit = shared ? branch.CurrentHit + 1 : hit);
            switch (at.Mode)
            {
                case SimPlay.Target.Single:
                    branches.Each(branch =>
                    {
                        var target = at.TargetId >= 0 ? at.TargetId : branch.CurrentPlay?.Target ?? Who.None;
                        if (!Hits(branch, hit) || branch.Enemy(target) is not { Alive: true }) return new[] { branch };
                        return HitOnce(branch, DealerOf(branch), target, at);
                    });
                    break;
                case SimPlay.Target.All:
                    branches.Each(branch => Hits(branch, hit) ? HitAllRound(branch, rounds: 1) : new[] { branch });
                    break;
                case SimPlay.Target.Random:
                    branches.Each(branch => Hits(branch, hit) ? RandomTarget(branch, (copy, id) => HitOnce(copy, DealerOf(copy), id, at)) : new[] { branch });
                    break;
            }
        }
        // Execute logs the attack (CreatureAttackedEntry, its attacker) before AfterAttack (decision #191: Rattle and Flatten count Osty's).
        if (executed) branches.Do(branch => { if (branch.History.Count > 0) Record(branch, new HistoryEvent(HistoryKind.CreatureAttacked, DealerOf(branch))); });
        if (hasCommand) HookStep(branches, nameof(SimModel.AfterAttack), (model, owner, branch) => model.AfterAttack(branch, owner, Info(branch)));
        // AttackCommand.Execute's end: a player its own attack got killed is put out of the fight now (beta). A step only where one was.
        if (executed && branches.States.Any(branch => branch.AttackingPlayer != Who.None && branch.Player(branch.AttackingPlayer) is { Died: true })) branches.Do(AttackOver);
        // Blossom Shot: Stretch for the damage it dealt (PowerCmd.Apply<StretchPower> after the attack, inside the shot).
        if (at.StretchFromDamage)
            branches.Each(branch =>
            {
                var owner = branch.CurrentPlay?.Owner ?? Who.You;
                return branch.AttackDealt > 0 ? ApplyAndTell(branch, owner, owner, PowerId.Stretch, branch.AttackDealt, debuff: false) : new[] { branch };
            });
        if (hasCommand) branches.Do(branch => { branch.CurrentAttack = 0; branch.AttackResults = null; branch.AttackingPlayer = Who.None; branch.AttackingOsty = Who.None; });

        // One hit on every hittable enemy; with RepeatPerKill (Echoing Slash), one more round per enemy it killed.
        IEnumerable<SimState> HitAllRound(SimState state, int rounds)
        {
            if (rounds <= 0) return new[] { state };
            var ids = state.Targetable.Select(enemy => enemy.Id).ToList();
            // One CreatureCmd.Damage with every target (decision #402): each one's damage worked out and dealt in turn, then the results' hooks in
            // the same order, then the deaths together (CreatureCmd.Kill of the killed after the results loop): a death's AfterDeath (Possess
            // Strength giving your Strength back) comes after every target's hit.
            var deferred = new List<DeferredHit>();
            var dealer = DealerOf(state);
            // The damage runs from its first target to its kills: an enemy it killed waits for its end (SimState.DamagesRunning), whatever a target's
            // hit back sets off on the way (Thorns hitting you, your Inferno hitting every enemy for it).
            state.DamagesRunning++;
            var kills = 0; // the results' WasTargetKilled: not what a hook of a hit kills after (The Gambit)
            foreach (var id in ids)
                if (state.Enemy(id) is { Alive: true } && HitDamage(state, dealer, id, at, deferred).Killed) kills++;
            // The results' hooks and what they set off run before the kills. The fight is ending meanwhile if no primary enemy's HP is left and
            // nothing holds it open (CombatManager.IsEnding asks their HP: SimEngine.FightEnding), the dead ones' powers still on them till their kills.
            TellDeferred(state, deferred);
            var told = Then(DrainPending(state), branch =>
            {
                branch.DamagesRunning--;
                AllyDeaths(branch);
                return DrainPending(branch);
            });
            return Then(told, branch => HitAllRound(branch, rounds - 1 + (at.RepeatPerKill ? kills : 0)));
        }
    }

    /// <summary>
    /// The hittable enemy with the least HP (Enumerable.MinBy over CombatState.HittableEnemies, by CurrentHp): the first in the fight's order among
    /// equals, as MinBy keeps the first it meets (the order is the board's, nothing hidden); null with none to hit. One whose HP is a roll among them
    /// (decision #593) leaves which it is unknown.
    /// </summary>
    private static int? LeastHp(SimState state)
    {
        SimEnemy? least = null;
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Hittable || !enemy.Alive) continue;
            HpRollRead(state, enemy, "a pick of the enemy with the least HP reads it");
            if (least == null || enemy.Hp < least.Hp) least = enemy;
        }
        // In a projection, enemies' HP may be a range by then (decision #855): a pick the range could change isn't known.
        if (least != null && state.Forecasting && state.AnyEnemyLossNotFollowed())
        {
            var pastThePick = false;
            foreach (var enemy in state.Enemies)
            {
                if (enemy.Id == least.Id) pastThePick = true;
                else if (enemy.Hittable && enemy.Alive && LeastHpPickSplits(state, least, enemy, pickedFirst: pastThePick)) break;
            }
        }
        return least?.Id;
    }

    /// <summary>One random living enemy: a branch per possible target, the last of them <paramref name="state"/> itself (decision #498).</summary>
    private static IEnumerable<SimState> RandomTarget(SimState state, Func<SimState, int, IEnumerable<SimState>> then)
    {
        var targets = state.Targetable.Select(enemy => enemy.Id).ToList();
        if (targets.Count == 0) return new[] { state };
        if (targets.Count == 1) return then(state, targets[0]);
        var all = new List<SimState>();
        var weight = state.Weight / targets.Count;
        for (var i = 0; i < targets.Count; i++)
        {
            var branch = state.Branch(last: i == targets.Count - 1);
            branch.Weight = weight;
            all.AddRange(then(branch, targets[i]));
        }
        return all;
    }

    /// <summary>
    /// One hit of an attack on an enemy: its damage from the pipeline now (the modelled sources' terms and the captured ones), then
    /// the damage itself (SimEngine.Damage: Thorns, block, HP loss, the hooks).
    /// </summary>
    private static IEnumerable<SimState> HitOnce(SimState state, int dealer, int target, AttackAction at)
    {
        var dealt = HitDamage(state, dealer, target, at, deferred: null);
        AllyDeaths(state); // a death runs its hooks as it happens (AfterDeath: Impaled lets its arrows go, Crab Rage, Explosive)
        var hit = DrainPending(state); // what the hit set off where hooks can't branch (an arrow knocked loose: Yah, Twine)
        return at.Splash && dealt.Landed ? Then(hit, branch => SplashOnTheOthers(branch, dealer, target, dealt.Whole, at)) : hit;
    }

    /// <summary>
    /// Rain Shot, Omnislice: what the target took (<paramref name="dealt"/>: its result's TotalDamage and OverkillDamage, so what Buffer or Hard to Kill left of it) to every other hittable enemy, a damage of its own on them all once the first one
    /// is over (the code's second CreatureCmd.Damage): what the first set off, its kill's AfterDeath with it, came before, and none of it where it killed the
    /// attacker. Beta: a powered hit, only caps apply. Main (MainRule.SplashIsUnpowered): unpowered (Unpowered | Move), through every damage modifier.
    /// </summary>
    private static IEnumerable<SimState> SplashOnTheOthers(SimState state, int dealer, int target, int dealt, AttackAction at)
    {
        if (Who.IsPlayer(dealer) ? state.Player(dealer) is { Died: true } : PetHp(state, dealer) <= 0) return new[] { state };
        var unpowered = state.MainRules.HasFlag(MainRule.SplashIsUnpowered);
        var props = unpowered ? SimProps.Unpowered | SimProps.Move : at.Damage.Props;
        var card = state.CurrentPlay?.Card;
        var deferred = new List<DeferredHit>();
        state.DamagesRunning++;
        state.CurrentHit++; // the attack's next hit (AttackContext.AddHit)
        foreach (var other in state.Targetable.Where(enemy => enemy.Id != target).Select(enemy => enemy.Id).ToList())
        {
            var splash = unpowered ? ModifiedDamage(state, dealt, new DamageCtx(dealer, other, props, card, state.CurrentPlay), captured: null) : dealt;
            if (state.Enemy(other) is { Alive: true } enemy) Damage(state, enemy, splash, dealer, props, card, deferred);
        }
        TellDeferred(state, deferred);
        return Then(DrainPending(state), branch =>
        {
            branch.DamagesRunning--;
            AllyDeaths(branch);
            return DrainPending(branch);
        });
    }

    /// <summary>
    /// A kept calculated hit count's hits (AttackAction.HitsKept, decision #669): its CalculationBase plus the part the play kept where its code works it
    /// out, through the game's hit-count hooks taken on the board (HitsWithHooks; one past them adds the last one's change); the board's hits where
    /// nothing was kept.
    /// </summary>
    private static int KeptHits(SimState state, AttackAction at, string kept)
    {
        if (!state.PlayTests.Has(KeptAmountKey + kept)) return at.Hits;
        return Hooked(at, Math.Max(0, at.HitsBase + state.PlayTests[KeptAmountKey + kept]));
    }

    /// <summary>A hit count read as the play runs, through the game's hit-count hooks taken on the board for each count (HitsWithHooks); as it is where none were.</summary>
    private static int Hooked(AttackAction at, int raw)
    {
        var hooked = at.HitsWithHooks;
        if (hooked is not { Count: > 0 }) return raw;
        return raw < hooked.Count ? hooked[raw] : raw + hooked[^1] - (hooked.Count - 1);
    }

    /// <summary>
    /// A hit's base damage on its target: a calculated value on a count the simulator keeps (DamageSpec.Multiplied, decision #662) as the hit lands
    /// (its CalculationBase plus each one's extra), else the board's (or the given) number. The target's power is asked of the hit's single target:
    /// an attack on several targets at once calculates with none (AttackCommand: Calculate(singleTarget), null unless one target is left), so 0.
    /// A count that can't be told now keeps the board's number.
    /// </summary>
    private static decimal CalculatedBase(SimState state, AttackAction at, int target)
    {
        var spec = at.Damage;
        var multiplied = spec.Multiplied;
        if (multiplied == null) return spec.BaseFor(target);
        int? count;
        if (multiplied.Count.Counted is SimCounted.TargetPower or SimCounted.TargetDebuffs)
        {
            var single = at.Mode != SimPlay.Target.All || state.Targetable.Count() == 1;
            var hit = single ? state.Enemy(target) : null;
            count = hit is not { Alive: true } ? 0
                : multiplied.Count.Counted == SimCounted.TargetDebuffs ? LastingDebuffs(state, hit) // Rend (decision #668)
                : multiplied.Count.Power is { } power ? hit.Powers[power] : 0;
        }
        else count = CountOf(state, multiplied.Count, state.CurrentPlay?.Owner ?? Who.You, monster: Who.None);
        return count is { } now ? spec.Base + multiplied.Of(now) : spec.BaseFor(target);
    }

    /// <summary>
    /// One hit's damage on its target, worked out now and dealt (its result given back; not Landed where it had no target); its results' hooks wait in <paramref name="deferred"/> when it's one
    /// target among several of one damage (decision #402), and its deaths are the caller's.
    /// </summary>
    private static DealtDamage HitDamage(SimState state, int dealer, int target, AttackAction at, List<DeferredHit>? deferred)
    {
        if (at.NeedsArrow && state.ArrowAwayAt < 0) return default;
        var spec = at.Damage;
        var card = state.CurrentPlay?.Card;
        var ctx = new DamageCtx(dealer, target, spec.Props, card, state.CurrentPlay);
        // A replay's damage has what the card gained from its plays before it (decision #160), and from the card plays before this one (decision #609).
        var baseDamage = CalculatedBase(state, at, target) + spec.GrowsEachPlay * (state.CurrentPlay?.PlayIndex ?? 0) + (spec.GrowsEachPlay != 0 ? GrownBy(state) : 0m)
            + (spec.Logged?.More(state, state.CurrentPlay?.Owner ?? Who.You) ?? 0m); // a calculated value on the fight's log (decision #191)
        var terms = spec.TermsFor(target);
        if (spec.EnchantFirstPlayOnly && state.CurrentPlay?.PlayIndex > 0) terms = WithoutEnchantment(terms);
        var amount = spec.Fixed ? Math.Max(0, (int)baseDamage) : ModifiedDamage(state, baseDamage, ctx, terms);
        // The first hit on each enemy, for the damage-formula audit (not after Mighty Wings gave Strength mid-attack: the preview
        // can't know that).
        if (card != null && !at.ByOsty && !state.FirstHits.ContainsKey(target) && !state.Fired.Has(RelicId.MightyWings.Name)) state.FirstHits = state.FirstHits.Add(target, amount);
        var enemy = state.Enemy(target);
        if (enemy is not { Alive: true }) return default;
        // What the attack dealt is its own hits' results (AttackCommand.Results): not another damage their hooks dealt on the way.
        var before = state.AttackDealt;
        var dealt = DamageResult(state, enemy, amount, dealer, spec.Props, card, deferred);
        state.AttackDealt = before + dealt.Whole;
        // The hit killed its target (its DamageResult's WasTargetKilled, a revive after it included): SimTest.AttackKilled.
        if (dealt.Killed) state.AttackKilled = true;
        return dealt;
    }

    /// <summary>The terms without the card's enchantment: it turned itself off after the play before (Vigorous).</summary>
    private static CapturedTerms WithoutEnchantment(CapturedTerms terms) => terms with { EnchantAdd = 0m, EnchantMul = 1m };

    // ------------------------------------------------------------------ block, powers, HP

    private static void RunBlock(BranchSet branches, GainBlockAction gainBlockAction)
    {
        // Its gains, each branch its own when it reads them as it runs (decision #189).
        for (var i = 0; i < MostOf(branches, gainBlockAction.TimesFrom, gainBlockAction.Times); i++)
        {
            var gain = i;
            branches.Each(branch => gain < CountOf(branch, gainBlockAction.TimesFrom, gainBlockAction.Times) ? BlockOnce(branch, gainBlockAction) : new[] { branch });
        }
    }

    /// <summary>
    /// One block gain of the action (CreatureCmd.GainBlock, its hooks in SimPipelines): the block pipeline (ModifyBlock), then
    /// AfterModifyingBlockAmount for the sources that changed the amount, then the gain and every listener's AfterBlockGained (SimEngine.GainBlock).
    /// </summary>
    internal static IEnumerable<SimState> BlockOnce(SimState state, GainBlockAction gainBlockAction)
    {
        // CreatureCmd.GainBlock gives back 0 where nothing lands (the fight ending, its gainer dead), else the amount worked out (decision #567).
        if (gainBlockAction.KeepsAmount) state.PlayTests = state.PlayTests.With(BlockGainedKey, 0);
        if (!state.TakesPart(gainBlockAction.To)) return new[] { state };
        var mods = gainBlockAction.Fixed ? null : new List<(SimModel Model, int Owner)>();
        // A replay's block has what the card gained from its plays before it (decision #160), and from the card plays before this one (decision #609).
        var baseBlock = gainBlockAction.Base + BlockBaseNow(state, gainBlockAction) + gainBlockAction.GrowsEachPlay * (state.CurrentPlay?.PlayIndex ?? 0)
            + (gainBlockAction.GrowsEachPlay != 0 ? GrownBy(state) : 0m);
        var blockTerms = gainBlockAction.Captured;
        if (blockTerms != null && gainBlockAction.EnchantFirstPlayOnly && state.CurrentPlay?.PlayIndex > 0) blockTerms = WithoutEnchantment(blockTerms);
        var amount = gainBlockAction.Fixed ? Math.Max(0, (int)baseBlock)
            : CalcBlock(state, baseBlock, new BlockCtx(gainBlockAction.To, gainBlockAction.Props, state.CurrentPlay?.Card, state.CurrentPlay), blockTerms, mods);
        // Before the gain (CreatureCmd.GainBlock): what changed the amount hears it first, then the block lands.
        if (mods != null && amount > 0) foreach (var (model, listenerOwner) in mods) model.AfterModifyingBlockAmount(state, listenerOwner, amount, state.CurrentPlay);
        if (gainBlockAction.KeepsAmount && !FightOver(state)) state.PlayTests = state.PlayTests.With(BlockGainedKey, amount);
        // The gain in the fight's log (CombatHistory.BlockGained, after Creature.GainBlockInternal, before Hook.AfterBlockGained): who gained it, its props,
        // its card play (Unmovable's question, decision #457). A card play's block step is the one block gain the ledger's questions count
        // (HistoryWhose.OwnersPlay).
        HistoryEvent? logged = amount > 0 && state.History.Count > 0
            ? new HistoryEvent(HistoryKind.BlockGained, gainBlockAction.To)
            {
                Details = gainBlockAction.Props.IsCardOrMonsterMove() ? HistoryDetail.CardOrMove : HistoryDetail.None, PlayOwner = state.CurrentPlay?.Owner,
            }
            : null;
        // The gain, then every listener's AfterBlockGained (Juggernaut's hit, decision #559) with its card play's card.
        return GainBlock(state, amount, state.EndOfTurnNow && gainBlockAction.To == Who.You && state.Log ? (state.CurrentPlay is { } current ? CardTitle(state, current.Card.Name) : "block") : null, gainBlockAction.To,
            state.CurrentPlay?.Card, logged);
    }

    /// <summary>
    /// What a block gain's amount reads as it runs (SimBlockBase): the play's last attack's dealt damage (Fisticuffs), the gainer's block
    /// (Entrench), the play's target's block times its multiplier (Mimic), the card's owner's block times its multiplier (Demonic Shield), a power summed
    /// over the living enemies times its multiplier (Mirage's Poison: decision #661), what the play kept where its code stored it (Sacrifice's: decision
    /// #663), a kept count times its multiplier (Stack's discard pile: decision #733); 0 for an amount given whole.
    /// </summary>
    private static decimal BlockBaseNow(SimState state, GainBlockAction gainBlockAction)
    {
        switch (gainBlockAction.BaseFrom)
        {
            case SimBlockBase.AttackDealt:
                return state.AttackDealt;
            case SimBlockBase.OwnBlock:
                return state.Player(gainBlockAction.To)?.Block ?? 0;
            case SimBlockBase.TargetBlock:
                var target = state.CurrentPlay?.Target ?? Who.None;
                var block = state.Player(target)?.Block ?? (target >= 0 ? state.Enemy(target)?.Block ?? 0 : 0);
                return gainBlockAction.PerBlock * block;
            case SimBlockBase.OwnerBlock:
                return gainBlockAction.PerBlock * (state.Player(state.CurrentPlay?.Owner ?? Who.You)?.Block ?? 0);
            // The play's owner's opponents: the living enemies.
            case SimBlockBase.EnemiesPower when gainBlockAction.SummedPower is { } summed:
                return gainBlockAction.PerBlock * OpponentsPowerAmount(state, state.CurrentPlay?.Owner ?? Who.You, summed);
            // What the play kept where its code stored it (Sacrifice's, before Osty's kill: decision #663).
            case SimBlockBase.Kept when gainBlockAction.KeptValue is { } kept:
                return state.PlayTests.Has(KeptAmountKey + kept) ? state.PlayTests[KeptAmountKey + kept] : 0;
            // A calculated block's count as the gain runs (Stack's discard pile: decision #733); the board's part where it can't be told.
            case SimBlockBase.Counted when gainBlockAction.Multiplied is { } multiplied:
                return CountOf(state, multiplied.Count, state.CurrentPlay?.Owner ?? Who.You, monster: Who.None) is { } count
                    ? multiplied.Of(count) : gainBlockAction.CountedAtBoard;
            default:
                return 0;
        }
    }

    /// <summary>
    /// PowerCmd.Apply: the amount through ModifyPowerAmountGiven (Snecko Skull...), then ModifyPowerAmountReceived (Artifact takes a debuff, a
    /// charge each), else the power goes on (poison into the enemy's poison).
    /// </summary>
    internal static bool ApplyPower(SimState state, int applier, int target, PowerId power, int amount, bool debuff) =>
        ApplyPower(state, applier, target, power, amount, debuff, out _);

    /// <summary>
    /// Hook.ModifyPowerAmountGiven (PowerCmd.Apply): every listener's additive term on the amount so far (Snecko Skull's Poison), then every
    /// listener's multiplicative one (Unsettling Lamp's doubling), then Hook.AfterModifyingPowerAmountGiven told to each that changed it, in the
    /// listeners' order (their flash). The amount given.
    /// </summary>
    internal static int AmountGiven(SimState state, int applier, int target, PowerId power, int amount, bool debuff)
    {
        var listeners = Listeners(state);
        HashSet<(SimModel Model, int Owner)>? modifiers = null;
        foreach (var (model, owner) in listeners)
        {
            var term = model.ModifyPowerAmountGivenAdditive(state, owner, power, amount, applier, target, debuff);
            if (term == 0) continue;
            amount += term;
            (modifiers ??= new()).Add((model, owner));
        }
        foreach (var (model, owner) in listeners)
        {
            var factor = model.ModifyPowerAmountGivenMultiplicative(state, owner, power, amount, applier, target, debuff);
            if (factor != 1m)
            {
                amount = (int)(amount * factor);
                (modifiers ??= new()).Add((model, owner));
            }
            amount = model.ModifyPowerAmountGiven(state, owner, power, amount, applier, target, debuff);
        }
        if (modifiers != null)
            foreach (var (model, owner) in listeners)
                if (modifiers.Contains((model, owner))) model.AfterModifyingPowerAmountGiven(state, owner, power);
        return amount;
    }

    /// <summary>
    /// Hook.ModifyPowerAmountReceived (PowerCmd.Apply and ModifyAmount, after the amount given): every listener's TryModifyPowerAmountReceived in
    /// turn on the amount so far, the amount each that answers true leaves (Ruined Helmet's doubled first Strength; Artifact's 0 for a shown
    /// debuff on its owner, read from its code: decision #331), then Hook.AfterModifyingPowerAmountReceived told to each of those, in the
    /// listeners' order (Artifact's Decrement of itself). The amount received. <paramref name="powerTarget"/>: the power's own Target
    /// (PowerModel.Target, what its IsVisible asks): Who.None for none (every power the simulator lands: one made with its Target set first is a
    /// gap of its step), null where it isn't known.
    /// </summary>
    internal static int AmountReceived(SimState state, int applier, int target, PowerId power, int amount, bool debuff, int? powerTarget = Who.None)
    {
        var listeners = Listeners(state);
        List<(SimModel Model, int Owner)>? modifiers = null;
        foreach (var (model, owner) in listeners)
        {
            if (!model.TryModifyPowerAmountReceived(state, owner, power, amount, applier, target, debuff, powerTarget, out var modified)) continue;
            amount = modified;
            (modifiers ??= new()).Add((model, owner));
        }
        if (modifiers != null)
            foreach (var (model, owner) in modifiers) model.AfterModifyingPowerAmountReceived(state, owner, power);
        return amount;
    }

    /// <summary>
    /// What a temporary power itself lands with (PowerCmd.Apply of it, whose BeforeApplied then applies its stat): the received passes asked of it by its own
    /// class, so one that's about the stat alone (Ruined Helmet's doubled Strength) isn't in what it holds, and what it gives back as the turn ends is less than
    /// what landed. Nothing is told: the stat's own passes (<see cref="AmountReceived"/>) are the ones that run, for both.
    /// </summary>
    private static int AmountReceivedAs(SimState state, int applier, int target, PowerId temporary, int amount, bool debuff)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.TryModifyPowerAmountReceived(state, owner, temporary, amount, applier, target, debuff, powerTarget: Who.None, out var modified)) amount = modified;
        return amount;
    }

    /// <summary>
    /// PowerCmd.Apply, as <see cref="ApplyPower(SimState, int, int, PowerId, int, bool)"/>, giving the amount that landed (<paramref name="landed"/>:
    /// after ModifyPowerAmountGiven and the players' scaling, what Hook.AfterPowerAmountChanged is told). A new one on an enemy in a fight of more
    /// than one player is scaled for the players (PowerModel.GetScaledAmountForMultiplayer, read from its code: SimModels.ScaledForPlayers); more
    /// of one already there isn't (PowerCmd.ModifyAmount). One already there that the change leaves at 0 (or below, for a power that can't go below
    /// 0) goes (PowerModel.ShouldRemoveDueToAmount, its AllowNegative read from its code).
    /// </summary>
    internal static bool ApplyPower(SimState state, int applier, int target, PowerId power, int amount, bool debuff, out int landed) =>
        ApplyPower(state, applier, target, power, amount, debuff, out landed, cardSource: 0);

    /// <summary>
    /// PowerCmd.Apply, as <see cref="ApplyPower(SimState, int, int, PowerId, int, bool, out int)"/>, with the card the application names as its cardSource
    /// (decision #494: <paramref name="cardSource"/>, its card play's identity, 0 for none): a card's own step names its card (and a temporary power's
    /// inner application, which the simulator lands as the step's, passes it on); every model's hook names none (the game's hooks pass null). The amount's
    /// hooks (BeforePowerAmountChanged, ModifyPowerAmountGiven's passes) read it (SimState.PowerCardSource). <paramref name="temporary"/>: the
    /// temporary power (ITemporaryPower) this is the stat of, landed as the stat its BeforeApplied gives (decision #496: <see cref="KeepTemporary"/>).
    /// </summary>
    internal static bool ApplyPower(SimState state, int applier, int target, PowerId power, int amount, bool debuff, out int landed, int cardSource, PowerId? temporary = null)
    {
        landed = 0;
        // PowerCmd.Apply returns at its start once the fight is ending (CombatManager.IsEnding, both overloads): a death's hook applying a power as the last
        // enemy dies applies nothing (Possess Strength giving back what it took, as The Lost dies the last: the owner's Fool run, 2026-12-08).
        if (amount == 0 || FightEnding(state)) return false;
        // Creature.CanReceivePowers: every listener's ShouldAllowHitting of the target (Die For You and Wuppy's Loyalty, read from their code: a
        // dead creature receives none, as a pet killed by the hit Monarch's Gaze is told of).
        if (!CanReceivePowers(state, target)) return false;
        var outerCardSource = state.PowerCardSource;
        state.PowerCardSource = cardSource;
        // Hook.BeforePowerAmountChanged, before the amount's passes: every listener (a new instance isn't on its target yet, so it isn't told of itself).
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.BeforePowerAmountChanged))) model.BeforePowerAmountChanged(state, owner, power, amount, target, applier);
        amount = AmountGiven(state, applier, target, power, amount, debuff);
        state.PowerCardSource = outerCardSource;
        var kept = temporary is { } ownPower ? AmountReceivedAs(state, applier, target, ownPower, amount, debuff) : 0;
        amount = AmountReceived(state, applier, target, power, amount, debuff);
        if (amount == 0) return false;
        var powers = PowersOf(state, target);
        if (Who.IsEnemy(target) && state.Teammates.Count > 0 && !powers.Has(power))
        {
            amount = SimModels.ScaledForPlayers(state, power, amount);
            if (amount == 0) return false;
        }
        landed = amount;
        // The game's log has it now (PowerReceivedEntry: the power, who applied it), before its hooks (decision #191), and the run's too (decision #859).
        if (state.History.Count > 0) Record(state, new HistoryEvent(HistoryKind.PowerReceived, applier) { Power = power });
        state.LogPowerLanded(power.Name);
        var had = powers.Has(power);
        var powerModel = SimModels.Get(power.Name);
        var after = powers.Add(power, amount);
        // More of one already there (PowerCmd.ModifyAmount; a power kept in copies changes a copy, never the whole): gone once
        // ShouldRemoveDueToAmount says so.
        var gone = had && powerModel is not ReadModel { HasCopies: true } && powerModel?.Instanced != true && (SimModels.AllowsNegative(power) ? after[power] == 0 : after[power] <= 0);
        var left = after[power];
        var goneData = after.DataOf(power);
        if (gone) after = after.Without(power);
        SetPowers(state, target, after);
        if (temporary is { } landedAsStat) KeepTemporary(state, target, landedAsStat, kept);
        // A power in the orbs' value pipeline (Focus: its ModifyOrbValue, read from its code) changed on a player: the game's orb values read it live
        // (OrbModel.PassiveVal through Hook.ModifyOrbValue), so that player's orbs are worked out again (decision #620: a temporary Focus landed, or
        // given back as its turn ends; decision #631: plain Focus too).
        OrbValuesFollow(state, target, powerModel);
        if (!had) NewInstanceTickSkip(state, target, power);
        // Gone, it's PowerCmd.Remove's: its AfterRemoved, told as it goes (the game tells Hook.AfterPowerAmountChanged's listeners first; no read
        // power's AfterRemoved changes what one of them reads: TRACKER, the power removals' order).
        if (gone) TellRemoved(state, target, power, left, goneData);
        // A power whose hooks a game update made unreadable lands where nothing follows what it does: unknown (decision #92).
        if (powerModel == null && SimModels.UnreadReason(power.Name) is { } unread) state.Unmodelled ??= unread;
        // A read power whose code asks who applied it (base.Applier) keeps its applier as its Data, as the adapter reads it (decision #195).
        if (!had && powerModel is ReadModel { UsesApplier: true }) SetPowers(state, target, PowersOf(state, target).With(power, PowersOf(state, target)[power], DataCreature.Of(applier)));
        // A read power lands as the game's PowerCmd.Apply lands it: a new instance starts its own state afresh, a power kept in copies gets a copy
        // of its own or more of its applier's (decision #195), and a new instance (or copy) runs its AfterApplied.
        if (powerModel is ReadModel read)
        {
            var copy = read.Land(state, target, applier, amount, had);
            // Its BeforeApplied on its fresh state (PowerCmd.Apply: the new instance's own, before it's on), then its AfterApplied.
            if (!had) read.BeforeApplied(state, target, applier, amount);
            else if (copy > 0 && read.Runs(HookName.BeforeApplied)) state.Unmodelled ??= $"{power.Name}'s BeforeApplied on a copy of its own isn't run";
            if (!had || copy > 0) read.AfterApplied(state, target, applier, amount, copy);
            // One that gives its owner's cards Retain (decision #709: Phantom Blades) reaches the cards in their hand from now on.
            if (!had && read.GivesRetain && state.Player(target) != null) RetainWholeHand(state, target);
            return true;
        }
        // Each copy of an instanced power is applied on its own (a second Intercept on a covered teammate: a Covered of its own).
        if (!had || powerModel is { Instanced: true }) powerModel?.AfterApplied(state, target, applier, amount);
        return true;
    }

    /// <summary>
    /// A temporary stat power (TemporaryStrengthPower, TemporaryDexterityPower, TemporaryFocusPower...: read from its BeforeApplied, decision #620) landed as the stat its BeforeApplied
    /// gives (PowerCmd.Apply of the stat, Sign × its amount; more of it, the stat by the more: its AfterPowerAmountChanged): the power itself goes on
    /// its creature too, by the amount it landed with itself (<paramref name="kept"/>, the stat's sign taken off: AmountReceivedAs; neither class scales for
    /// the players), so its own AfterSideTurnEnd gives that much of the stat back as its owner's side's turn ends (decision #496), and a removal by class (Plow's) finds it. Its landing isn't told again:
    /// the stat's was (no listener tells the two apart but by class: Sleight of Flesh's skips a temporary power). A class whose code a game update
    /// made unreadable leaves what follows unknown, as any power's.
    /// </summary>
    private static void KeepTemporary(SimState state, int target, PowerId temporary, int kept)
    {
        SetPowers(state, target, PowersOf(state, target).Add(temporary, Math.Abs(kept)));
        if (SimModels.Get(temporary.Name) == null && SimModels.UnreadReason(temporary.Name) is { } unread) state.Unmodelled ??= unread;
    }

    /// <summary>
    /// A new instance's SkipNextDurationTick, as PowerCmd.Apply sets it: a debuff landing new on a creature of the players' side during the enemies'
    /// turn (on main's code, on any turn: MainRule.DebuffSkipsTickOnAnyTurn) skips its next PowerCmd.TickDownDuration; any other new instance starts
    /// without the skip (a new PowerModel's). A debuff by its class (power.Type == PowerType.Debuff: SimModels.IsDebuffClass), not by its amount
    /// (decision #495: a Strength loss on you is no debuff there).
    /// </summary>
    private static void NewInstanceTickSkip(SimState state, int target, PowerId power)
    {
        var key = SimKeys.Owned(power.Name, target);
        var skips = SimModels.IsDebuffClass(power) && !Who.IsEnemy(target) && (state.EnemiesSideNow || (state.MainRules & MainRule.DebuffSkipsTickOnAnyTurn) != 0);
        if (skips) state.TickSkips = state.TickSkips.With(key, amount: 1);
        else if (state.TickSkips.Count > 0) state.TickSkips = state.TickSkips.Without(key);
    }

    /// <summary>
    /// PowerCmd.TickDownDuration's skip: the creature's power has SkipNextDurationTick set (SimState.TickSkips), so this tick is spent on it (the
    /// flag cleared) and the power stays as it is. False: no skip, the power ticks down.
    /// </summary>
    internal static bool SpendsTickSkip(SimState state, int creature, PowerId power)
    {
        if (state.TickSkips.Count == 0) return false;
        var key = SimKeys.Owned(power.Name, creature);
        if (!state.TickSkips.Has(key)) return false;
        state.TickSkips = state.TickSkips.Without(key);
        return true;
    }

    /// <summary>Creature.CanReceivePowers: no listener's Hook.ShouldAllowHitting says no for the creature.</summary>
    internal static bool CanReceivePowers(SimState state, int creature)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldAllowHitting)) && !model.ShouldAllowHitting(state, owner, creature)) return false;
        return true;
    }

    /// <summary>
    /// An application's amount as it lands: its own, the applier's amount of the power (Cho Ki), the target's (Molten Fist), or the play's
    /// target's amount of another power (Dominate: its Vulnerable), what the play's last attack dealt (Blight Strike), what its last kept block
    /// gain came to (Dodge and Roll), the applier's block (Prolong), or a block worked out through the block pipeline (Glitterstream).
    /// </summary>
    private static int AmountOf(SimState state, ApplyPowerAction apply, int applier, int target) =>
        apply.FromAttackDealt ? state.AttackDealt
        : apply.FromBlockGained ? state.PlayTests[BlockGainedKey]
        : apply.FromOwnBlock ? state.Player(applier)?.Block ?? 0
        // Hook.ModifyBlock with the card as its source: the enchantment's and every listener's terms, nothing told (no AfterModifyingBlockAmount).
        : apply.BlockOf is { } block ? CalcBlock(state, block.Base, new BlockCtx(applier, block.Props, state.CurrentPlay?.Card, state.CurrentPlay), block.Captured)
        : apply.CopiesOwn ? PowerOn(state, applier, apply.Power)
        : apply.CopiesTarget ? PowerOn(state, target, apply.Power)
        : apply.TargetsAmountOf is { } other ? (state.CurrentPlay?.Target ?? Who.None) is var aimedAt && state.Enemy(aimedAt) is { Alive: true } aimedEnemy
            ? PowerOn(state, aimedEnemy.Id, other) : 0
        : apply.Multiplied is { Count.Power: { } counted } multiplied ? (int)(apply.Amount + multiplied.Of(PowerOn(state, target, counted)))
        : apply.Amount;

    /// <summary>
    /// PowerCmd.Apply as a power's or relic's hook runs it: the power lands (ApplyPower), then the listeners hear it (AfterPowerApplied: the
    /// game's Hook.AfterPowerAmountChanged), as a card's application is heard (Shroud's block on Doom you apply, Sleight of Flesh's damage on a
    /// debuff you land).
    /// </summary>
    internal static IEnumerable<SimState> ApplyAndTell(SimState state, int applier, int target, PowerId power, int amount, bool debuff, PowerId? temporary = null) =>
        ApplyPower(state, applier, target, power, amount, debuff, out var landed, cardSource: 0, temporary) ? Tell(state, power, landed, applier, target, debuff) : new[] { state };

    /// <summary>
    /// PowerCmd.Apply of a power on a random hittable enemy (a hook's Rng.CombatTargets.NextItem(HittableEnemies): Countdown's Doom, decision #646): a
    /// branch per target, each its share of the chance, never the roll (RandomTarget); none to hit, nothing.
    /// </summary>
    internal static IEnumerable<SimState> ApplyRandomAndTell(SimState state, int applier, PowerId power, int amount, bool debuff, PowerId? temporary = null) =>
        RandomTarget(state, (branch, target) => ApplyAndTell(branch, applier, target, power, amount, debuff, temporary));

    /// <summary>
    /// PowerCmd.Apply where hooks can't branch (a hook inside a hit or a death: Hand Drill's Vulnerable as it breaks block): the power lands now,
    /// and its listeners hear it once the hit or the action is over (DrainPending), as a card event raised there runs then (Raise): a listener's
    /// draw (Vicious) can't branch inside the hit.
    /// </summary>
    internal static void ApplyInHit(SimState state, int applier, int target, PowerId power, int amount, bool debuff, PowerId? temporary = null)
    {
        if (ApplyPower(state, applier, target, power, amount, debuff, out var landed, cardSource: 0, temporary)) state.Pending = state.Pending.Add(new PendingPower(power, landed, applier, target, debuff));
    }

    /// <summary>
    /// The cardSource a card's own power application names (decision #494): the card played, as its card play's identity (the card's OnPlay, its
    /// enchantment's and its affliction's commands pass it: PowerCmd.Apply(..., this), Inky's base.Card); 0 outside a card play.
    /// </summary>
    private static int CardSourceOf(SimState state) => state.CurrentPlay?.Serial ?? 0;

    /// <summary>A power that landed, told to every AfterPowerApplied listener (the game's Hook.AfterPowerAmountChanged).</summary>
    internal static IEnumerable<SimState> Tell(SimState state, PowerId power, int amount, int applier, int target, bool debuff) =>
        Hook(state, nameof(SimModel.AfterPowerApplied), (model, owner, branch) => model.AfterPowerApplied(branch, owner, power, amount, applier, target, debuff));

    /// <summary>
    /// A card play's application lands as a debuff at the amount given, on whoever it lands (PowerModel.GetTypeForAmount, what PowerCmd's listeners
    /// test: Sleight of Flesh's power.GetTypeForAmount(amount), Artifact's, Unsettling Lamp's): its class's type (ApplyPowerAction.Debuff) for 0 or
    /// more; below 0, a counter that can go below 0 is a debuff (a Strength or Dexterity loss on you) and a debuff that can't is a buff
    /// (SimModels.IsDebuffAt). A debuff on you is one as on an enemy (decision #495).
    /// </summary>
    private static bool LandsAsDebuff(ApplyPowerAction applyPowerAction, int given) =>
        given >= 0 ? applyPowerAction.Debuff : SimModels.IsDebuffAt(applyPowerAction.Power, given);

    /// <summary>The power on each creature it reaches, then AfterPowerApplied for each that landed (Artifact took none of it).</summary>
    private static void RunApplyPower(BranchSet branches, ApplyPowerAction applyPowerAction)
    {
        IEnumerable<SimState> Apply(SimState state, int applier, int target)
        {
            var given = AmountOf(state, applyPowerAction, applier, target);
            var debuff = LandsAsDebuff(applyPowerAction, given);
            return ApplyPower(state, applier, target, applyPowerAction.Power, given, debuff, out var landed, CardSourceOf(state), applyPowerAction.Temporary)
                ? Hook(state, nameof(SimModel.AfterPowerApplied), (model, owner, branch) => model.AfterPowerApplied(branch, owner, applyPowerAction.Power, landed, applier, target, debuff)) : new[] { state };
        }
        if (applyPowerAction.To == ApplyPowerAction.Where.RandomEnemy)
        {
            // Each application to a random hittable enemy: a branch per target, one step each (the branch budget holds).
            for (var i = 0; i < applyPowerAction.Times; i++) branches.Each(branch => RandomTarget(branch, (copy, id) => Apply(copy, branch.CurrentPlay?.Owner ?? Who.You, id)));
            return;
        }
        branches.Each(branch => ApplyPowerOf(branch, applyPowerAction));
    }

    /// <summary>
    /// A card play's application (an ApplyPowerAction that isn't on a random enemy) on one branch: the power on each creature it reaches, then
    /// AfterPowerApplied for each that landed. A read enchantment's PowerCmd.Apply runs it too (ReadModel: its card's application).
    /// </summary>
    internal static IEnumerable<SimState> ApplyPowerOf(SimState branch, ApplyPowerAction applyPowerAction)
    {
        IEnumerable<SimState> Apply(SimState state, int applier, int target)
        {
            var given = AmountOf(state, applyPowerAction, applier, target);
            var debuff = LandsAsDebuff(applyPowerAction, given);
            if (!ApplyPower(state, applier, target, applyPowerAction.Power, given, debuff, out var landed, CardSourceOf(state), applyPowerAction.Temporary)) return new[] { state };
            var told = Hook(state, nameof(SimModel.AfterPowerApplied), (model, owner, copy) => model.AfterPowerApplied(copy, owner, applyPowerAction.Power, landed, applier, target, debuff));
            // The new copy aimed at a player once it's there (decision #322: Imitation Learning's PlayerTarget, set after its PowerCmd.Apply).
            var aim = applyPowerAction.AimedAt;
            if (aim == null) return told;
            return told.Select(copy =>
            {
                if (AimedPlayerOf(copy, aim.Value) is var player && player != Who.None) AimNewCopy(copy, target, applyPowerAction.Power, player, landed);
                return copy;
            }).ToList();
        }
        var applier = applyPowerAction.Applier ?? branch.CurrentPlay?.Owner ?? Who.You;
        var targets = applyPowerAction.To switch
        {
            // The play's target: a living enemy, or a teammate (Ignition, Covered); aimed at no one, no one (never you: Who.None).
            ApplyPowerAction.Where.Target => branch.CurrentPlay?.Target is { } aimed && (Who.KindOf(aimed) == CreatureKind.Teammate || branch.Enemy(aimed) is { Alive: true }) ? new List<int> { aimed } : new List<int>(),
            ApplyPowerAction.Where.AllEnemies => branch.Targetable.Select(enemy => enemy.Id).ToList(),
            ApplyPowerAction.Where.You => new List<int> { branch.CurrentPlay?.Owner ?? Who.You },
            _ => new List<int> { applyPowerAction.Creature },
        };
        IEnumerable<SimState> states = new[] { branch };
        foreach (var target in targets)
        {
            var aimedAt = target;
            states = Then(states, copy => Apply(copy, applier, aimedAt));
        }
        return states;
    }

    /// <summary>Where a play keeps a debuff it took from its target (SimState.PlayTests: the power's name after it, its amount).</summary>
    private const string KeptDebuffKey = "kept debuff:";
    private const string KeptAmountKey = "kept amount:";

    /// <summary>
    /// KeepAmountAction: a calculated value's multiplier part worked out where the card's code stores it (its count times Per, the board's where the count
    /// can't be told), kept for the play under its value's name for the step that uses it after a command changed what it counts (decision #663:
    /// Sacrifice's block, worked out before Osty's kill).
    /// </summary>
    private static void KeepAmount(SimState state, KeepAmountAction keep)
    {
        var count = CountOf(state, keep.Multiplied.Count, state.CurrentPlay?.Owner ?? Who.You, monster: Who.None);
        var part = count is { } now ? keep.Multiplied.Of(now) : keep.AtBoard;
        state.PlayTests = state.PlayTests.With(KeptAmountKey + keep.Value, (int)part);
    }

    /// <summary>
    /// KeepTargetDebuffsAction: each power on the play's target whose amount is a debuff (SimModels.IsDebuffAt: Misery's TypeForCurrentAmount
    /// test), in the target's order, with its amount, kept for the play. None with no enemy targeted. A temporary debuff there (ITemporaryPower: a
    /// temporary Strength, Dexterity or Focus loss, a debuff by its class's own IsPositive, decision #670) is kept too, and then, as Misery's code
    /// does (decision #672), each temporary one's amount is added to its stat's kept amount where its stat is kept (debuffAmounts[InternallyAppliedPower]
    /// += amount: Strength -6 and Piercing Wail 6 keep Strength at 0, spread as nothing). One whose stat isn't read is unknown.
    /// </summary>
    private static void KeepTargetDebuffs(SimState state)
    {
        if (state.CurrentPlay == null) return;
        var target = state.CurrentPlay.Target;
        if (!Who.IsEnemy(target) || state.Enemy(target) is null) return;
        var temporaries = false;
        foreach (var entry in PowersOf(state, target).Items)
        {
            if (entry.Amount == 0 || !SimModels.IsDebuffAt(entry.Name, entry.Amount)) continue;
            if (SimModels.IsTemporary(entry.Name))
            {
                if (SimModels.AppliesInside(entry.Name) == null)
                {
                    state.Unmodelled ??= $"{state.CurrentPlay.Card.Name} spreads a temporary debuff whose stat isn't read ({entry.Name.Name})";
                    continue;
                }
                temporaries = true;
            }
            state.PlayTests = state.PlayTests.With(KeptDebuffKey + entry.Name.Name, entry.Amount);
        }
        if (!temporaries) return;
        // The fold, after every debuff is kept (its own loop over the kept ones, in their order): a temporary one's amount onto its stat's, where kept.
        foreach (var entry in PowersOf(state, target).Items)
        {
            if (!SimModels.IsTemporary(entry.Name)) continue;
            var stat = SimModels.AppliesInside(entry.Name);
            if (stat == null || !state.PlayTests.Has(KeptDebuffKey + entry.Name.Name)) continue;
            var statKey = KeptDebuffKey + stat.Value.Name;
            if (state.PlayTests.Has(statKey)) state.PlayTests = state.PlayTests.With(statKey, state.PlayTests[statKey] + state.PlayTests[KeptDebuffKey + entry.Name.Name]);
        }
    }

    /// <summary>
    /// SpreadKeptDebuffsAction: the debuffs the play kept onto every hittable enemy but its target (CombatState.HittableEnemies as the loop starts),
    /// enemy by enemy, each power in turn (one kept at 0, Misery's item2.Value != 0, skipped), applied by the play's owner as PowerCmd applies it
    /// (ApplyPower: the amount hooks, Artifact taking a debuff, AfterPowerApplied for one that landed), a debuff where its amount is one (a Strength
    /// loss a temporary one's amount turned into a gain isn't: decision #672). A temporary one lands as a card's does (decision #496): the stat its
    /// BeforeApplied gives (its class's sign × its amount), the power itself kept by what landed, so the enemy's turn's end gives the stat back.
    /// </summary>
    private static IEnumerable<SimState> SpreadKeptDebuffs(SimState branch)
    {
        var kept = branch.PlayTests.Items.Where(entry => entry.Amount != 0 && entry.Name.StartsWith(KeptDebuffKey, StringComparison.Ordinal))
            .Select(entry => SpreadOf(new PowerId(entry.Name[KeptDebuffKey.Length..]), entry.Amount)).ToList();
        if (kept.Count == 0) return new[] { branch };
        var applier = branch.CurrentPlay?.Owner ?? Who.You;
        var target = branch.CurrentPlay?.Target;
        IEnumerable<SimState> states = new[] { branch };
        foreach (var enemy in branch.Targetable.Select(enemy => enemy.Id).Where(id => id != target).ToList())
            foreach (var (power, amount, debuff, temporary) in kept)
                states = Then(states, copy => ApplyPower(copy, applier, enemy, power, amount, debuff, out var landed, CardSourceOf(copy), temporary)
                    ? Hook(copy, nameof(SimModel.AfterPowerApplied), (model, owner, state) => model.AfterPowerApplied(state, owner, power, landed, applier, enemy, debuff))
                    : new[] { copy });
        return states;
    }

    /// <summary>
    /// How a kept debuff lands as it's spread: a plain one as itself, a debuff where its amount is one; a temporary one (its stat read: SimModels.
    /// AppliesInside) as that stat by its class's sign (a debuff class's amount taken off), the temporary class kept beside it (decision #672).
    /// </summary>
    private static (PowerId Power, int Amount, bool Debuff, PowerId? Temporary) SpreadOf(PowerId kept, int amount)
    {
        var inside = SimModels.IsTemporary(kept) ? SimModels.AppliesInside(kept) : null;
        var power = inside ?? kept;
        var given = inside is not null && SimModels.IsDebuffClass(kept) ? -amount : amount;
        return (power, given, SimModels.IsDebuffAt(power, given), inside is null ? null : kept);
    }

    /// <summary>A card play's card events on one branch (CardEvents), for a read enchantment's draws and energy (ReadModel: its card's).</summary>
    internal static IEnumerable<SimState> CardEventsOf(SimState state, CardEventAction cardEventAction) => CardEvents(state, cardEventAction);

    /// <summary>
    /// The HP a card's play costs its owner (a LoseHpAction's; a read enchantment's damage to its card's owner, Corrupted's): CreatureCmd.Damage of its
    /// owner, dealt by them (the command's dealer is its cardSource's owner) from <paramref name="card"/>, through the one path for damage to a player
    /// (DamagePlayer, decision #219), named by the card.
    /// </summary>
    internal static void LoseHp(SimState state, string name, int amount, int player, SimCard? card, SimProps props = HpCostProps) =>
        DamagePlayer(state, name, player, amount, props, dealer: player, card);

    /// <summary>Card events, one card at a time, each through every listener's AfterCardEvent (indirect ones marked in the log).</summary>
    private static void RunCardEvent(BranchSet branches, CardEventAction cardEventAction)
    {
        if (cardEventAction.FirstPlayOnly && branches.States.Count > 0 && branches.States[0].CurrentPlay is { PlayIndex: > 0 }) return;
        var made = cardEventAction.Event == CardEvent.Generated;
        if (cardEventAction.CountFrom != SimCount.Given || cardEventAction.JoinsHand || made && cardEventAction.IntoPile != null
            || made && branches.States.Any(branch => branch.TakeMatching.Count > 0))
        {
            branches.Each(branch => CardEvents(branch, cardEventAction));
            return;
        }
        for (var i = 0; i < cardEventAction.Count; i++)
        {
            // A draw from your draw pile (decision #90): a branch per card that matters, with its reactions.
            // A branch whose pile stopped being followed (decision #684: SimEngine.UnbuiltFromPile) counts its draw, as one with no pile read does. A
            // teammate's draw from their piles' counts (decision #730: Huddle Up's) joins their hand, bounded by its room and their piles.
            if (cardEventAction.Event == CardEvent.Drawn && branches.States.Any(branch => (cardEventAction.Player ?? branch.CurrentPlay?.Owner ?? Who.You) is var drawer
                    && (DrawsFromPile(branch, drawer) || CountsPiles(branch, drawer))))
            {
                branches.Each(branch => OneCardEvent(branch, cardEventAction, cardEventAction.Player ?? branch.CurrentPlay?.Owner ?? Who.You));
                continue;
            }
            branches.Do(branch => { branch.EventCard = cardEventAction.Card; branch.EventPool = cardEventAction.Pool; CountEvent(branch, cardEventAction.Event, cardEventAction.Player ?? branch.CurrentPlay?.Owner ?? Who.You, cardEventAction.Amount); });
            HookStep(branches, nameof(SimModel.AfterCardEvent), (model, owner, branch) =>
            {
                branch.IndirectNow = cardEventAction.Indirect;
                var states = model.AfterCardEvent(branch, owner, cardEventAction.Event, cardEventAction.Player ?? branch.CurrentPlay?.Owner ?? Who.You).ToList();
                foreach (var state in states) state.IndirectNow = false;
                return states;
            });
            branches.Do(branch => { branch.EventCard = null; branch.EventPool = null; });
        }
    }

    /// <summary>
    /// A play's card events on one branch, as many as it reads there as they run (decision #189: CountOf), each with its listeners. Cards
    /// that join the hand (JoinsHand) take a slot as they come: made cards (into a full hand they go to the discard pile, still made),
    /// draws with no draw pile read (none past No Draw or a full hand).
    /// </summary>
    private static IEnumerable<SimState> CardEvents(SimState state, CardEventAction cardEventAction)
    {
        var player = cardEventAction.Player ?? state.CurrentPlay?.Owner ?? Who.You;
        var count = CountOf(state, cardEventAction.CountFrom, cardEventAction.Count, cardEventAction.IntoHandOf);
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => OneCardEvent(branch, cardEventAction, player));
        return states;
    }

    private static IEnumerable<SimState> OneCardEvent(SimState state, CardEventAction cardEventAction, int player)
    {
        var cardEvent = cardEventAction.Event;
        if (cardEvent == CardEvent.Drawn && state.HandLeftOut) return DrawLeftOut(state, player, count: 1);
        if (cardEvent == CardEvent.Drawn && DrawsFromPile(state, player)) return DrawCards(state, player, count: 1, cardEventAction.Indirect);
        if (cardEvent == CardEvent.Drawn && CountsPiles(state, player)) return DrawCounted(state, player, cardEventAction.Indirect);
        // Whose hand it joins: the event's player's, or a made card's owner's when someone else made it (IntoHandOf).
        var handOf = cardEvent == CardEvent.Drawn ? player : cardEventAction.IntoHandOf ?? player;
        if (cardEventAction.JoinsHand && state.Player(handOf) is { } simPlayer)
        {
            if (cardEvent == CardEvent.Drawn)
            {
                if (DrawsStopped(state, player)) return DrawPrevented(state, player);
                if (RoomFor(state, simPlayer, wanted: 1) == 0) return new[] { state };
                // Drawing the whole pile shuffles the discard pile in: I Am Invincible's top isn't known any more.
                var drawer = state.MutablePlayer(player);
                if (drawer.InvincibleTop != null && --drawer.InvincibleDrawPile <= 0) drawer.InvincibleTop = null;
            }
            var made = cardEvent != CardEvent.Drawn;
            if (RoomFor(state, simPlayer, wanted: 1) > 0)
            {
                AddToHand(state, handOf, count: 1, takenBy: made ? cardEventAction.TakenBy : null, known: made && cardEventAction.TakenBy != null, made: made ? cardEventAction.MadeCard : null,
                    mayBeSkipped: cardEventAction.YouMaySkip, entersTheFight: cardEvent == CardEvent.Generated);
                if (!made || !cardEventAction.YouMaySkip) return FireCardEvent(state, cardEvent, player, cardEventAction.Indirect, cardEventAction.Card, pool: cardEventAction.Pool);
                return MadeYouMaySkip(state, handOf, cardEventAction, player);
            }
            if (made) MadeIntoFullHand(state, handOf, cardEventAction.MadeCard);
            if (made) GivenToHand(state, handOf, joined: 0, turnedAway: 1, ifTaken: cardEventAction.YouMaySkip);
        }
        // A made card outside the hand (or into a full one: the discard pile) still counts for a take of every pile.
        if (cardEvent == CardEvent.Generated)
            JoinsTakes(state, cardEventAction.TakenBy, known: cardEventAction.TakenBy != null, intoHand: false, made: true);
        // Made into the discard or draw pile (decision #814): it's there before what hears it is told (CardPileCmd.AddGeneratedCardsToCombat: Add, then
        // Hook.AfterCardGeneratedForCombat).
        if (cardEvent == CardEvent.Generated && cardEventAction.IntoPile is { } into)
            return Then(MadeIntoPile(state, cardEventAction.IntoPileOf ?? player, into, MadePileCard(state, cardEventAction, cardEventAction.IntoPileOf ?? player)).ToList(),
                branch => FireCardEvent(branch, cardEvent, player, cardEventAction.Indirect, cardEventAction.Card, amount: cardEventAction.Amount, pool: cardEventAction.Pool));
        return FireCardEvent(state, cardEvent, player, cardEventAction.Indirect, cardEventAction.Card, amount: cardEventAction.Amount, pool: cardEventAction.Pool);
    }

    /// <summary>
    /// What a card a play makes is in the pile it goes to (decision #814): the action's own (a copy of the card played, as the board read its clone), else its
    /// class's profile (SimPlayer.MadeCards), else a card of unknown kind there (a roll from a pool, a profile not built), whose draw is unknown.
    /// </summary>
    private static SimDrawCard MadePileCard(SimState state, CardEventAction made, int owner) =>
        made.PileCard ?? (made.MadeCard is { } name && state.Player(owner)?.MadeCards?.GetValueOrDefault(name) is { } profile ? profile : UnreadMadeIntoPile);

    /// <summary>
    /// A card made into <paramref name="owner"/>'s discard or draw pile (decision #814: CardPileCmd.Add of a made card, at the make's position): their discard
    /// pile's bottom (or another spot there, the followed copies' order then known only while they're all one profile), their draw pile's top, or a random spot
    /// in it (SimEngine.IntoDrawPile: a branch per spot that matters). A player whose piles are followed by count alone (a teammate's) gains one in that pile's
    /// count; one whose piles aren't followed, nothing.
    /// </summary>
    internal static IEnumerable<SimState> MadeIntoPile(SimState state, int owner, SimMadeInto into, SimDrawCard card)
    {
        var simPlayer = state.Player(owner);
        if (simPlayer == null) return new[] { state };
        var discard = into is SimMadeInto.Discard or SimMadeInto.DiscardAnywhere;
        var pile = simPlayer.Draw;
        if (pile == null)
        {
            if (discard) IntoCountedDiscardPile(state, owner, count: 1, made: true);
            else IntoCountedDrawPile(state, owner, count: 1, made: true);
            return new[] { state };
        }
        switch (into)
        {
            case SimMadeInto.Discard or SimMadeInto.DiscardAnywhere:
                state.MutablePlayer(owner).Draw = pile.WithDiscarded(card, orderKnown: into == SimMadeInto.Discard);
                return new[] { state };
            case SimMadeInto.DrawTop:
                state.MutablePlayer(owner).Draw = pile.WithTopAt(0, card);
                return new[] { state };
            default:
                return IntoDrawPile(state, owner, card);
        }
    }

    /// <summary>A card a play made into your discard or draw pile whose kind isn't known (decision #814): one drawn from there is unknown.</summary>
    private static readonly SimDrawCard UnreadMadeIntoPile = new(UnreadMadeIntoPileWhy) { Unread = UnreadMadeIntoPileWhy };

    private const string UnreadMadeIntoPileWhy = "a card a play made into your discard or draw pile, and what it is there isn't read";

    /// <summary>
    /// A card made into a full hand goes to its owner's discard pile instead (CardPileCmd.Add), for a shuffle later in the turn: as its profile where its class
    /// (<paramref name="made"/>) is known and read, else as a card of unknown kind there (decision #727: a roll from a pool, a copy, a profile not built),
    /// drawn later unknown. A teammate's piles by count gain one (decision #730).
    /// </summary>
    private static void MadeIntoFullHand(SimState state, int player, string? made)
    {
        var simPlayer = state.Player(player)!;
        if (simPlayer.Draw == null) IntoCountedDiscardPile(state, player, count: 1, made: true);
        else state.MutablePlayer(player).Draw = simPlayer.Draw.WithDiscarded(made != null && simPlayer.MadeCards?.GetValueOrDefault(made) is { } profile ? profile : UnreadMadeIntoDiscard);
    }

    /// <summary>A card made into a full hand whose kind isn't known (decision #727), in the discard pile it went to: one drawn from there is unknown.</summary>
    private static readonly SimDrawCard UnreadMadeIntoDiscard = new(UnreadMadeIntoDiscardWhy) { Unread = UnreadMadeIntoDiscardWhy };

    private const string UnreadMadeIntoDiscardWhy = "a card made into a full hand went to your discard pile, and what it is there isn't read";

    /// <summary>
    /// A card you pick from cards offered, with the pick one you may skip (decision #408), joined the hand: counted as one you may not have taken
    /// (SimPlayer.MaybeSkipped). Skipped, the game makes no card, so its created-card hooks don't run: where one acts on it, unknown.
    /// </summary>
    private static IEnumerable<SimState> MadeYouMaySkip(SimState state, int handOf, CardEventAction cardEventAction, int player)
    {
        state.MutablePlayer(handOf).MaybeSkipped++;
        var bare = state.Clone();
        // Logged as the fired one is (its card or pool: decision #682), so the two differ only by what heard it.
        (bare.EventCard, bare.EventPool) = (cardEventAction.Card, cardEventAction.Pool);
        CountEvent(bare, cardEventAction.Event, player);
        (bare.EventCard, bare.EventPool) = (state.EventCard, state.EventPool);
        var fired = FireCardEvent(state, cardEventAction.Event, player, cardEventAction.Indirect, cardEventAction.Card, pool: cardEventAction.Pool);
        if (fired.Count != 1 || fired[0].Key() != bare.Key())
            foreach (var branch in fired) branch.Unmodelled ??= SkippedPickActedOn;
        return fired;
    }

    /// <summary>A relic's or power's value (its DynamicVar) as the adapter read it (SimState.Vars), or the fallback.</summary>
    public static int Var(SimState state, int owner, string model, string var, int fallback) =>
        state.Vars.TryGetValue($"{owner}:{model}:{var}", out var value) ? value : fallback;

    /// <summary>A value as the game has it, a fraction included (SimState.Fractions), else the whole one (Var), else <paramref name="fallback"/>.</summary>
    public static decimal VarValue(SimState state, int owner, string model, string var, decimal fallback) => VarValue(state, $"{owner}:{model}:{var}", fallback);

    /// <summary>The same, by its key ("owner:Model:Var") made once by the caller.</summary>
    public static decimal VarValue(SimState state, string key, decimal fallback) =>
        state.Fractions.TryGetValue(key, out var fraction) ? fraction : state.Vars.TryGetValue(key, out var value) ? value : fallback;

    /// <summary>What the adapter adds to a value's key for its total over an instanced power's copies (SimReaders.AddVars).</summary>
    public const string TotalSuffix = ".Total";

    /// <summary>
    /// A value summed over every copy of an instanced power on its owner (PowerInstanceType.Instanced: each Monologue played is a
    /// copy with its own Strength, and each gives its own), as the adapter read it; one copy's (Var) when no total was read.
    /// </summary>
    public static int VarTotal(SimState state, int owner, string model, string var, int fallback) =>
        state.Vars.TryGetValue($"{owner}:{model}:{var}{TotalSuffix}", out var total) ? total : Var(state, owner, model, var, fallback);
}

public static partial class SimEngine
{
    /// <summary>An enemy's hits this turn: its intent's, or the final numbers.</summary>
    internal static int HitCount(SimEnemy enemy) => enemy.Intent?.Count ?? enemy.Hits.Count;

    /// <summary>
    /// One hit of an enemy's intent on a player, through the damage pipeline as it lands (a Move from the enemy: its Strength
    /// and Weak, the player's Vulnerable, Intangible...), with the captured terms of unmodelled sources on that player.
    /// </summary>
    internal static int IntentDamage(SimState state, SimEnemy enemy, int hit, int player)
    {
        var otherHit = enemy.Intent![hit];
        return CalcDamage(state, BaseOf(enemy, otherHit), new DamageCtx(enemy.Id, player, SimProps.Move, Card: null, Play: null), otherHit.TermsOn(player));
    }

    /// <summary>
    /// What the card plays before this one in the simulation added to the playing card's own numbers, read before them (decision #609: SimCard.Grows,
    /// kept in its owner's fields under SimKeys.Grown): a Claw your play grew, which a pick at your turn's end plays.
    /// </summary>
    private static decimal GrownBy(SimState state) =>
        state.CurrentPlay is { } play && SimKeys.Grown(play.Card) is { } grown && state.Player(play.Owner) is { } player ? player.Fields[grown] : 0m;

    /// <summary>
    /// A hit's base: the property of its monster its damage is, once a move of its own set it (IntentHit.BaseFrom, MoveStoreAction: decision #337),
    /// else as the adapter read it.
    /// </summary>
    internal static decimal BaseOf(SimEnemy? enemy, IntentHit hit) =>
        hit.BaseFrom is { } field && enemy != null && enemy.Fields.Has(field) ? enemy.Fields[field]
        // Its own power it adds, as it stands now (decision #344: Dread after Miasma's Dexterity).
        : hit.BasePower is { } power && enemy != null ? hit.Base - hit.BasePowerAtRead + enemy.Powers[power]
        : hit.Base;

    /// <summary>
    /// A move's store to its monster's own property that a hit's damage reads (MoveStoreAction, decision #337), in a projection: its value as the step
    /// runs (its own power's amount, more than it was, or a number), or the projection unknown from here when it couldn't be read.
    /// </summary>
    private static void MoveStore(SimState state, int enemyId, MoveStoreAction store)
    {
        var enemy = state.Enemy(enemyId)!;
        if (store.Counter)
        {
            // A counter its move rules ask (decision #411): one written in a way that isn't read is forgotten on every enemy of its class (Call for
            // Backup sets every rat's), and on one whose class a roll decided (decision #598: it may be of it); one not known stays not known.
            if (store.Unknown != null)
            {
                for (var i = 0; i < state.Enemies.Count; i++)
                    if (state.Enemies[i] is var other && (other.Monster == enemy.Monster || other.ClassRolled) && other.Fields.Has(store.Field))
                    {
                        other = state.MutableEnemyAt(i);
                        other.Fields = other.Fields.Without(store.Field);
                    }
                return;
            }
            if (store.Adds && !enemy.Fields.Has(store.Field)) return;
        }
        if (store.Unknown != null)
        {
            state.Unmodelled ??= $"{enemy.Name}'s move sets what its attack's damage reads, to a value that isn't read ({store.Unknown})";
            return;
        }
        var value = store.OwnPower is { } power ? PowersOf(state, enemy.Id)[power]
            : store.Adds ? (enemy.Fields.Has(store.Field) || store.Counter ? enemy.Fields[store.Field] : store.Now) + store.Amount
            : store.Amount;
        enemy = state.MutableEnemy(enemyId)!;
        enemy.Fields = enemy.Fields.With(store.Field, value);
    }

    /// <summary>
    /// A number of their own a move sets on every enemy of a class (MoveCounterOfEachAction, decision #416: Call for Backup's every rat's CallForBackupCount,
    /// the most of theirs plus one, the rat it just added among them): each living one of the class gets the most of theirs plus the amount. One not holding
    /// it (not known) forgets it on all of them: what asks it is unknown from there.
    /// </summary>
    private static void MoveCounterOfEach(SimState state, MoveCounterOfEachAction each)
    {
        // One whose class a roll decided (decision #598) may be of it: unknown, with why.
        if (state.Enemies.FirstOrDefault(enemy => enemy.Alive && enemy.ClassRolled) is { } rolled)
        {
            state.Unmodelled ??= $"a move sets a number of every {each.Monster}, and whether {rolled.Name} is one a roll decided";
            return;
        }
        var most = int.MinValue;
        var known = true;
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Alive || enemy.Monster != each.Monster) continue;
            if (enemy.Fields.Has(each.Field)) most = Math.Max(most, enemy.Fields[each.Field] + each.MostPlus);
            else known = false;
        }
        for (var i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i] is not { Alive: true } candidate || candidate.Monster != each.Monster) continue;
            var enemy = state.MutableEnemyAt(i);
            enemy.Fields = known && most != int.MinValue ? enemy.Fields.With(each.Field, most) : enemy.Fields.Without(each.Field);
        }
    }

    /// <summary>
    /// CreatureCmd.SetMaxHp / SetMaxAndCurrentHp of a move (MoveSetHpAction, decision #417): each living enemy's max HP set (Creature.SetMaxHpInternal: none
    /// below 0, its HP no more than it), then with Current its HP (SetCurrentHp: AfterCurrentHpChanged told its change, TellHpChanged); at 0 it dies (KillEach).
    /// One whose max HP isn't read, or a dead one brought back, isn't followed. A projection follows no one's HP (decision #308).
    /// An HP a roll sets (MoveSetHpAction.Rolled, Tough Egg's hatch) is set to the least of its values, the creature's HP a roll from there (SimEnemy.HpRolled,
    /// decision #593): what reads or changes it later is unknown, and so is a listener told the change; the projection marks it so too. A number set as its
    /// HP makes one that was a roll known again; a max HP set on one isn't followed.
    /// </summary>
    private static void MoveSetHp(SimState state, MoveSetHpAction set)
    {
        if (state.Forecasting)
        {
            // The projection follows no one's HP (decision #308), but what tests it reads a roll as one.
            if (set.Rolled != null)
                foreach (var id in set.To)
                    if (state.Enemy(id) is { Alive: true }) state.MutableEnemy(id)!.HpRolled = true;
            // An HP set lower (its max set below it, or its HP set lower: the least a roll sets) is kept as a loss it didn't follow (decision #848).
            foreach (var id in set.To)
                if (state.Enemy(id) is { } lowered) state.LosesUnfollowed(id, lowered.Hp - set.Amount);
            return;
        }
        foreach (var id in set.To)
        {
            var enemy = state.Enemy(id);
            if (enemy == null) continue;
            // A dead one kept in the fight (decision #607: Test Subject's Revive, SetMaxHp before its heal): Creature.SetMaxHpInternal sets the max and
            // leaves its 0 HP as it is; nothing is told, and it stays dead (CreatureCmd.SetMaxHp kills only at a max of 0).
            if (enemy is { Alive: false, KeptDead: true, MaxHp: not null } && !set.Current && set.Rolled == null && set.Amount > 0)
            {
                state.MutableEnemy(id)!.MaxHp = set.Amount;
                continue;
            }
            if (!enemy.Alive || enemy.MaxHp == null)
            {
                state.Unmodelled ??= enemy.Alive ? $"{enemy.Name}'s max HP isn't read, and a move sets it" : $"a move sets the HP of {enemy.Name}, which is dead";
                continue;
            }
            if (!set.Current && HpRollRead(state, enemy, "a move sets its max HP")) continue;
            // Creature.SetMaxHpInternal lowers the HP to the max with nothing told; CreatureCmd.SetCurrentHp then tells the change it makes.
            enemy = state.MutableEnemy(id)!;
            enemy.MaxHp = Math.Max(0, set.Amount);
            enemy.Hp = Math.Min(enemy.Hp, enemy.MaxHp.Value);
            var before = enemy.Hp;
            if (set.Current) enemy.Hp = Math.Min(set.Amount, enemy.MaxHp.Value);
            // A roll's HP from here; held while the change is told, which is a roll's too where either side of it was.
            var rolled = set.Rolled != null && (set.Current || before > set.Amount);
            if (rolled) enemy.HpRolled = true;
            var change = enemy.Hp - before;
            TellHpChanged(state, id, change);
            if (!rolled && state.Enemy(id)!.HpRolled) state.MutableEnemy(id)!.HpRolled = false;
            if (state.Enemy(id)!.Hp <= 0) KillEach(state, new[] { id });
        }
    }

    /// <summary>
    /// A move's loop removing every power of its creatures but some classes (MoveRemovePowersAction, decision #423: Tough Egg's hatch): each power each
    /// holds now, in the order applied, off it (PowerCmd.Remove, its AfterRemoved told), but those of the kept classes.
    /// </summary>
    private static void RemoveEveryPowerBut(SimState state, MoveRemovePowersAction removal)
    {
        foreach (var holder in removal.To)
            foreach (var power in PowersOf(state, holder).Items)
                if (!removal.Kept.Contains(power.Name)) RemovePower(state, holder, power.Name);
    }

    /// <summary>
    /// CreatureCmd.Escape of a move (MoveEscapeAction, decision #417) or of a power's owner (EscapeStep, decision #623): each living enemy leaves the fight with all its powers (RemoveAllPowersInternalExcept),
    /// no death's hooks; gone from the projection's later turns too. One with Impaled (its arrows dislodged as it leaves) isn't followed.
    /// </summary>
    internal static void Escape(SimState state, IReadOnlyList<int> creatures)
    {
        foreach (var id in creatures)
        {
            var enemy = state.Enemy(id);
            if (enemy is not { Alive: true }) continue;
            if (enemy.Powers.Has(PowerId.Impaled)) state.Unmodelled ??= $"{enemy.Name} escapes with arrows in it, which the simulator doesn't dislodge";
            enemy = state.MutableEnemy(id)!;
            enemy.Powers = PowerSet.Empty;
            enemy.Hp = 0;
            enemy.Escaped = true;
            enemy.DeathHandled = true;
        }
    }

    /// <summary>
    /// Whether a creature joining stands in one of the encounter's slots (SimSpawn.Slot, decision #416): a slot its code names that the encounter lists, or
    /// the encounter's next free one while one is free (SimCounted.FreeSlots, counted before it joins). A slot not read, or a free one counted on slots not
    /// known, leaves the free slots not known from here (decision #411).
    /// </summary>
    internal static bool JoinsSlot(SimState state, SimSpawnSlot slot)
    {
        switch (slot)
        {
            case SimSpawnSlot.Named: return true;
            case SimSpawnSlot.Outside: return false;
            case SimSpawnSlot.Free when state.EncounterSlots is { } slots:
            {
                var standing = 0;
                foreach (var enemy in state.Enemies) if (enemy.Alive && enemy.InSlot) standing++;
                return slots - standing > 0;
            }
            default:
                state.EncounterSlots = null;
                return false;
        }
    }

    /// <summary>
    /// A play's replays added to other cards of a player's (AddReplaysAction, decision #434: CardModel.BaseReplayCount, read from the code that sets it).
    /// They change the turn only through a later play of those cards in it: an auto-play from the hand (SimPlayer.AutoHand) plays each one Count times more,
    /// where which cards they are is known (every card with the tag: Soldier's Stew's Strikes); a card a later play could take from a pile (a profile
    /// followed for a play: drawn into an auto-play, played from the pile, Hellraiser's Strike, I Am Invincible) where which card is a roll (Hidden Gem's
    /// over your draw pile) makes the outcome unknown. Your pick from your hand (Transfigure) is a branch per card it could be (decision
    /// #437: SimEngine.PickInHand), the card an auto-play could play with its replays. Where nothing later in the turn can play or price them, nothing the
    /// simulation follows changes: their extra plays are a later turn's.
    /// </summary>
    private static IEnumerable<SimState> AddReplays(SimState state, AddReplaysAction action)
    {
        var player = action.Player ?? state.CurrentPlay?.Owner ?? Who.You;
        var holder = state.Player(player);
        if (holder == null) return new[] { state };
        UnseenChanged(state, player);
        string? unknown = null;
        switch (action.To)
        {
            case ReplaysTo.PickedFromHand:
                if (holder.AutoHand is not { Count: > 0 } && holder.UnplayableHand is not { Count: > 0 }) break;
                return PickInHand(state, player, (branch, picked) =>
                {
                    // An Unplayable card's, or one the simulation doesn't follow: no play of it this turn.
                    if (branch.Player(player)!.AutoHand is { } hand && hand.Any(card => card.Id == picked))
                        branch.MutablePlayer(player).AutoHand = hand.Select(card => card.Id == picked ? card.WithReplays(action.Count) : card).ToList();
                    return new[] { branch };
                });
            case ReplaysTo.RandomInDrawPile:
                if (holder.Draw is { Count: > 0 } draw && (draw.Top.Any(PlayedLater) || draw.Rest.Any(group => PlayedLater(group.Card)))) unknown = RolledReplaysUnknown;
                break;
            case ReplaysTo.Tagged:
                var tag = action.Tag ?? throw new InvalidOperationException("a replay to tagged cards with no tag");
                if (holder.AutoHand is { Count: > 0 } hand)
                {
                    if (hand.Any(card => card.Card == null)) unknown = TaggedReplaysUnknown;
                    else if (hand.Any(card => card.Card!.Tags.Contains(tag)))
                        state.MutablePlayer(player).AutoHand = hand.Select(card => card.Card!.Tags.Contains(tag) ? card.WithReplays(action.Count) : card).ToList();
                }
                if (holder.Draw is { } piles && (piles.Top.Any(PlayedLater) || piles.Rest.Any(group => PlayedLater(group.Card)) || piles.Discard.Any(group => PlayedLater(group.Card)))
                    || holder.ExhaustCards?.Cards.Any(exhausted => exhausted.IsCopy && exhausted.Pile!.PlaysItself?.Plays.Any(play => play.Card?.Card is not { } card || card.Tags.Contains(tag)) == true) == true
                    || holder.ExhaustCards is { Whole: true } || holder.PileAutoPlays?.Listed != null)
                    unknown ??= TaggedReplaysUnknown;
                break;
        }
        if (unknown != null) state.Unmodelled ??= unknown;
        return new[] { state };
    }

    /// <summary>
    /// The replays of every card of a class of <paramref name="player"/>'s changed by <paramref name="added"/> (decision #903: AddCardReplaysStep, Sword Sage's
    /// Sovereign Blades), as AddReplays follows a tag's: an auto-play from the hand plays each that many times more. A card of that class a later play could
    /// take from a pile, or one there whose class isn't read, makes the outcome unknown; where none can, nothing the simulation follows changes.
    /// </summary>
    internal static void AddReplaysToClass(SimState state, int player, string cardClass, int added)
    {
        var holder = state.Player(player);
        if (added == 0 || holder == null) return;
        string? unknown = null;
        if (holder.AutoHand is { Count: > 0 } hand)
        {
            if (hand.Any(card => card.Card == null)) unknown = ClassReplaysUnknown;
            else if (hand.Any(card => card.Card!.Name == cardClass))
                state.MutablePlayer(player).AutoHand = hand.Select(card => card.Card!.Name == cardClass ? card.WithReplays(added) : card).ToList();
        }
        bool CouldBe(SimDrawCard card) => PlayedLater(card)
            && new[] { card.Auto, card.FromPile, card.FromPileUpgraded, card.PlaysItself }.Where(play => play != null).Select(play => play!.Card?.Name).Append(card.Costed?.Name).Where(name => name != null).ToList() is var classes
            && (classes.Count == 0 || classes.Contains(cardClass));
        if (holder.Draw is { } piles && (piles.Top.Any(CouldBe) || piles.Rest.Any(group => CouldBe(group.Card)) || piles.Discard.Any(group => CouldBe(group.Card)))
            || holder.ExhaustCards?.Cards.Any(exhausted => exhausted.Pile is { } inPile && CouldBe(inPile)) == true)
            unknown ??= ClassReplaysUnknown;
        if (unknown != null) state.Unmodelled ??= unknown;
    }

    internal const string ClassReplaysUnknown = "a replay added to cards of a class, which a play later this turn could take from a pile";

    /// <summary>
    /// A card in a pile the simulation follows for a play later in the turn (drawn into an auto-play, played from its pile, auto-played as it's drawn:
    /// Hellraiser's, its Auto; I Am Invincible).
    /// </summary>
    private static bool PlayedLater(SimDrawCard card) =>
        card.Pickable || card.Auto != null || card.FromPile != null || card.FromPileUpgraded != null || card.ActsFromTop || card.AutoPlayedBy != null;

    internal const string RolledReplaysUnknown = "a replay added to a random card of your draw pile, which a play later this turn could take from there";
    internal const string TaggedReplaysUnknown = "a replay added to cards of a tag, which a play later this turn could take from where it can't tell their tags";

    /// <summary>Where a play keeps the block a kept gain came to (SimState.PlayTests: GainBlockAction.KeepsAmount, decision #567).</summary>
    internal const string BlockGainedKey = "block gained";

    /// <summary>
    /// A play's value set on the power it just applied (SetAppliedPowerVarAction, decision #434: Monologue's Strength): on the newest copy, as its code keeps
    /// it. Where the power didn't land (the result its code tests first is null) nothing; where its model keeps no such state, unknown, unless its code
    /// never reads the value where a simulation runs it (ReadModel.ReadsVar), when it changes nothing followed. A body held gone past keeps what it reads (decision #876:
    /// Ennui's Cards, UnknownStep.Keeps).
    /// </summary>
    private static void SetAppliedPowerVar(SimState state, SetAppliedPowerVarAction action)
    {
        var player = state.CurrentPlay?.Owner ?? Who.You;
        if (!PowersOf(state, player).Has(action.Power)) return;
        // The block the play's kept gain came to (Toric Toughness's SetBlock(blockAmount): decision #567).
        var value = action.FromBlockGained ? state.PlayTests[BlockGainedKey] : action.Value;
        if (SimModels.Get(action.Power.Name) is ReadModel read && (read.SetNewestVar(state, player, action.Var, value, action.Adds) || !read.ReadsVar(action.Var))) return;
        state.Unmodelled ??= $"{action.Power.Name}'s {action.Var} set by the play that applied it, which its model doesn't keep";
    }
}
