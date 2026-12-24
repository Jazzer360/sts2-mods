using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The card a relic or power replays as its owner's next turn starts (decision #910: AutoPlayLastPlayedStep, History Course's), read for a projection: the
/// last play its question to the fight's log finds on the turn going on (which is their last one by then), and how a copy of that card plays.
/// </summary>
public static partial class SimAdapter
{
    /// <summary>
    /// <paramref name="state"/> with each player's last plays read (SimPlayer.LastPlays), on a copy of its own; the state itself where nothing on the board
    /// replays one. Everyone sees each card played, so a teammate's is read as yours.
    /// </summary>
    private static SimState WithLastPlays(SimState state, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        SimState? read = null;
        Read(me, Who.You);
        var mates = Teammates(me, combat);
        for (var i = 0; i < mates.Count && i < state.Teammates.Count; i++) Read(mates[i], Who.Teammate(i));
        return read ?? state;

        void Read(Player player, int owner)
        {
            var queries = player.Relics.Select(relic => (AbstractModel)relic).Concat(player.Creature.Powers)
                .Select(model => SimModels.Get(model.GetType().Name)).OfType<ReadModel>().SelectMany(model => model.ReplaysLastPlayed).Distinct().ToList();
            if (queries.Count == 0) return;
            read ??= state.Clone();
            read.MutablePlayer(owner).LastPlays = queries.Select(query => new SimLastPlay(query, ReplayOf(query, player, owner, me, combat, ids), SimReplay.None)).ToArray();
        }
    }

    private static SimReplay ReplayOf(HistoryQuery query, Player player, int owner, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        try
        {
            if (HistoryLedger.LastPlayOfTurn(query, player, combat) is not { } card) return SimReplay.None;
            if (WorkedOutAsPlayed(card) is { } why) return new SimReplay(Card: null, $"{card.GetType().Name}, replayed as your next turn starts, {why}");
            return CopyPlays(card, player, owner, combat, ids) is { } built ? new SimReplay(built, Unknown: null)
                : new SimReplay(Card: null, $"{card.GetType().Name}, replayed as your next turn starts: its play isn't built");
        }
        catch (Exception exception)
        {
            ModEntry.Log.Detail($"[sim] the card replayed as the next turn starts couldn't be read: {exception.GetType().Name}: {exception.Message}");
            return new SimReplay(Card: null, "the card replayed as your next turn starts couldn't be read");
        }
    }

    /// <summary>
    /// What a card's play works out as it's played that the board read a turn earlier can't give (null: nothing): the X of its cost, the cards of its owner's
    /// hand or draw pile, the card it draws, a power's amount or a hit count or damage from a count the simulator doesn't keep, and what it turns into.
    /// </summary>
    private static string? WorkedOutAsPlayed(CardModel card)
    {
        var type = card.GetType();
        if (card.EnergyCost.CostsX || card.HasStarCostX) return "costs X, and what you'd have then isn't followed";
        if (ReadsHiddenCards(type, Array.Empty<SimAction>()) || DrawnCardReaderOf(type) != null) return "asks the cards in your hand or piles, which aren't followed there";
        if (card.TargetType == TargetType.AnyAlly) return "is aimed at a teammate at random";
        if (TurnsIntoAfterPlay(card) != null) return "turns into another card once played";
        var counted = card.DynamicVars.Values.Any(value => value is CalculatedVar and not (CalculatedDamageVar or CalculatedBlockVar))
            || CardPrograms.Of(type).Commands.Any(command => command.Command is { DeclaringType: "PowerCmd", Name: "Apply" }
                && command.Values.Any(value => value.Parts().Any(part => part is CardValue { Key: var key } ? card.DynamicVars.TryGetValue(key, out var named) && named is CalculatedVar
                    : part is QueryValue { ValueType: "Int32" or "Decimal" })));
        return counted ? "asks numbers worked out as the board was read" : null;
    }

    /// <summary>
    /// How a copy of <paramref name="card"/> plays by itself (CardModel.CreateDupe then CardCmd.AutoPlay, no target given; both branches): the card as it is
    /// now without Exhaust, from no hand, at each enemy for one aimed at one, gone once played (SimCard.Dupe). Read off a copy of the mod's own, in no pile and
    /// never added to the fight. Null when it can't be built; no plays for an Unplayable card.
    /// </summary>
    private static SimHandCard? CopyPlays(CardModel card, Player player, int owner, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        var copy = InCombat((CardModel)card.MutableClone());
        copy.ExhaustOnNextPlay = false;
        copy.RemoveKeyword(CardKeyword.Exhaust);
        if (FromPile(copy, card, player, combat, ids, owner) is not { } built) return null;
        foreach (var play in built.Plays)
        {
            if (play.Card is not { } cardPlay) return null;
            var dupe = cardPlay.Card with { Dupe = true, ExhaustsSelf = false };
            play.Card = cardPlay with { Card = dupe };
            play.Upgraded = null;
            play.Before = AboutCard(play.Before, dupe);
            play.Body = AboutCard(play.Body, dupe);
            // Exhausted by a keyword pass (never its own keyword: it lost it), a copy goes nowhere all the same.
            play.After = AboutCard(play.After, dupe).Where(action => action is not (CardEventAction { Event: CardEvent.Exhausted } or ExhaustedEnergyAction)).ToList();
        }
        return built;
    }
}
