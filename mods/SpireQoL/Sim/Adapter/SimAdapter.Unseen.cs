using System.Collections.Concurrent;
using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Cards;
using SpireQoL.Procs;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

public static partial class SimAdapter
{
    /// <summary>Why a teammate's end-of-turn pick is unknown: a card of theirs that only they know of (made by a roll or a choice, never played) may be in their hand.</summary>
    internal const string UnseenMadeCard = "a teammate's end-of-turn auto-play from their hand, which may hold a card made this fight that only they know of";

    /// <summary>Why a teammate's end-of-turn pick is unknown: a card of theirs changed this fight in a way only they know of may be in their hand.</summary>
    internal const string UnseenChangedCard = "a teammate's end-of-turn auto-play from their hand, which may hold a card changed this fight in a way only they know of";

    /// <summary>Why the play of a card a teammate may hold is unknown: what it does reads the cards of their hand or of their draw pile, which only they know.</summary>
    internal const string UnseenReadsHiddenCards = "a teammate's end-of-turn auto-play of a card that reads the cards in their hand or draw pile";

    /// <summary>
    /// The cards a teammate's hand could hold as another player knows them (decision #892: SimPlayer.Unseen), for their Stampede and Simpleton; null where they
    /// have neither (<paramref name="player"/>: their state, their powers read). What you know of their cards: their deck (upgrades and enchantments: the game
    /// shows it), every card they played, the cards their plays make for certain, and how many cards their hand holds. Not which pile a card is in: the game
    /// shows a teammate's card only as it's played, never their draws, their discards, what an effect takes from a pile or upgrades. So a card is known not to be
    /// in their hand only while it lies where its own play sent it (OutSince), and every other card of theirs may be there, whichever pile it's really in:
    /// what this gives is the same for any two hands you couldn't tell apart (UnseenCardsTests).
    /// </summary>
    private static SimUnseenCards? UnseenCardsOf(SimPlayer player, Player teammate, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner) =>
        player.Stampede <= 0 && player.Simpleton <= 0 ? null : UnseenCards(teammate, skills: player.Simpleton > 0, combat, ids, owner, handUpgraded: false);

    /// <summary>
    /// What an upgrade of a teammate's whole hand makes of the cards it could hold (Blessing of the Forge thrown at them, decision #922): each upgraded where it's
    /// in their hand, as it was where it's in their draw pile. Null where they have no auto-play from their hand.
    /// </summary>
    private static UnseenUpgrade? UnseenUpgraded(Player teammate, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner)
    {
        var skills = SimpletonOf?.Invoke(teammate.Creature) > 0;
        if (!skills && teammate.Creature.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.StampedePower>() <= 0) return null;
        return UnseenCards(teammate, skills, combat, ids, owner, handUpgraded: false) is { } before && UnseenCards(teammate, skills, combat, ids, owner, handUpgraded: true) is { } after
            ? new UnseenUpgrade(before, after) : null;
    }

