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
    private static SimUnseenCards? UnseenCardsOf(SimPlayer player, Player teammate, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int owner)
    {
        if (player.Stampede <= 0 && player.Simpleton <= 0) return null;
        var skills = player.Simpleton > 0;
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
            var kinds = new Dictionary<string, (CardModel Card, int InHand, int Discarded)>();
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
                var kind = KindOf(card);
                var (first, inHand, outOfIt) = kinds.GetValueOrDefault(kind, (card, 0, 0));
                kinds[kind] = (first, inHand + (isOut ? 0 : 1), outOfIt + (isOut ? 1 : 0));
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
            foreach (var (_, (card, inHand, discarded)) in unknown != null ? Enumerable.Empty<KeyValuePair<string, (CardModel, int, int)>>() : kinds.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                var played = UnseenCard(card, teammate, combat, ids, owner);
                if (inHand > 0) cards.Add(new SimUnseenCard(number, played, inHand, SimUnseenPlace.MaybeInHand));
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
    /// changes as it's drawn, is unknown.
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
            if (ReadsHiddenCards(card.GetType(), play.Body) || ChangesAsDrawn(card.GetType())) play.Body = new List<SimAction> { new NotModelledAction(UnseenReadsHiddenCards) };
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

    private static readonly ConcurrentDictionary<(Type Type, PileType Pile), int> ReadsPiles = new();

    internal static bool ReadsPile(Type type, PileType pile) => PileReads(type, pile) > 0;

    /// <summary>
    /// How many places in the class's own code ask for the cards of a player's <paramref name="pile"/> (PileType.X.GetPile, PlayerCombatState's own), in any of its
    /// methods: what it reads there, or takes from there, by its code alone (kept per class).
    /// </summary>
    private static int PileReads(Type type, PileType pile) => ReadsPiles.GetOrAdd((type, pile), static asked =>
    {
        try
        {
            var reads = 0;
            foreach (var holder in CardCode.NestedTypes(asked.Type).Prepend(asked.Type))
                foreach (var method in holder.GetMethods(EveryMember))
                {
                    var code = RuntimeCode.Read(method);
                    for (var i = 0; i < code.Count; i++)
                    {
                        if (!code[i].IsCall || code[i].Member is not { } called) continue;
                        if (called.DeclaringType == nameof(PlayerCombatState) && called.Name == (asked.Pile == PileType.Hand ? "get_Hand" : "get_" + asked.Pile + "Pile")) reads++;
                        if (called.Name != nameof(PileTypeExtensions.GetPile)) continue;
                        // Its pile is the constant loaded before it (and its player between: a load or a property or two); one not told is any.
                        long? told = null;
                        for (var back = i - 1; back >= 0 && back >= i - 6 && told == null; back--) told = code[back].Integer;
                        if (told == null || told == (long)asked.Pile) reads++;
                    }
                }
            return reads;
        }
        catch
        {
            return int.MaxValue; // unreadable: it may
        }
    });

    /// <summary>
    /// A card whose play reads which cards are in its owner's hand or draw pile (its code asks for the pile), which only they know. Not one that asks for the
    /// hand only to take any card of it at random (<paramref name="body"/>: what the play was built to do).
    /// </summary>
    internal static bool ReadsHiddenCards(Type card, IReadOnlyList<SimAction> body) =>
        PileReads(card, PileType.Draw) > 0 || PileReads(card, PileType.Hand) is > 0 and var reads && !(reads == 1 && body.OfType<TakeFromHandAction>().Any(TakesAnyCard));

    /// <summary>One of the hand's cards at random, whichever they are (Cinder's exhaust): what follows is the same for any of them.</summary>
    private static bool TakesAnyCard(TakeFromHandAction take) => take is { Way: HandTakeWay.Random, Filter: null };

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
