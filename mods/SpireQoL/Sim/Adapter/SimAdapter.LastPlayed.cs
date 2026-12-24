using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using Sts2Mods.Core.Game;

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
            read.MutablePlayer(owner).LastPlays = queries.Select(query => new SimLastPlay(query, ReplayOf(() => HistoryLedger.LastPlayOfTurn(query, player, combat), player, owner, combat, ids), SimReplay.None)).ToArray();
            // One of your hand's Attacks a pick plays as your turn ends is the last one then (decision #928). A teammate's hand isn't known.
            if (owner != Who.You || state.You.AutoHand is not { Count: > 0 } hand) return;
            var ahead = new List<SimReplayAhead>();
            foreach (var card in Sts2State.Hand(me))
                if (card.Type == CardType.Attack && hand.Find(handCard => handCard.Id == HandId(card)) is { } followed && ReplayOf(() => card, player, owner, combat, ids) is { Unknown: null } replay)
                    ahead.Add(new SimReplayAhead(followed, replay));
            read.MutablePlayer(owner).ReplaysAhead = ahead;
        }
    }

    /// <summary>The replay of the card <paramref name="found"/> gives (none: nothing is replayed); unknown where it can't be read.</summary>
    private static SimReplay ReplayOf(Func<CardModel?> found, Player player, int owner, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        try
        {
            if (found() is not { } card) return SimReplay.None;
            return ReplayOf(card, player, owner, combat, ids);
        }
        catch (Exception exception)
        {
            ModEntry.Log.Detail($"[sim] the card replayed as the next turn starts couldn't be read: {exception.GetType().Name}: {exception.Message}");
            return new SimReplay(Card: null, "the card replayed as your next turn starts couldn't be read");
        }
    }

    /// <summary>
    /// How a copy of <paramref name="card"/> plays as its owner's next turn starts (decision #928), with what its code leaves to the engine: the hooks its
    /// commands on cards and piles tell, whether its attacks' numbers were worked out on this board from what isn't followed until then, and the least its
    /// calculated damage can be.
    /// </summary>
    private static SimReplay ReplayOf(CardModel card, Player player, int owner, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        SimReplay Unknown(string why) => new(Card: null, $"{card.GetType().Name}, replayed as your next turn starts, {why}");
        if (WorkedOutAsPlayed(card) is { } why) return Unknown(why);
        if (CopyPlays(card, player, owner, combat, ids) is not { } built) return new SimReplay(Card: null, $"{card.GetType().Name}, replayed as your next turn starts: its play isn't built");
        var numbersUnknown = NumbersWorkedOutAsPlayed(card);
        if (numbersUnknown && built.Plays.Any(play => !HasEveryAttack(card, play)) || GivesACountedPower(card) && built.Plays.Any(play => !CountsItsPowers(play)))
            return Unknown("asks numbers worked out as the board was read");
        var left = ReadModels.LeftOutTells(card.GetType(), "OnPlay", RuntimeCode.Read);
        return new SimReplay(built, Unknown: null)
        {
            LeftOutTells = left.Tells, NotIntoTheDeck = left.NotIntoTheDeck,
            NumbersUnknown = numbersUnknown,
            LeastDamage = LeastDamage(card),
        };
    }

    /// <summary>A card whose hits come from its X, the cards of your hand or draw pile, or a calculated count (CalculatedVar: Finisher's, Barrage's).</summary>
    private static bool NumbersWorkedOutAsPlayed(CardModel card) => card.EnergyCost.CostsX || card.HasStarCostX || ReadsHiddenCards(card.GetType(), Array.Empty<SimAction>())
        || card.DynamicVars.Values.Any(value => value is CalculatedVar and not (CalculatedDamageVar or CalculatedBlockVar));

    /// <summary>
    /// The play holds an attack for each its card's code makes, each hit's damage the card's own (or asked as calculated): a count of 0 on this board leaves none
    /// out, and no number of the board's is taken for the card's.
    /// </summary>
    private static bool HasEveryAttack(CardModel card, SimPlay play)
    {
        var attacks = play.Body.SelectMany(action => action is WhenAction tested ? tested.Then : new[] { action }).OfType<AttackAction>().ToList();
        return attacks.Count >= CardPrograms.Of(card.GetType()).Commands.Count(command => command.Command is { DeclaringType: "DamageCmd", Name: "Attack" } or { DeclaringType: "CreatureCmd", Name: "Damage" })
            && attacks.All(attack => attack.Damage.Base == 0m || attack.Damage.Multiplied != null || card.DynamicVars.Values.Any(value => value is DamageVar && value.BaseValue == attack.Damage.Base));
    }

    /// <summary>A PowerCmd.Apply of the card's whose amount is counted as it runs.</summary>
    private static bool GivesACountedPower(CardModel card) => CardPrograms.Of(card.GetType()).Commands.Any(command => command.Command is { DeclaringType: "PowerCmd", Name: "Apply" }
        && command.Values.Any(value => value.Parts().Any(part => part is CardValue { Key: var key } ? card.DynamicVars.TryGetValue(key, out var named) && named is CalculatedVar
            : part is QueryValue { ValueType: "Int32" or "Decimal" })));

    /// <summary>Every power the play gives is of an amount the simulator counts as it runs (the target's own, what the attack dealt, a block): none is the board's number.</summary>
    private static bool CountsItsPowers(SimPlay play) => play.Body.SelectMany(action => action is WhenAction tested ? tested.Then : new[] { action }).OfType<ApplyPowerAction>().ToList() is { Count: > 0 } given
        && given.TrueForAll(power => power.CopiesOwn || power.CopiesTarget || power.TargetsAmountOf != null || power.Multiplied != null || power.FromAttackDealt || power.FromBlockGained || power.FromOwnBlock);

    /// <summary>The least a card's calculated damage can be: its CalculationBase, where each one it counts adds to it (CalculatedVar.Calculate: base + extra × count); 0 otherwise.</summary>
    private static decimal LeastDamage(CardModel card) =>
        card.DynamicVars.Values.OfType<ExtraDamageVar>().FirstOrDefault() is { BaseValue: >= 0m } && card.DynamicVars.Values.OfType<CalculationBaseVar>().FirstOrDefault() is { } least ? least.BaseValue : 0m;

    /// <summary>
    /// What a card's play does that can't be followed as your next turn starts, whatever its numbers (null: nothing): a teammate at random, the card it draws,
    /// what it turns into.
    /// </summary>
    private static string? WorkedOutAsPlayed(CardModel card)
    {
        var type = card.GetType();
        if (DrawnCardReaderOf(type) != null) return "asks the card it draws, which isn't followed there";
        if (card.TargetType == TargetType.AnyAlly) return "is aimed at a teammate at random";
        return TurnsIntoAfterPlay(card) != null ? "turns into another card once played" : null;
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