    private static SimUnseenCards? UnseenCards(Player teammate, bool skills, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner, bool handUpgraded)
    {
        try
        {
            var log = new UnseenLog(teammate, combat);
            var all = new List<(CardModel Card, bool Out)>();
            foreach (var pile in teammate.PlayerCombatState!.AllPiles)
                foreach (var card in pile.Cards) all.Add((card, pile.Type != PileType.Hand && log.StillWhereItWasPlayedTo(card, pile.Type)));
            string? unknown = null;
            // An upgrade in the fight says a card of theirs was upgraded, not which (Armaments' pick, Aggression's random Attack): each may be either.
            var upgraded = all.Any(entry => entry.Card.DeckVersion is { } inDeck && entry.Card.CurrentUpgradeLevel != inDeck.CurrentUpgradeLevel);
            var afflicted = all.Select(entry => entry.Card.Affliction?.GetType()).Distinct().Count() > 1;
            var kinds = new Dictionary<string, (CardModel Card, int InHand, int Drawable, int Discarded)>();
            var others = 0;
            var othersDiscarded = 0;
            void Add(CardModel card, bool isOut, bool discarded)
            {
                if (isOut && !discarded) return; // exhausted, or being played: no shuffle brings it back
                if (BoardReads.Keywords(card).Contains(CardKeyword.Unplayable) || !skills && card.Type != CardType.Attack)
                {
                    if (isOut) othersDiscarded++;
                    else others++;
                    return;
                }
                var upgradedInHand = handUpgraded && !isOut && SafeBool(() => card.IsUpgradable);
                Count(card, inHand: isOut || upgradedInHand ? 0 : 1, drawable: upgradedInHand ? 1 : 0, discarded: isOut ? 1 : 0);
                if (upgradedInHand) Count(InCombat(UpgradedCopy.Of(card)), inHand: 1, drawable: 0, discarded: 0);
            }
            void Count(CardModel card, int inHand, int drawable, int discarded)
            {
                var kind = KindOf(card);
                (CardModel Card, int InHand, int Drawable, int Discarded) had = kinds.GetValueOrDefault(kind, (card, 0, 0, 0));
                kinds[kind] = (had.Card, had.InHand + inHand, had.Drawable + drawable, had.Discarded + discarded);
            }
            foreach (var (card, isOut) in all)
            {
                var discarded = isOut && card.Pile?.Type == PileType.Discard;
                if (isOut && !discarded) continue;
                if (!isOut && !log.IsKnown(card)) unknown ??= UnseenMadeCard;
                if (!isOut && afflicted) unknown ??= UnseenChangedCard;
                Add(card, isOut, discarded);
                if (!upgraded || isOut || card.DeckVersion is not { } deck) continue;
                // The card as the deck has it and upgraded once: the other of the two from what it really is.
                if (card.CurrentUpgradeLevel == deck.CurrentUpgradeLevel && SafeBool(() => card.IsUpgradable)) Add(InCombat(UpgradedCopy.Of(card)), isOut: false, discarded: false);
                else if (card.CurrentUpgradeLevel == deck.CurrentUpgradeLevel + 1) Add(InCombat((CardModel)deck.MutableClone()), isOut: false, discarded: false);
                else if (card.CurrentUpgradeLevel != deck.CurrentUpgradeLevel) unknown ??= UnseenChangedCard;
            }
            foreach (var (card, isOut) in all)
                if (!isOut && unknown == null && ChangedUnseen(card)) unknown = UnseenChangedCard;
            // A deck card in no pile that was never played: turned into another card in a hand only they saw (Primal Force), or gone.
            var here = all.Select(entry => entry.Card.DeckVersion).OfType<CardModel>().ToHashSet<CardModel>(ReferenceEqualityComparer.Instance);
            if (teammate.Deck.Cards.Any(card => !here.Contains(card) && !log.PlayedFromDeck(card))) unknown ??= UnseenChangedCard;
            var cards = new List<SimUnseenCard>();
            // In an order that says nothing of where a card is: by what they are.
            var number = 0;
            foreach (var (_, (card, inHand, drawable, discarded)) in unknown != null ? Enumerable.Empty<KeyValuePair<string, (CardModel, int, int, int)>>() : kinds.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                var played = UnseenCard(card, teammate, combat, ids, owner);
                if (inHand > 0) cards.Add(new SimUnseenCard(number, played, inHand, SimUnseenPlace.MaybeInHand));
                if (drawable > 0) cards.Add(new SimUnseenCard(number, played, drawable, SimUnseenPlace.DrawPile));
                if (discarded > 0) cards.Add(new SimUnseenCard(number, played, discarded, SimUnseenPlace.DiscardPile));
                number++;
            }
            return new SimUnseenCards(cards) { Others = others, OthersDiscarded = othersDiscarded, Unknown = unknown };
        }
        catch
        {
            return null; // unreadable: their pick is unknown (SimEngine.TeammatesPickUnknown)
        }
    }

