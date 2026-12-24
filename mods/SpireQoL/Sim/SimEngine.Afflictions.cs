namespace SpireQoL.Sim;

// Cards afflicted by a loop of a model's code over its owner's cards (decision #475).

public static partial class SimEngine
{
    /// <summary>
    /// CardCmd.Afflict of each of a player's cards of a type with no affliction (a loop over PlayerCombatState.AllCards: Smoggy's Smog on their Skills,
    /// Tangled's Entangled on their Attacks), or of every card with none where <paramref name="type"/> is null (Hex's Hexed, Ringing's Ringing: decision
    /// #478): every card of theirs it covers with none then has it, kept on the player as one mark per type (SimKeys.CardsAfflicted, in their fields; a
    /// card of a type the simulator doesn't name has the None mark, which only a loop over every card sets), what a card's affliction reads
    /// (AfflictionOf). Cards of a type already marked keep the affliction they have. Nothing for a creature with no player.
    /// </summary>
    internal static void AfflictCards(SimState state, int player, SimAffliction affliction, SimCardType? type)
    {
        if (!Who.IsPlayer(player) || state.Player(player) == null) return;
        foreach (var each in SimKeys.AfflictableTypes)
        {
            if (type is { } only && each != only) continue;
            var key = SimKeys.CardsAfflicted(each);
            if (FieldsOf(state, player)[key] == 0) SetField(state, player, key, (int)affliction);
        }
    }

    /// <summary>
    /// CardCmd.Afflict of the card <paramref name="player"/> is drawing (decision #891: Chains of Binding's Bound), told to a draw hook: one with an
    /// affliction already refuses it (AfflictionModel.CanAfflict: SimDrawCard.Afflicted, as its profile has it). The fight's log has it
    /// (CombatHistory.CardAfflicted, counted by the hook's own limit), and the card carries it wherever this simulation takes it from: the hand a later pick
    /// or discard takes it from (SimState.PlayHandChanges), the hand's auto-plays (SimPlayer.AutoHand) and the draw a card acts on (SimState.DrawRecord), so
    /// an auto-play of it asks the listeners' ShouldPlay as the afflicted card it is.
    /// </summary>
    internal static void AfflictDrawnCard(SimState state, int player, SimAffliction affliction)
    {
        if (!Who.IsPlayer(player) || state.Player(player) == null || state.DrawnCard is { Afflicted: true }) return;
        Record(state, new HistoryEvent(HistoryKind.CardAfflicted, player) { Affliction = affliction });
        var card = state.DrawnCard;
        if (card == null)
        {
            // A draw whose card isn't read (a teammate's): their hand isn't followed by card. Which of the cards it could hold is afflicted now isn't either.
            UnseenChanged(state, player);
            return;
        }
        // Cards a loop afflicted by their type (which of them the drawn card is isn't its profile's), one an earlier turn's end took off, a copy followed
        // through the piles by its profile, or a card an early draw hook already played: what the card is from here isn't followed.
        var fields = FieldsOf(state, player);
        if (state.DrawnCardLeftHand || FollowsCopies(card.Listens) || fields[SimKeys.AfflictionCleared(affliction)] != 0 || SimKeys.AfflictableTypes.Any(type => fields[SimKeys.CardsAfflicted(type)] != 0))
        {
            state.AutoPlaysUnknown = true;
            return;
        }
        var afflicted = card.WithAffliction(affliction);
        var id = state.DrawnCardId;
        state.DrawnCard = afflicted;
        if (state.PlayHandChanges is { } changes && player == (state.CurrentPlay?.Owner ?? Who.You))
        {
            var joined = new List<SimDrawGroup>(changes);
            var last = joined.FindLastIndex(group => group.Count == 1 && ReferenceEquals(group.Card, card));
            if (last >= 0) joined[last] = new SimDrawGroup(afflicted, Count: 1);
            state.PlayHandChanges = joined;
        }
        if (state.Player(player)!.AutoHand is { } hand && hand.FindIndex(handCard => handCard.Id == id) is >= 0 and var at)
            state.MutablePlayer(player).AutoHand = new List<SimHandCard>(hand) { [at] = hand[at].WithAffliction(affliction) };
        if (state.DrawRecord is { } record && record.FindLastIndex(draw => draw.Id == id) is >= 0 and var recorded)
            state.DrawRecord = new List<(SimDrawCard, int)>(record) { [recorded] = (afflicted, id) };
    }

    /// <summary>
    /// CardCmd.ClearAffliction of each of a player's cards with an affliction (a loop over PlayerCombatState.AllCards: Smoggy's as their turn ends): the
    /// marks of that affliction go, and the cards read with it have it no more (SimKeys.AfflictionCleared).
    /// </summary>
    internal static void ClearAfflictions(SimState state, int player, SimAffliction affliction)
    {
        if (!Who.IsPlayer(player) || state.Player(player) == null) return;
        foreach (var type in SimKeys.AfflictableTypes)
            if (FieldsOf(state, player)[SimKeys.CardsAfflicted(type)] == (int)affliction) SetField(state, player, SimKeys.CardsAfflicted(type), 0);
        SetField(state, player, SimKeys.AfflictionCleared(affliction), 1);
    }

    /// <summary>
    /// A player's card's affliction as the simulation has it (decision #475): its own as read, unless a loop took that one off their cards, else what a loop
    /// gave their cards of its type (AfflictCards; a card of a type the simulator doesn't name, what a loop over every card gave).
    /// </summary>
    public static SimAffliction AfflictionOf(SimState state, int player, SimCard card)
    {
        if (state.Player(player) == null) return card.Affliction;
        var fields = FieldsOf(state, player);
        var affliction = card.Affliction;
        if (affliction is not (SimAffliction.None or SimAffliction.Other) && fields[SimKeys.AfflictionCleared(affliction)] != 0) affliction = SimAffliction.None;
        if (affliction == SimAffliction.None) affliction = (SimAffliction)fields[SimKeys.CardsAfflicted(card.Type)];
        return affliction;
    }

    /// <summary>
    /// Hook.ShouldPlay of a card auto-played (CardCmd.AutoPlay): no listener says no (Smoggy's Smog cards, decision #475). One that says no keeps it from
    /// playing: it goes to its result pile unplayed.
    /// </summary>
    internal static bool ShouldPlay(SimState state, SimCardPlay play)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldPlay)) && !model.ShouldPlay(state, owner, play)) return false;
        return true;
    }

    /// <summary>
    /// A card's auto-play a listener's Hook.ShouldPlay keeps from playing (decision #475), its built plays' card asked (each play of one card is at
    /// another target, the same card). One built with no card is asked of no one: unknown where a listener answers ShouldPlay.
    /// </summary>
    internal static bool RefusesToPlay(SimState state, IReadOnlyList<SimPlay> plays)
    {
        if (plays.Count == 0) return false;
        if (plays[0].Card is { } card) return !ShouldPlay(state, card);
        if (AsksShouldPlay(state)) state.Unmodelled ??= "a card auto-played whose card a listener's ShouldPlay asks about isn't known";
        return false;
    }

    /// <summary>Some listener answers Hook.ShouldPlay.</summary>
    private static bool AsksShouldPlay(SimState state)
    {
        foreach (var (model, _) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldPlay))) return true;
        return false;
    }
}
