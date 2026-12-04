namespace SpireQoL.Sim;

/// <summary>A card in a player's hand changed by a power's or relic's code, and what it costs (decompile v0.114.0).</summary>
public static partial class SimEngine
{
    /// <summary>
    /// CardCmd.Exhaust of every card in <paramref name="player"/>'s hand, in turn (ExhaustHandStep, decision #486: Pael's Eye's BeforeSideTurnEndEarly):
    /// each an exhaust its listeners hear (Feel No Pain, Charon's Ashes, Forgotten Soul react to each), its card not known (the hand isn't held card by
    /// card outside a play); then nothing is left in that hand to act or exhaust as Ethereal as the turn ends.
    /// </summary>
    internal static IEnumerable<SimState> ExhaustWholeHand(SimState state, int player)
    {
        if (state.Player(player) is not { HandCount: > 0 } simPlayer) return new[] { state };
        var cards = ReadsHandSize(state, simPlayer).HandCount;
        return ProcCardEvent(state, CardEvent.Exhausted, cards, player, indirect: false).Select(branch =>
        {
            var emptied = branch.MutablePlayer(player);
            emptied.HandCount = 0;
            emptied.Fading = 0;
            emptied.FadingCleared();
            emptied.TurnEndCards = new();
            return branch;
        }).ToList();
    }

    /// <summary>
    /// CardCmd.Upgrade of a player's cards in <paramref name="piles"/> (UpgradeCardsAction; <paramref name="source"/> names what upgrades them). The command
    /// runs no hook (UpgradeInternal, FinalizeUpgradeInternal on each card), so what it changes is what the simulator reads of an upgraded card later:
    /// in the hand (UpgradeInHand); in the draw and discard piles, a card drawn or taken from there, or played off the top, whose profile an upgrade
    /// could change (SimDrawCard.Upgradable: SimPlayer.PilesUpgraded makes that unknown); in the exhaust pile, a card that plays itself from there as the
    /// turn ends (Howl from Beyond: SimPlayer.ExhaustAutoPlays) that can be upgraded. I Am Invincible's block on top of the draw pile is read at the
    /// board, so an upgrade of that pile with it there is unknown.
    /// </summary>
    internal static void UpgradeCards(SimState state, int player, UpgradedPiles piles, string source, bool random = false)
    {
        if (state.Player(player) is not { } simPlayer) return;
        if (piles.HasFlag(UpgradedPiles.Hand)) UpgradeInHand(state, player, source, every: !random);
        if ((piles & (UpgradedPiles.Draw | UpgradedPiles.Discard)) != 0)
        {
            if (piles.HasFlag(UpgradedPiles.Draw) && simPlayer.InvincibleBlock > 0)
                state.Unmodelled ??= $"{source} upgrades your draw pile, and I Am Invincible plays from its top as the turn ends";
            // Every card there upgraded, each one an upgrade could change read upgraded at the board (decision #363: SimDrawCard.UpgradedTo): its profile
            // now that one. Random cards, or one whose upgrade isn't read: what's drawn, taken or played from there that could have been isn't known.
            if (simPlayer.Draw != null && !simPlayer.PilesUpgraded)
            {
                if (!random && simPlayer.Draw.WithUpgraded(piles.HasFlag(UpgradedPiles.Draw), piles.HasFlag(UpgradedPiles.Discard)) is { } upgraded)
                    state.MutablePlayer(player).Draw = upgraded;
                else state.MutablePlayer(player).PilesUpgraded = true;
            }
        }
        if (piles.HasFlag(UpgradedPiles.Exhaust) && simPlayer.ExhaustAutoPlays.Any(play => play.Card?.Card.Upgradable != false))
            state.Unmodelled ??= $"{source} upgrades your exhaust pile, and a card there that can be upgraded plays itself as the turn ends";
        // The exhaust pile's cards a card auto-plays (decision #360): one that can be upgraded isn't known once played from there.
        if (piles.HasFlag(UpgradedPiles.Exhaust) && simPlayer.PileAutoPlays is { ExhaustCards: not null, ExhaustUpgraded: false } read) state.MutablePlayer(player).PileAutoPlays = read with { ExhaustUpgraded = true };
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
        if (state.Player(player) is not { } simPlayer) return;
        var inHand = simPlayer.HandCount - simPlayer.PlayingFromHand;
        if (inHand - (simPlayer.Fading - simPlayer.KeywordFading.Count) <= 0) return;
        var changed = state.MutablePlayer(player);
        if (inHand - simPlayer.Fading > 0) { changed.Fading++; changed.FadingJoins(SimCardType.None); }
        else changed.KeywordFadingLeaves(card: null);
    }