    /// <summary>
    /// A card a teammate's hand could hold, as its auto-play from there plays it: its plays built from the card wherever it is, as if in the hand (the one id
    /// every such card has: SimUnseenCards.HandId), with nothing of its place in them. One whose play reads the cards of their hand or their draw pile, or that
    /// changes as it's drawn, is unknown; how many cards are there everyone knows, so one that reads or takes them by number alone isn't (decision #922).
    /// </summary>
    private static SimHandCard UnseenCard(CardModel card, Player teammate, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner)
    {
        var plays = AutoPlays(card, teammate, combat, ids, owner);
        foreach (var play in plays)
        {
            FromNoHand(play);
            play.HandCard = SimUnseenCards.HandId;
            play.HandDelta = -1;
            // Whether another card of their hand costs anything (Mummified Hand's) isn't known: it may.
            if (play.Card is { } cardPlay)
            {
                var asUnseen = cardPlay.Card with { HandId = SimUnseenCards.HandId, OthersInHandCost = true };
                play.Card = cardPlay with { Card = asUnseen };
                play.Before = AboutCard(play.Before, asUnseen);
                play.Body = AboutCard(play.Body, asUnseen);
                play.After = AboutCard(play.After, asUnseen);
            }
            play.Body = ReadsHiddenCards(card.GetType(), play.Body) || ChangesAsDrawn(card.GetType())
                ? new List<SimAction> { new NotModelledAction(UnseenReadsHiddenCards) }
                : play.Body.Select(OfAHandNotSeen).ToList();
        }
        return new SimHandCard
        {
            Id = SimUnseenCards.HandId, Name = card.GetType().Name, IsAttack = card.Type == CardType.Attack,
            Cost = card.EnergyCost.CostsX ? SimHandCard.XCost : card.EnergyCost.GetWithModifiers(CostModifiers.None),
            LocalCost = LocalCostOf(card), LocalStarCost = LocalStarCostOf(card),
            // A cost changed on the card itself: which card's was isn't known to others.
            CostUnknown = card.EnergyCost.HasLocalModifiers ? UnseenChangedCard : null,
            CostsBeforeModifiers = CostsBeforeModifiersOf(card), Card = SimReaders.CostedFacts(card) with { HandId = SimUnseenCards.HandId }, Plays = plays,
        };
    }

    /// <summary>What a play does to its own card (its exhaust, told to the hooks), with <paramref name="card"/> for it.</summary>
    private static List<SimAction> AboutCard(List<SimAction> actions, SimCard card) => actions.Select(action => action switch
    {
        CardEventAction { Card: { } own } told when own.HandId != card.HandId && own.Name == card.Name => told with { Card = card },
        ExhaustedEnergyAction exhausted when exhausted.Card.Name == card.Name => exhausted with { Card = card },
        _ => action,
    }).ToList();

    /// <summary>What a card is to whoever sees it: its class, its upgrades, its enchantment and its numbers. Two of one kind play alike.</summary>
    private static string KindOf(CardModel card)
    {
        var enchantment = card.Enchantment;
        return $"{card.GetType().Name}+{card.CurrentUpgradeLevel}/{enchantment?.GetType().Name}:{enchantment?.Amount}:{enchantment?.Status}/{NumbersOf(card)}/{(card.EnergyCost.HasLocalModifiers ? LocalCostOf(card) : null)}";
    }

