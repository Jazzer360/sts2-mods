namespace SpireQoL.Sim;

// Cards afflicted by a loop of a model's code over its owner's cards (decision #475).

public static partial class SimEngine
{
    /// <summary>
    /// CardCmd.Afflict of each of a player's cards of a type with no affliction (a loop over PlayerCombatState.AllCards: Smoggy's Smog on their Skills):
    /// every card of theirs of that type with none then has it, kept on the player as one mark per type (SimKeys.CardsAfflicted, in their fields), what
    /// a card's affliction reads (AfflictionOf). Cards of that type already marked keep the affliction they have. Nothing for a creature with no player.
    /// </summary>
    internal static void AfflictCards(SimState state, int player, SimAffliction affliction, SimCardType type)
    {
        if (!Who.IsPlayer(player) || state.Player(player) == null) return;
        var key = SimKeys.CardsAfflicted(type);
        if (FieldsOf(state, player)[key] != 0) return;
        SetField(state, player, key, (int)affliction);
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
    /// gave their cards of its type (AfflictCards).
    /// </summary>
    public static SimAffliction AfflictionOf(SimState state, int player, SimCard card)
    {
        if (state.Player(player) == null) return card.Affliction;
        var fields = FieldsOf(state, player);
        var affliction = card.Affliction;
        if (affliction is not (SimAffliction.None or SimAffliction.Other) && fields[SimKeys.AfflictionCleared(affliction)] != 0) affliction = SimAffliction.None;
        if (affliction == SimAffliction.None && card.Type != SimCardType.None) affliction = (SimAffliction)fields[SimKeys.CardsAfflicted(card.Type)];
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

    /// <summary>
    /// An auto-play whose card the simulator doesn't hold (I Am Invincible off the top of the draw pile: its block only) while a loop of a model's code
    /// afflicted a player's cards and a listener answers ShouldPlay (decision #475): whether it plays isn't known.
    /// </summary>
    internal static void UnknownWhereAfflicted(SimState state, int player, string what)
    {
        if (!AsksShouldPlay(state) || state.Player(player) == null) return;
        var fields = FieldsOf(state, player);
        if (SimKeys.AfflictableTypes.Any(type => fields[SimKeys.CardsAfflicted(type)] != 0)) state.Unmodelled ??= $"{what}: its card may be afflicted by now, and a listener's ShouldPlay asks";
    }

    /// <summary>Some listener answers Hook.ShouldPlay.</summary>
    private static bool AsksShouldPlay(SimState state)
    {
        foreach (var (model, _) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldPlay))) return true;
        return false;
    }
}