    /// <summary>
    /// CardCmd.Upgrade of cards in a player's hand (every one, or random ones: TunePower's; a card you pick is a card, decision #188): followed while
    /// no card in that hand that can be upgraded acts later in a way the simulator reads from the board (SimPlayer.UpgradableAtTurnEnd: Ethereal, or
    /// acting in hand as the turn ends: Burn), and no card Stampede or Simpleton could auto-play from it can be (their plays are built at the
    /// board: SimState.AutoPlaysUnknown then). Anything else of a hand card's (its numbers) is read when it's played, a later decision.
    /// </summary>
    internal static void UpgradeInHand(SimState state, int player, string source, bool every = false)
    {
        if (state.Player(player) is not { } simPlayer) return;
        if (simPlayer.UpgradableAtTurnEnd > 0)
            state.Unmodelled ??= $"{source} upgrades cards in hand, and one that acts as the turn ends could be one";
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
        if (card.LocalCost is not { } cost || card.Card is not { } facts) return card.Cost;
        if (card.CostUnknown != null) return MaskedCost(state, player, facts, pile, without);
        return LiveCost(state, player, cost, facts, pile, without);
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
    private static string CostUnknownWhy(SimState state, SimHandCard card) => state.CostsUnknown ?? card.CostUnknown ?? CostChangeUnknown;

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
        if (card.LocalStarCost is not { } cost || card.Card is not { } facts) return 0;
        if (state.CostsUnknown != null) return null;
        var costed = new SimCostedCard(facts, player, pile);
        // The out value is the cost from here on, whatever the answer (the game's loop passes modifiedCost on).
        foreach (var (model, owner) in Listeners(state)) model.TryModifyStarCost(state, owner, costed, cost, out cost);
        return cost;
    }