    private static string NumbersOf(CardModel card) => ChangesAsDrawn(card.GetType()) ? "as drawn"
        : string.Join(",", card.DynamicVars.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => $"{entry.Key}={entry.Value.BaseValue}"));

    /// <summary>
    /// A deck card of theirs whose copy in the fight isn't what its deck card would be, in a way nobody else saw: another enchantment, replays, or numbers its
    /// own plays don't grow (Kingly Punch's, raised as it's drawn). Its own plays' growth (Rampage's: Procs/PlayGrowth) is one you watch.
    /// </summary>
    private static bool ChangedUnseen(CardModel card)
    {
        if (card.DeckVersion is not { } deck) return false;
        if (card.Enchantment?.GetType() != deck.Enchantment?.GetType() || card.BaseReplayCount != deck.BaseReplayCount) return true;
        var expected = card.CurrentUpgradeLevel == deck.CurrentUpgradeLevel ? deck : UpgradedCopy.Of(deck);
        if (card.CurrentUpgradeLevel != expected.CurrentUpgradeLevel) return true;
        if (NumbersOf(card) == NumbersOf(expected)) return false;
        var growth = PlayGrowth.OwnOf(card);
        return growth is { Damage: 0m, Block: 0m, Unreadable: false };
    }

    /// <summary>A copy of a card in no pile, read as one in the fight (CardModel.CombatState: the game's own mark for an upgrade previewed in a fight).</summary>
    private static CardModel InCombat(CardModel copy)
    {
        copy.UpgradePreviewType = CardUpgradePreviewType.Combat;
        return copy;
    }

    private const BindingFlags EveryMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<(Type Type, PileType Pile), (int Reads, int OfCards)> ReadsPiles = new();

    internal static bool ReadsPile(Type type, PileType pile) => PileReads(type, pile).Reads > 0;

    /// <summary>
    /// How many places in the class's own code ask for a player's <paramref name="pile"/> (PileType.X.GetPile, PlayerCombatState's own), in any of its methods:
    /// what it reads there, or takes from there, by its code alone (kept per class); and how many of them ask for its cards, not only how many it holds
    /// (OnlyCounts).
    /// </summary>
    private static (int Reads, int OfCards) PileReads(Type type, PileType pile) => ReadsPiles.GetOrAdd((type, pile), static asked =>
    {
        try
        {
            var reads = 0;
            var ofCards = 0;
            void Asked(IReadOnlyList<CodeOp> code, int at)
            {
                reads++;
                if (!OnlyCounts(asked.Type, code, at)) ofCards++;
            }
            foreach (var holder in CardCode.NestedTypes(asked.Type).Prepend(asked.Type))
                foreach (var method in holder.GetMethods(EveryMember))
                {
                    var code = RuntimeCode.Read(method);
                    for (var i = 0; i < code.Count; i++)
                    {
                        if (!code[i].IsCall || code[i].Member is not { } called) continue;
                        if (called.DeclaringType == nameof(PlayerCombatState) && called.Name == (asked.Pile == PileType.Hand ? "get_Hand" : "get_" + asked.Pile + "Pile")) Asked(code, i);
                        if (called.Name != nameof(PileTypeExtensions.GetPile)) continue;
                        // Its pile is the constant loaded before it (and its player between: a load or a property or two); one not told is any.
                        long? told = null;
                        for (var back = i - 1; back >= 0 && back >= i - 6 && told == null; back--) told = code[back].Integer;
                        if (told == null || told == (long)asked.Pile) Asked(code, i);
                    }
                }
            return (reads, ofCards);
        }
        catch
        {
            return (int.MaxValue, int.MaxValue); // unreadable: it may
        }
    });

    /// <summary>
    /// The pile asked for at <paramref name="at"/> is only counted: its Cards' Count right after (Mind Blast's draw pile, Precise Cut's hand), or their number
    /// under a test that asks nothing of a card but whether it's this one (Fiend Fire's hits: c => c != card).
    /// </summary>
    private static bool OnlyCounts(Type type, IReadOnlyList<CodeOp> code, int at)
    {
        if (at + 2 >= code.Count || code[at + 1].Member?.Name != "get_Cards") return false;
        if (code[at + 2] is { IsCall: true, Member: { } first } && (first.Name == "get_Count" || first is { Name: nameof(Enumerable.Count), ParameterCount: 1 })) return true;
        CodeMember? test = null;
        for (var i = at + 2; i < code.Count && i <= at + 8; i++)
        {
            if (code[i].OpCode == System.Reflection.Emit.OpCodes.Ldftn) test = code[i].Member;
            else if (code[i] is { IsCall: true, Member: { } called } && code[i].OpCode != System.Reflection.Emit.OpCodes.Newobj)
                return test != null && called is { Name: nameof(Enumerable.Count), ParameterCount: 2 }
                    && CardCode.NestedTypes(type).Prepend(type).SelectMany(holder => holder.GetMethods(EveryMember)).Where(method => method.Name == test.Name).ToList() is { Count: 1 } tests
                    && !RuntimeCode.Read(tests[0]).Any(instruction => instruction.IsCall);
        }
        return false;
    }

    /// <summary>
    /// A card whose play reads which cards are in its owner's hand or draw pile (its code asks for the pile's cards, not only their number), which only they
    /// know. Not one that asks for the hand's cards only to do to them what's followed without knowing them (<paramref name="body"/>, what the play was built
    /// to do: OfAHandNotSeen).
    /// </summary>
    internal static bool ReadsHiddenCards(Type card, IReadOnlyList<SimAction> body) =>
        PileReads(card, PileType.Draw).OfCards > 0 || PileReads(card, PileType.Hand).OfCards is > 0 and var asked && asked > body.Count(action => FollowedUnseen(action));

    /// <summary>
    /// What a play does to the cards of its owner's hand that's followed by their number (decision #922): a take of them (Cinder's one at random, Fiend Fire's
    /// all, Thrash's Attack), a change of their costs or an upgrade (which only a later pick of theirs could read: SimPlayer.Unseen).
    /// </summary>
    private static bool FollowedUnseen(SimAction action) => action is TakeFromHandAction { FromDrawPile: false, FromEveryPile: false, OntoDrawTop: null, EventIfNot: null }
        or ChangeCostsAction { Of: CostsOf.EveryInHand } or UpgradeCardsAction { Piles: UpgradedPiles.Hand };

    /// <summary>
    /// A take from a hand whose cards aren't known, by number alone: nothing of the cards really there. One that takes only some kind of card, or as many as its
    /// player chooses, may find any number of them (TakeFromHandAction.AnyNumber). Nor a number the board gave what the simulator counts itself as it runs
    /// (Precise Cut's hand, Fiend Fire's hits): whether the card itself was in the hand then would show in it.
    /// </summary>
    private static SimAction OfAHandNotSeen(SimAction action) => action switch
    {
        TakeFromHandAction take => take with
        {
            Filter = null, Matching = 0, ChoosesHowMany = false, AnyNumber = take.Filter != null || take.ChoosesHowMany, PickedFrom = null, UnfollowedExhaust = null,
            ActingWhenExhausted = null, TurnEndTaken = null, SlyInHand = false,
        },
        AttackAction attack => attack with
        {
            Hits = attack.HitsFrom == SimCount.CardsTaken ? 0 : attack.Hits,
            Damage = attack.Damage.Multiplied != null ? attack.Damage with { BaseOn = new Dictionary<int, decimal>() } : attack.Damage,
        },
        AutoPlayFromDrawAction { CountFrom: SimCount.CardsTaken } autoPlay => autoPlay with { Count = 0 },
        _ => action,
    };

    private static readonly ConcurrentDictionary<Type, bool> DrawnChanges = new();

    /// <summary>A card with a hook of its own on being drawn (Kingly Punch's damage): what it is by now says whether they drew it, which only they know.</summary>
    internal static bool ChangesAsDrawn(Type card) => DrawnChanges.GetOrAdd(card, static asked =>
        asked.GetMethods(EveryMember).Any(method => method.Name.StartsWith(nameof(AbstractModel.AfterCardDrawn), StringComparison.Ordinal)));

    /// <summary>What a teammate's cards were seen doing, from the fight's log (CombatHistory): each one's last play, and the last thing that could have taken a card back.</summary>
    private sealed class UnseenLog
    {
        private readonly Dictionary<CardModel, (int At, bool ThisTurn)> _played = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<CardModel, int> _drawn = new(ReferenceEqualityComparer.Instance);
        /// <summary>The cards made as a copy of the card in play, by its own play (Anger): everyone saw which.</summary>
        private readonly HashSet<CardModel> _copiesOfThePlay = new(ReferenceEqualityComparer.Instance);
        private readonly int _takenFromDiscard = -1, _takenFromExhaust = -1;
        /// <summary>A power or a relic of theirs that takes cards from a pile (Aggression's random Attack as their turn starts): when it last could have.</summary>
        private readonly bool _discardTakenEachTurn, _discardTakenAnyTime, _exhaustTakenEachTurn, _exhaustTakenAnyTime;

        public UnseenLog(Player teammate, ICombatState combat)
        {
            CardModel? playing = null;
            var entries = CombatManager.Instance.History.Entries;
            var at = -1;
            foreach (var entry in entries)
            {
                at++;
                switch (entry)
                {
                    case CardPlayStartedEntry started:
                        playing = started.CardPlay.Card;
                        break;
                    case CardPlayFinishedEntry finished:
                    {
                        var card = finished.CardPlay.Card;
                        playing = null;
                        if (ReadsPile(card.GetType(), PileType.Discard)) _takenFromDiscard = at;
                        if (ReadsPile(card.GetType(), PileType.Exhaust)) _takenFromExhaust = at;
                        if (card.Owner == teammate) _played[card] = (at, entry.HappenedThisTurn(combat));
                        break;
                    }
                    case CardDrawnEntry drawn when drawn.Card.Owner == teammate:
                        _drawn[drawn.Card] = at;
                        break;
                    case CardGeneratedEntry made when made.Card.Owner == teammate && playing != null && ReferenceEquals(made.Card.CloneOf, playing):
                        _copiesOfThePlay.Add(made.Card);
                        break;
                    case PotionUsedEntry used:
                        if (ReadsPile(used.Potion.GetType(), PileType.Discard)) _takenFromDiscard = at;
                        if (ReadsPile(used.Potion.GetType(), PileType.Exhaust)) _takenFromExhaust = at;
                        break;
                }
            }
            foreach (var model in teammate.Creature.Powers.Cast<AbstractModel>().Concat(teammate.Relics))
            {
                var type = model.GetType();
                if (ReadsPile(type, PileType.Discard)) (_discardTakenEachTurn, _discardTakenAnyTime) = (true, _discardTakenAnyTime || !ActsOnlyAsATurnStarts(type));
                if (ReadsPile(type, PileType.Exhaust)) (_exhaustTakenEachTurn, _exhaustTakenAnyTime) = (true, _exhaustTakenAnyTime || !ActsOnlyAsATurnStarts(type));
            }
        }

        /// <summary>
        /// The card lies where its own last play sent it, and everyone knows: no draw of it since (a shuffle first), and nothing played or used since, no power
        /// or relic of theirs, that takes a card from that pile (which one, only they saw). A card being played too.
        /// </summary>
        public bool StillWhereItWasPlayedTo(CardModel card, PileType pile)
        {
            if (pile == PileType.Play) return true;
            if (pile is not (PileType.Discard or PileType.Exhaust) || !_played.TryGetValue(card, out var played)) return false;
            if (_drawn.TryGetValue(card, out var drawn) && drawn > played.At) return false;
            var (taken, eachTurn, anyTime) = pile == PileType.Discard ? (_takenFromDiscard, _discardTakenEachTurn, _discardTakenAnyTime) : (_takenFromExhaust, _exhaustTakenEachTurn, _exhaustTakenAnyTime);
            return taken <= played.At && !anyTime && (!eachTurn || played.ThisTurn);
        }

        /// <summary>
        /// A card everyone knows of: one of a deck, one played this fight, a copy its own play made (Anger), or one no roll or choice makes (a token, a Status or
        /// a Curse: what makes one says which).
        /// </summary>
        public bool IsKnown(CardModel card) =>
            card.DeckVersion != null || _played.ContainsKey(card) || _copiesOfThePlay.Contains(card) || card.Rarity is CardRarity.Token or CardRarity.Status or CardRarity.Curse;

        /// <summary>Every hook the class answers is a turn's start.</summary>
        private static bool ActsOnlyAsATurnStarts(Type type) => TurnStartOnly.GetOrAdd(type, static asked =>
            asked.GetMethods(EveryMember).Where(method => method.IsVirtual && method.GetBaseDefinition().DeclaringType == typeof(AbstractModel) && method.ReturnType == typeof(System.Threading.Tasks.Task))
                .All(method => method.Name.Contains("TurnStart", StringComparison.Ordinal)));

        private static readonly ConcurrentDictionary<Type, bool> TurnStartOnly = new();

        /// <summary>A deck card's copy in the fight was played.</summary>
        public bool PlayedFromDeck(CardModel deckCard) => _played.Keys.Any(card => ReferenceEquals(card.DeckVersion, deckCard));
    }
}