    /// <summary>
    /// CardModel.SetToFreeThisTurn on the game's random pick among the cards in <paramref name="player"/>'s hand that cost energy or stars
    /// (CostsEnergyOrStars: an X cost doesn't), each at its live cost (HandCost) and live star cost (HandStarCost), as Mummified Hand picks
    /// (FreeInHandStep): first among those whose cost before any modifier or base star cost is above 0 (SimHandCard.CostsBeforeModifiers, decision
    /// #389), else among them all. What reads a hand card's cost in a simulation is the pick of the cheapest at the turn's end (SimpletonPower), from the hand
    /// as AutoHand holds it, which is then every playable card; the pick is among those and the Unplayable cards beside them (UnplayableHand, decision
    /// #393), as the game's is among your whole hand: a branch per card there that costs energy or stars, each equally likely, that card
    /// free (its local cost and star cost 0, the listeners' passes still on them). Otherwise nothing a simulation reads changes. A cost that isn't
    /// known makes the branch unknown (SimState.CostsUnknown).
    /// <paramref name="played"/> is the card in play (SimCard.HandId), no longer in the hand.
    /// </summary>
    internal static IEnumerable<SimState> FreeInHand(SimState state, int player, int played)
    {
        if (state.AutoPlaysUnknown || state.Player(player) is not { Simpleton: > 0, AutoHand: { } hand }) return new[] { state };
        var costing = new List<SimHandCard>();
        var narrowed = new List<SimHandCard>();
        // The game picks among your whole hand (PileType.Hand's cards): its Unplayable cards too (UnplayableHand), whose being free changes nothing a
        // simulation reads, but takes the pick from the others.
        var unplayable = state.Player(player)!.UnplayableHand;
        foreach (var card in unplayable == null ? hand : hand.Concat(unplayable))
        {
            if (card.Id == played) continue;
            if (HandCost(state, player, card) is not { } cost || HandStarCost(state, player, card) is not { } stars)
            {
                state.Unmodelled ??= CostUnknownWhy(state, card);
                return new[] { state };
            }
            if (cost is not (> 0 and < XCost) && stars <= 0) continue;
            costing.Add(card);
            if (card.CostsBeforeModifiers != false) narrowed.Add(card);
        }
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
    /// SimpletonPower's pick: the playable cards in <paramref name="player"/>'s hand at the lowest live cost (GetResolved, an X cost last), the
    /// game's random pick among them. Unknown where a cost isn't (SimState.CostsUnknown): the branch is marked, and the costs the game showed when
    /// the hand was read stand for the pick.
    /// </summary>
    private static List<SimHandCard> Cheapest(SimState state, int player, List<SimHandCard> hand)
    {
        if (hand.Count == 0) return hand;
        var costs = new int[hand.Count];
        for (var i = 0; i < hand.Count; i++)
        {
            if (HandCost(state, player, hand[i]) is { } cost) costs[i] = cost;
            else
            {
                state.Unmodelled ??= CostUnknownWhy(state, hand[i]);
                costs[i] = hand[i].Cost;
            }
        }
        var lowest = costs.Min();
        var cheapest = new List<SimHandCard>();
        for (var i = 0; i < hand.Count; i++)
            if (costs[i] == lowest) cheapest.Add(hand[i]);
        return cheapest;
    }

    /// <summary>
    /// A play's change to other cards' energy cost (ChangeCostsAction, decision #435: a local modifier after their others, CardEnergyCost). What reads a
    /// hand card's cost in a simulation is the cheapest card an auto-play picks from the hand and Mummified Hand's pick (SimPlayer.AutoHand and
    /// UnplayableHand, kept while one could act): every card there the change goes to costs what the modifier leaves (LocalCostModifier.Modify on its
    /// cost before global modifiers, at least 0; an X cost or one below 0 before any modifier keeps its own, as CardEnergyCost.GetWithModifiers does);
    /// where its new cost isn't known (a roll, or a cost raised from 0, which may stand below 0 before the clamp), unknown. Your pick from your hand is a
    /// branch per card it could be (decision #437: PickInHand); your pick from a pile goes to the card your play's take puts into your hand next
    /// (SimState.PlayPickedCost: Liquid Memories' card free as it joins). A card the play makes of a class it names: where a draw later in the turn reads
    /// that class's cost from its profile (SimPlayer.MadeCards), unknown; elsewhere a made card's cost is read nowhere (one joining a hand an auto-play
    /// could pick from makes those picks unknown: AddToHand). Where nothing reads the hand's costs, nothing the simulation follows changes.
    /// </summary>
    internal static IEnumerable<SimState> ChangeCosts(SimState state, ChangeCostsAction action)
    {
        var player = action.Player ?? state.CurrentPlay?.Owner ?? Who.You;
        if (state.Player(player) is not { } holder) return new[] { state };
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
                if (ChangedCost(card, action) is not { } changed)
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
            if (cards == null || cards.FindIndex(card => card.Id == picked) is not (>= 0 and var index)) continue;
            if (ChangedCost(cards[index], action) is not { } changed)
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
    /// A hand card with a cost change on it (LocalCostModifier.Modify after its other modifiers, then at least 0), or null where its new cost isn't known
    /// (a roll, a card read before the rule with no cost before global modifiers, a cost raised from 0 that may stand below it before the clamp).
    /// </summary>
    private static SimHandCard? ChangedCost(SimHandCard card, ChangeCostsAction action)
    {
        if (card.Cost == XCost) return card;
        if (card.LocalCost is not { } cost) return null;
        // Its cost below 0 before any modifier (Unplayable): GetWithModifiers gives it whatever its modifiers are, and SetToFree adds none (Canonical < 0).
        if (cost < 0) return card;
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
}
