namespace SpireQoL.Sim;

public static partial class SimEngine
{
    /// <summary>CardPile.MaxCardsInHand.</summary>
    public const int MaxHand = 10;

    /// <summary>
    /// The room in a player's hand (decision #189): CardPile.MaxCardsInHand less the cards there, the ones being played having left. The
    /// one place the hand's size is held to its most: a draw stops at none (CardPileCmd.Draw), a card added with none goes to the discard
    /// pile instead (CardPileCmd.Add), and a card's own count of your hand's room reads it (SimCount.HandRoom).
    /// </summary>
    internal static int RoomIn(SimPlayer player) => Math.Max(0, MaxHand - (player.HandCount - player.PlayingFromHand));

    /// <summary>
    /// Why an outcome is unknown when it reads a hand holding a card you may have skipped (decision #408): your pick of whether to take it, nothing
    /// past it to check (decision #581, the owner's call), as a count you choose is (decision #578).
    /// </summary>
    internal const string SkippedPickUnknown = "you choose whether to take the card it offers, and what follows reads your hand's size";

    /// <summary>Why an outcome is unknown when something acts on a card made that you may skip taking (decision #408): your pick too (decision #581).</summary>
    internal const string SkippedPickActedOn = "you choose whether to take the card it offers, and something acts on a card made";

    /// <summary>
    /// Why an outcome is unknown when it reads a hand the turn's end flush may have taken cards of (decision #707: SimPlayer.MaybeFlushed): which cards kept
    /// Retain isn't followed card by card (the owner's call: Retain a range, not per card).
    /// </summary>
    internal const string RetainedUnknown = "the hand's flush as your turn ended kept the cards with Retain, which the simulation doesn't follow card by card, and what follows reads your hand's size";

    /// <summary>
    /// Cards in the hand that may not be there (SimPlayer.MaybeSkipped: you may have skipped taking them; SimPlayer.MaybeFlushed: the turn's end flush may
    /// have taken them), never more than the hand holds.
    /// </summary>
    private static int MaybeSkippedIn(SimPlayer player) => Math.Min(player.MaybeSkipped + player.MaybeFlushed, Math.Max(0, player.HandCount - player.PlayingFromHand));

    /// <summary>Why a read of a hand that may hold fewer cards (MaybeSkippedIn) is unknown: the flush's Retain where it may have taken some, else your pick.</summary>
    private static string HandUnsure(SimPlayer player) => player.MaybeFlushed > 0 ? RetainedUnknown : SkippedPickUnknown;

    /// <summary>
    /// The room in a player's hand for <paramref name="wanted"/> cards (RoomIn), read where it decides something (decision #408): when a card you may
    /// have skipped taking is in it and the room falls short of what's wanted, skipping it would have left more: unknown.
    /// </summary>
    internal static int RoomFor(SimState state, SimPlayer player, int wanted)
    {
        var room = RoomIn(player);
        if (room < wanted && MaybeSkippedIn(player) > 0) state.Unmodelled ??= HandUnsure(player);
        return room;
    }

    /// <summary>
    /// The hand's size is read where its number decides something (decision #408: a count of the hand, Regret, Pael's Eye, a hook's count of its
    /// owner's hand): unknown while a card you may have skipped taking is in it. Gives the player back, for the read.
    /// </summary>
    internal static SimPlayer ReadsHandSize(SimState state, SimPlayer player)
    {
        if (MaybeSkippedIn(player) > 0) state.Unmodelled ??= HandUnsure(player);
        return player;
    }

    /// <summary>
    /// A take from the hand of <paramref name="most"/> cards out of <paramref name="pool"/> (decision #408): with a card you may have skipped in the
    /// hand, how many it takes is unknown when the pool without it would fall short (every card of the hand, or a pool no bigger than the take).
    /// </summary>
    internal static void TakeReadsHandSize(SimState state, SimPlayer player, int pool, int most, bool every)
    {
        if (pool > 0 && (every || pool <= most) && MaybeSkippedIn(player) > 0) state.Unmodelled ??= HandUnsure(player);
    }

    /// <summary>A player's draws go through their draw pile (decision #90): only yours, when the adapter filled it.</summary>
    internal static bool DrawsFromPile(SimState state, int player) => state.Player(player)?.Draw != null;

    /// <summary>
    /// A player's draws come from piles followed by count alone (decision #730: a teammate's, SimPlayer.DrawPileCount): no draw pile followed card by card,
    /// their piles' counts read.
    /// </summary>
    internal static bool CountsPiles(SimState state, int player) => state.Player(player) is { Draw: null, DrawPileCount: not null };

    /// <summary>
    /// <paramref name="count"/> draws of a player whose piles are followed by count (CountsPiles), one after another, each with its reactions (DrawCounted).
    /// </summary>
    internal static IEnumerable<SimState> DrawCountedCards(SimState state, int player, int count, bool indirect, Action<SimState>? onDrawn = null)
    {
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => DrawCounted(branch, player, indirect, onDrawn));
        return states;
    }

    /// <summary>
    /// One draw of a player whose piles are followed by count alone (decision #730: a teammate's), as CardPileCmd.Draw draws it and DrawOne follows yours:
    /// none past ShouldDraw or into a full hand (their hand's room as the simulation stands: a replay's second Huddle Up finds what the first drew); their
    /// discard pile shuffled in as their draw pile runs out (Hook.AfterShuffle), none from empty piles. The card joins their hand as a card not read (which
    /// card it is isn't followed: their hand's lists of cards, AutoHand, no longer hold it, so a pick from it is unknown), then its reactions.
    /// </summary>
    internal static IEnumerable<SimState> DrawCounted(SimState state, int player, bool indirect, Action<SimState>? onDrawn = null)
    {
        if (DrawsStopped(state, player)) return DrawPrevented(state, player);
        var simPlayer = state.Player(player)!;
        if (RoomFor(state, simPlayer, wanted: 1) == 0) return new[] { state };
        if (simPlayer.DrawPileCount is not > 0)
        {
            if (simPlayer.DiscardPileCount is not > 0) return new[] { state };
            var shuffled = state.MutablePlayer(player);
            (shuffled.DrawPileCount, shuffled.DiscardPileCount) = (shuffled.DiscardPileCount, 0);
            shuffled.Unseen = shuffled.Unseen?.Shuffled();
            return Then(ProcCardEvent(state, CardEvent.Shuffled, count: 1, player), branch => DrawCounted(branch, player, indirect, onDrawn));
        }
        var drawer = state.MutablePlayer(player);
        drawer.DrawPileCount--;
        // A draw pile of I Am Invincible alone (SimPlayer.InvincibleTop) draws one of them; drawn out, its top isn't known any more.
        if (drawer.InvincibleTop != null && --drawer.InvincibleDrawPile <= 0) drawer.InvincibleTop = null;
        drawer.HandCount++;
        RetainJoins(state, player, card: null);
        if (drawer.AutoHand != null || drawer.UnplayableHand != null) drawer.AutoHand = drawer.UnplayableHand = null;
        drawer.Unseen = drawer.Unseen?.Drew();
        onDrawn?.Invoke(state);
        return FireCardEvent(state, CardEvent.Drawn, player, indirect);
    }

    /// <summary>
    /// Cards join the discard pile of a player whose piles are followed by count (decision #730): what a later draw of theirs shuffles in. Nothing for one
    /// whose piles aren't counted. The state given, changed.
    /// </summary>
    /// <param name="made">Made there, not one of the cards they had: one nobody could know of may come from it (SimUnseenCards, decision #892).</param>
    internal static SimState IntoCountedDiscardPile(SimState state, int player, int count, bool made = false)
    {
        if (count > 0 && state.Player(player) is { Draw: null, DiscardPileCount: { } discard }) state.MutablePlayer(player).DiscardPileCount = discard + count;
        if (made && count > 0 && state.Player(player)?.Unseen is { } unseen) state.MutablePlayer(player).Unseen = unseen with { UnknownInDiscardPile = SimUnseenCards.MadeUnknown };
        return state;
    }

    /// <summary>A card joins the draw pile of a player whose piles are followed by count (decision #730); nothing for one whose piles aren't counted.</summary>
    /// <param name="made">Made there, as IntoCountedDiscardPile's.</param>
    internal static void IntoCountedDrawPile(SimState state, int player, int count, bool made = false)
    {
        if (count > 0 && state.Player(player) is { Draw: null, DrawPileCount: { } drawPile }) state.MutablePlayer(player).DrawPileCount = drawPile + count;
        if (made && count > 0 && state.Player(player)?.Unseen is { } unseen) state.MutablePlayer(player).Unseen = unseen with { UnknownInDrawPile = SimUnseenCards.MadeUnknown };
    }

    /// <summary>
    /// <paramref name="count"/> draws, one after another (CardPileCmd.Draw), each with its reactions before the next: the draw
    /// reactions (Speedster, Corrosive Wave, Automation...) and the draws they chain (Iteration, Pagestorm) come first, so with
    /// a hand nearly full the order is the game's.
    /// </summary>
    /// <param name="onDrawn">Called for each card these draws give (not the ones their reactions chain), before its reactions: a
    /// draw tab counting what its source drew (decision #132).</param>
    internal static IEnumerable<SimState> DrawCards(SimState state, int player, int count, bool indirect, Action<SimState>? onDrawn = null)
    {
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => DrawOne(branch, player, indirect, onDrawn: onDrawn));
        return states;
    }

    /// <summary>
    /// A draw the card acts on (DrawnCardAction, decision #118): the draws, recording the cards they gave (not the ones their
    /// reactions chain: CardPileCmd.Draw returns its own), then the card's reaction to them, all in one step. Draw by draw, the
    /// branches merge (decision #120): two that drew the same cards in another order are one (the record is in the key while set),
    /// so Pillage's work grows with the draws, not with the orders they could come in.
    /// </summary>
    internal static IEnumerable<SimState> RunDrawnCard(SimState state, DrawnCardAction drawnCardAction)
    {
        var player = state.CurrentPlay?.Owner ?? Who.You;
        if (!DrawsFromPile(state, player))
        {
            // No pile read (a teammate's): the draws are counted, and what they gave isn't known.
            state.Unmodelled ??= "a card that acts on what it draws, with no draw pile to draw from";
            return ProcCardEvent(state, CardEvent.Drawn, drawnCardAction.Count, player, drawnCardAction.Indirect);
        }
        // A draw inside another's (a card it drew played itself: Hellraiser) records its own, then gives the outer one's back.
        var outerRecord = state.DrawRecord;
        state.DrawRecord = new List<(SimDrawCard, int)>();
        IEnumerable<SimState> states = new[] { state };
        if (drawnCardAction.DrawAgainIf != SimCardType.None)
        {
            // Pillage (its do-while): draw; again while what it drew is an Attack and your hand has room. A draw that gave
            // nothing (a full hand, empty piles) ends it. One level per draw, merged, the finished ones set aside.
            var done = new List<SimState>();
            IEnumerable<SimState> going = states;
            for (var drawn = 0; going.Any(); drawn++)
            {
                var next = new List<SimState>();
                foreach (var copy in Then(going, branch => DrawOne(branch, player, drawnCardAction.Indirect, record: true)))
                    (copy.DrawRecord!.Count > drawn && copy.DrawRecord[^1].Card.Type == drawnCardAction.DrawAgainIf
                        && RoomFor(copy, copy.Player(player)!, wanted: 1) > 0 ? next : done).Add(copy);
                going = next;
            }
            states = done;
        }
        else
            for (var i = 0; i < drawnCardAction.Count; i++) states = Then(states, branch => DrawOne(branch, player, drawnCardAction.Indirect, record: true));
        return Then(states, branch =>
        {
            var drawn = branch.DrawRecord!;
            branch.DrawRecord = outerRecord;
            // What its chance tab counts (decision #119).
            branch.DrawnTally = drawnCardAction.Block != null ? (drawn.Count > 0 && drawn[0].Card.Type == drawnCardAction.BlockIf ? 1 : 0)
                : drawnCardAction.DrawAgainIf != SimCardType.None ? drawn.Count(draw => draw.Card.Type == drawnCardAction.DrawAgainIf)
                : drawn.Count(draw => FreeInHand(branch, player, draw.Card) == true);
            // Escape Plan: the card it drew (none into a full hand or from empty piles: no block).
            if (drawnCardAction.Block != null && drawn.Count > 0 && drawn[0].Card.Type == drawnCardAction.BlockIf) return BlockOnce(branch, drawnCardAction.Block);
            if (!drawnCardAction.DiscardUnlessFree) return new[] { branch };
            var discard = drawn.Where(draw => FreeInHand(branch, player, draw.Card) == false).ToList();
            if (discard.Count == 0) return new[] { branch };
            // One that played itself as it was drawn (Hellraiser's Strike) is in your discard pile already: CardPileCmd.Add puts it where it is, and the
            // discard's hooks still hear it. Exhausted, or shuffled into your draw pile since, it would come out of there, which isn't followed.
            var played = discard.Where(draw => SimState.WasPlayedAsDrawn(draw.Id)).ToList();
            if (played.Any(draw => draw.Card.Exhausting != null || draw.Id != SimState.PlayedAsDrawn(branch.PlayEvents[CardEvent.Shuffled]))) branch.Unmodelled ??= DrawnPlayedElsewhere;
            var simPlayer = branch.MutablePlayer(player);
            foreach (var (card, id) in discard.Except(played))
            {
                simPlayer.HandCount--;
                if (card.TurnEnd != null && simPlayer.TurnEndCards.IndexOf(card.TurnEnd) is var at and >= 0)
                    simPlayer.TurnEndCards = simPlayer.TurnEndCards.Where((_, index) => index != at).ToList();
                if (card.Fading) { simPlayer.Fading--; simPlayer.FadingLeaves(card.Type); }
                if (card.KeywordFading != null) simPlayer.KeywordFadingLeaves(card.KeywordFading);
                if (simPlayer.AutoHand != null) simPlayer.AutoHand = simPlayer.AutoHand.Where(handCard => handCard.Id != id).ToList();
                if (simPlayer.UnplayableHand != null) simPlayer.UnplayableHand = simPlayer.UnplayableHand.Where(handCard => handCard.Id != id).ToList();
            }
            // CardCmd.Discard (DiscardAndDraw with no draws): each card into your discard pile with its AfterCardDiscarded (decision #442: each as the card
            // it is), then each Sly card among them, in your hand as the discard began (IsSlyThisTurn), plays itself (AutoPlay, AutoPlayType.SlyDiscard),
            // its play from the discard pile putting it there (decision #700, as a pick's: SlyPlays).
            var fromHand = discard.Except(played).ToList();
            var sly = fromHand.Where(draw => draw.Card.Sly).Select(draw => draw.Card).ToList();
            IntoDiscardPile(branch, player, fromHand.Where(draw => !draw.Card.Sly).Select(draw => draw.Card).ToList(), fromHand.Count - sly.Count);
            var shuffles = branch.PlayEvents[CardEvent.Shuffled];
            var states = ProcCardEvent(branch, CardEvent.Discarded, discard.Count, player);
            foreach (var card in sly) states = Then(states, playing => SlyPlaysUnlessShuffled(playing, player, card, shuffles));
            return states;
        });
    }

    /// <summary>
    /// A Sly card a discard took plays itself (SlyPlays), unless what the discard set off (a reaction's draw) shuffled your discard pile into your draw
    /// pile since <paramref name="shuffles"/>: the card went with it, which the simulation doesn't follow (unknown).
    /// </summary>
    private static IEnumerable<SimState> SlyPlaysUnlessShuffled(SimState state, int player, SimDrawCard card, int shuffles)
    {
        if (state.PlayEvents[CardEvent.Shuffled] <= shuffles) return SlyPlays(state, player, card);
        state.Unmodelled ??= SlyShuffled;
        return new[] { state };
    }

    /// <summary>
    /// A drawn card costs 0 in your hand (Scrape's GetWithModifiers(CostModifiers.All) != 0 || CostsX, asked once the draw is done: decision #381): its
    /// cost before global modifiers through the listeners' passes as the state stands then (LiveCost), the card in your hand. A card read before the rule
    /// (no LocalCost) is as the game showed it before the play; one whose cost isn't known (SimState.CostsUnknown) too, the branch unknown. Null where it
    /// isn't asked of the card.
    /// </summary>
    private static bool? FreeInHand(SimState state, int player, SimDrawCard card)
    {
        if (card.Free == null) return null;
        var shown = card.Free.Value;
        var facts = card.Costed;
        if (card.LocalCost == null || facts == null) return shown;
        var local = card.LocalCost.Value;
        if (LiveCost(state, player, local, facts) is { } cost) return cost == 0;
        state.Unmodelled ??= state.CostsUnknown;
        return shown;
    }

    /// <summary>
    /// The game's ShouldDraw (CardPileCmd.DrawInternal checks it first: no draw, no shuffle), asked wherever a simulation draws (a play, the turn's end,
    /// the turns' starts and the enemies' turn), for a draw that isn't the turn's hand draw (no simulated draw is: a projection's turn leaves your hand
    /// out). Every listener's, read from its code, in the game's order (decision #702: No Draw's for its owner at any time, until its own AfterSideTurnEnd
    /// takes it off as its owner's turn ends; Fiddle's while its owner's side is the current one, decision #699). A dev review: Dark Embrace's draw on
    /// Forgotten Ritual's exhaust was counted under No Draw.
    /// </summary>
    internal static bool DrawsStopped(SimState state, int player) => DrawStopper(state, player).Model != null;

    /// <summary>
    /// The listener whose ShouldDraw stops <paramref name="player"/>'s draw now (Hook.ShouldDraw: the first in the listeners' order that says no, its
    /// modifier), and its owner; no model for none.
    /// </summary>
    private static (SimModel? Model, int Owner) DrawStopper(SimState state, int player)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldDraw)) && !model.ShouldDraw(state, owner, player)) return (model, owner);
        return (null, Who.None);
    }

    /// <summary>
    /// A draw ShouldDraw stopped (decision #702): the listener that stopped it acted, in the acting log under its owner, so the No Draw tag and the play
    /// check read it from the play's log (decision #171), then Hook.AfterPreventingDraw is told to it (its ShouldDraw's own flash, No Draw's; Fiddle's in
    /// AfterPreventingDraw: the flash log). Nothing is drawn, nothing shuffled.
    /// </summary>
    internal static IEnumerable<SimState> DrawPrevented(SimState state, int player)
    {
        var (model, owner) = DrawStopper(state, player);
        if (model == null) return new[] { state };
        state.LogFired(model.Name, amount: 0, owner);
        model.AfterPreventingDraw(state, owner, player);
        return new[] { state };
    }

    /// <summary>
    /// One draw (CardPileCmd.Draw): none into a full hand (the card stays in the pile); the discard pile shuffled in when the
    /// draw pile is empty; then the top card when it's known, else a branch per profile in the rest, weighted by its count
    /// (each card equally likely: the order is hidden). The card joins your hand (what acts at end of turn, Ethereal, what
    /// Stampede or Simpleton could pick), then its reactions run.
    /// </summary>
    private static IEnumerable<SimState> DrawOne(SimState state, int player, bool indirect, bool record = false, Action<SimState>? onDrawn = null)
    {
        // CardPileCmd.DrawInternal's loop stops once the fight is won (a draw Speedster's damage, or the Strike Hellraiser plays, won it).
        if (FightOver(state)) return new[] { state };
        if (DrawsStopped(state, player)) return DrawPrevented(state, player);
        var simPlayer = state.Player(player)!;
        // A full hand draws nothing (RoomIn: the cards being played have left it already; HandCount drops each at CardResolved).
        if (RoomFor(state, simPlayer, wanted: 1) == 0) return new[] { state };
        var pile = simPlayer.Draw!;
        if (pile.Count == 0)
        {
            if (pile.DiscardCount == 0) return new[] { state };
            simPlayer = state.MutablePlayer(player);
            if (pile.Reserved != null) pile = EveryReservedTaken(simPlayer, pile);
            simPlayer.Draw = pile.Shuffled();
            return Then(ProcCardEvent(state, CardEvent.Shuffled, count: 1, player), branch => DrawOne(branch, player, indirect, record, onDrawn));
        }
        if (pile.Top.Count > 0)
        {
            var nextPlayer = state.MutablePlayer(player);
            var top = pile.Top[0];
            nextPlayer.Draw = pile.WithoutTop();
            onDrawn?.Invoke(state);
            return Drawn(state, player, top, indirect, record);
        }
        if (pile.Gone != null) return DrawOneLeft(state, player, pile, pile.Gone, indirect, record, onDrawn);
        // With cards an auto-play took among them (SimDrawPile.Reserved), the one drawn is as likely any of the rest: the taken ones are any of what's left.
        var rest = pile.RestWithReserved;
        var total = pile.RestCount + (pile.Reserved?.Count ?? 0);
        var result = new List<SimState>();
        var weight = state.Weight;
        for (var i = 0; i < rest.Count; i++)
        {
            var group = rest[i];
            var branch = rest.Count == 1 ? state : state.Clone();
            branch.Weight = weight * group.Count / total;
            branch.MutablePlayer(player).Draw = pile.WithoutOneOf(i);
            onDrawn?.Invoke(branch);
            result.AddRange(Drawn(branch, player, group.Card, indirect, record));
        }
        return result;
    }

    /// <summary>
    /// One draw in the middle of a take of every pile's cards (decision #889: Joss Paper's as Flak Cannon exhausts your statuses), some of the rest's cards
    /// gone already (SimDrawPile.Gone). The rest was in a random order as the take started, and the take goes through it from the top, so the cards gone were
    /// the first of its kind there: the draw finds the first card that isn't one of them. Going down the order as it was, each card is one of the take's kind
    /// or another by their share of what's below; past every one gone, the next card is any of what's left. One of the take's kind drawn is any of them by its
    /// profile's share (which of them went isn't kept).
    /// </summary>
    private static List<SimState> DrawOneLeft(SimState state, int player, SimDrawPile pile, SimGoneFromRest gone, bool indirect, bool record, Action<SimState>? onDrawn)
    {
        var taken = 0;
        var others = 0;
        foreach (var group in pile.Rest)
            if (group.Card.TakenByFilter(gone.Filter) == true) taken += group.Count;
            else others += group.Count;
        var result = new List<SimState>();
        var weight = state.Weight;
        void Draws(int groupIndex, double chance, int passed)
        {
            if (chance <= 0) return;
            var branch = state.Clone();
            branch.Weight = weight * chance;
            branch.MutablePlayer(player).Draw = pile.WithoutOneOf(groupIndex).WithGone(new SimGoneFromRest(gone.Filter, gone.First - passed, gone.Anywhere + passed));
            onDrawn?.Invoke(branch);
            result.AddRange(Drawn(branch, player, pile.Rest[groupIndex].Card, indirect, record));
        }
        var reached = 1.0;
        for (var passed = 0; passed <= gone.First; passed++)
        {
            var kindBelow = taken - gone.Anywhere - passed;
            double below = kindBelow + others;
            if (below <= 0 || reached <= 0) break;
            for (var i = 0; i < pile.Rest.Count; i++)
            {
                var group = pile.Rest[i];
                if (group.Card.TakenByFilter(gone.Filter) != true) Draws(i, reached * group.Count / below, passed);
                else if (passed == gone.First) Draws(i, reached * kindBelow / below * group.Count / taken, passed);
            }
            reached *= kindBelow / below;
        }
        return result;
    }

    /// <summary>Why a card a draw hook auto-plays as it's drawn is unknown: its play from your hand isn't built (aimed at a teammate), or its draw isn't read.</summary>
    internal const string DrawnAutoPlayUnbuilt = "a card auto-played as it's drawn, whose play isn't built";

    /// <summary>Why a discard of what was drawn is unknown where one of them played itself and then left the discard pile.</summary>
    internal const string DrawnPlayedElsewhere = "a drawn card that played itself discarded from your draw or exhaust pile";

    /// <summary>Why a card auto-played at the play's target (CardCmd.AutoPlay given it: it plays there, alive or not) is unknown: no play of it is built there.</summary>
    internal const string AtTargetUnbuilt = "a card auto-played at the play's target has no play built at it";

    /// <summary>
    /// A draw hook's CardCmd.AutoPlay of the card being drawn, no target given (decisions #121, #718: HellraiserPower.AfterCardDrawnEarly's of a drawn
    /// Strike, read from its code as an AutoPlayDrawnStep): it plays at once from <paramref name="player"/>'s hand (a random hittable enemy, a branch
    /// each), in the middle of whatever drew it; that play's own state is put back after, so the play that drew it carries on as it was. It's an auto-play:
    /// it costs nothing, and the card it is (CardModel) is still what the draw gave (Pillage reads an Attack). It has left the hand either way
    /// (SimState.DrawnCardLeftHand). One whose play isn't built (aimed at a teammate, a draw not read) is unknown: `?`.
    /// </summary>
    internal static IEnumerable<SimState> AutoPlayDrawn(SimState state, int player)
    {
        var id = -1000 - (state.Player(player)?.Drawn ?? 0);
        var card = state.DrawnCard;
        var auto = card?.Auto;
        if (card == null || auto is not { Plays.Count: > 0 })
        {
            state.AutoPlaysUnknown = true;
            state.Unmodelled ??= DrawnAutoPlayUnbuilt;
            return new[] { state };
        }
        state.DrawnCardLeftHand = true;
        // The draw a card acts on keeps it, out of your hand (Scrape discards it from where its play left it: decision #940).
        if (state.DrawRecord is { } record && record.FindLastIndex(draw => draw.Id == id) is >= 0 and var recorded)
            state.DrawRecord = new List<(SimDrawCard, int)>(record) { [recorded] = (card, SimState.PlayedAsDrawn(state.PlayEvents[CardEvent.Shuffled])) };
        // The copy drawn plays (from your hand: it's there once drawn), so its plays are its own.
        var ownPlays = auto.Plays.Select(play => play.HandCard == auto.Id ? play.AsDrawn(id, card) : play).ToList();
        var plays = AtAnyTarget(state, ownPlays);
        // A listener's ShouldPlay says no (Sloth or Velvet Choker past its limit, decision #475): to the discard pile unplayed (CardCmd.AutoPlay).
        var refused = RefusesToPlay(state, ownPlays);
        var simPlayer = state.MutablePlayer(player);
        if (simPlayer.AutoHand != null) simPlayer.AutoHand = simPlayer.AutoHand.Where(handCard => handCard.Id != id).ToList();
        if (plays.Count == 0 || refused)
        {
            // No enemy to hit, or refused: out of your hand unplayed (CardCmd.AutoPlay's MoveToResultPileWithoutPlaying), into the discard pile as the card
            // drawn, or the exhaust pile.
            simPlayer.HandCount--;
            return UnplayedToResultPile(state, player, ownPlays[0].Card?.Card, exhaustOnNextPlay: false,
                intoExhaustPile: branch =>
                {
                    CopyLeavesHand(branch.MutablePlayer(player), card, SimCopyPile.Exhaust);
                    ExhaustedIntoPile(branch, player, new[] { card }, inOrder: true);
                },
                intoDiscardPile: branch =>
                {
                    PileCopyUnplayed(branch, player, card);
                    UnplayedIntoDiscardPile(branch, player, card);
                },
                card.Exhausting);
        }
        // It plays: a card play logged (decision #823).
        if (player == Who.You) state.AutoPlayed++;
        // Held to the game's auto-plays (decision #738): the card it played next, at the enemy it aimed it at.
        var heldPlays = HeldPlays(state, player, plays, NextHeld(state)?.IsPileCard(card.Key) == true);
        if (heldPlays == null) return new[] { state };
        plays = heldPlays;
        var frame = state.SaveFrame();
        var result = new List<SimState>();
        var weight = state.Weight / plays.Count;
        foreach (var play in plays)
        {
            var branch = plays.Count == 1 ? state : state.Clone();
            branch.Weight = weight;
            var sub = new BranchSet(branch, nested: true);
            ApplyPlay(sub, play);
            foreach (var copy in sub.States)
            {
                copy.RestoreFrame(frame);
                // A draw inside its play cleared the mark for its own card: this one has left the hand still.
                copy.DrawnCardLeftHand = true;
                result.Add(copy);
            }
        }
        return result;
    }


    /// <summary>
    /// Cards a relic or power puts into a player's hand (CardPileCmd.AddGeneratedCardToCombat to PileType.Hand), or a played card a
    /// power sends back there (Feral): each takes a slot while the hand has room, and in a full hand goes to the discard pile instead
    /// (CardPileCmd.Add). The cards being played still hold their slots until they resolve. An Ethereal one exhausts at end of turn
    /// (Fading); a made card is known to a pick from the hand (Stampede) as its read profile (decision #591), a card sent back as the card it was
    /// (decision #606), and otherwise isn't.
    /// </summary>
    /// <param name="mayBeSkipped">A card you pick from cards offered and may skip taking (decision #408): whether it joins is your later decision.</param>
    /// <param name="returned">The played card a power sends back (Feral), as it was in the hand an end-of-turn pick takes from (decision #606): it joins
    /// that hand again as itself, its id and its plays.</param>
    /// <param name="type">The cards' type where no profile carries it and the caller knows it (a copy of a card: its card's, decision #818), kept with the hand's
    /// Ethereal cards (SimPlayer.FadingTypes); None: not known.</param>
    /// <param name="entersTheFight">A card made into the fight (CardPileCmd.Add of a card in no pile: Hook.AfterCardEnteredCombat runs), not one moved
    /// from a pile: with no profile read, it takes the affliction every card made takes (decision #740: SimPlayer.MadeAfflicted).</param>
    /// <param name="byPasses">Where <paramref name="ethereal"/>, the cards' facts where they're Ethereal only through a keyword pass (a copy of a card Ethereal only so:
    /// decision #819, CopiedByPasses): each joins SimPlayer.KeywordFading too, the pass asked again as the turn ends. Null: Ethereal of their own.</param>
    internal static void AddToHand(SimState state, int player, int count, bool ethereal = false, IReadOnlyList<string>? takenBy = null, bool known = false, string? made = null,
        bool mayBeSkipped = false, SimHandCard? returned = null, bool entersTheFight = false, SimCardType type = SimCardType.None, SimCard? byPasses = null)
    {
        if (count <= 0 || state.Player(player) == null) return;
        var simPlayer = state.MutablePlayer(player);
        var added = Math.Min(count, RoomFor(state, simPlayer, count));
        simPlayer.HandCount += added;
        GivenToHand(state, player, joined: added, turnedAway: count - added);
        for (var i = added; i < count; i++) MadeIntoFullHand(state, player, made);
        // A card of a class the board read the profile of (SimPlayer.MadeCards, decision #364: Withering Presence's Wither, the cards your hand's cards
        // make): what it does in your hand as the turn ends, and its own Ethereal (it exhausts then), its type where the profile carries it.
        var profile = made != null ? simPlayer.MadeCards?.GetValueOrDefault(made) : null;
        // Each may keep Retain through the flush by its profile, where it's read and the make doesn't change it (decision #709); else it may.
        RetainJoins(state, player, returned == null && !mayBeSkipped ? profile : null, added);
        if (ethereal)
        {
            simPlayer.Fading += added;
            simPlayer.FadingJoins(profile?.Type ?? type, added);
            if (byPasses != null) for (var i = 0; i < added; i++) simPlayer.KeywordFadingJoins(byPasses);
        }
        // A made card with no profile read, afflicted as it enters the fight whatever card it is (decision #740: Hex's Hexed): Ethereal where a keyword pass
        // makes a card of that affliction so now, held by those facts for the pass to be asked again as the turn ends, as a profiled one is (KeywordFading).
        else if (added > 0 && profile == null && entersTheFight && simPlayer.MadeAfflicted != SimAffliction.None
                 && new SimCard("", SimCardType.None) { Affliction = simPlayer.MadeAfflicted } is var afflicted && KeywordAdded(state, player, afflicted, SimKeyword.Ethereal))
        {
            simPlayer.Fading += added;
            simPlayer.FadingJoins(SimCardType.None, added);
            for (var i = 0; i < added; i++) simPlayer.KeywordFadingJoins(afflicted with { Ethereal = true });
        }
        // The ids in your hand of the cards that joined, where something follows them by id (their act when exhausted): one each, the picks' too (0: none yet).
        var firstTaken = 0;
        if (added > 0 && profile != null)
        {
            if (profile.TurnEnd != null) simPlayer.TurnEndCards = simPlayer.TurnEndCards.Concat(Enumerable.Repeat(profile.TurnEnd, added)).ToList();
            if (profile.Fading && !ethereal)
            {
                simPlayer.Fading += added;
                simPlayer.FadingJoins(profile.Type, added);
                // Ethereal only through a keyword pass (decision #481), as a drawn card's (JoinHand): the pass is asked of it again as the turn ends.
                if (profile.KeywordFading is { } keywordFading) for (var i = 0; i < added; i++) simPlayer.KeywordFadingJoins(keywordFading);
            }
            if (profile.Upgradable && (profile.TurnEnd != null || profile.Fading)) simPlayer.UpgradableAtTurnEnd += added;
            // It acts when it's exhausted (decision #736: Drum of Battle's energy), as a drawn card does: an exhaust of your hand later finds it, by its id.
            if (profile.Exhausting is { } exhausting)
            {
                firstTaken = simPlayer.TakenToHand + 1;
                var exhaustingInHand = new List<ExhaustingCard>(simPlayer.ExhaustingInHand.Count + added);
                exhaustingInHand.AddRange(simPlayer.ExhaustingInHand);
                for (var i = 0; i < added; i++) exhaustingInHand.Add(exhausting with { HandCard = TakenId(++simPlayer.TakenToHand) });
                simPlayer.ExhaustingInHand = exhaustingInHand;
            }
        }
        // Kept with the play's other changes to its owner's hand, as the card its profile is (decision #452), so a take from the hand later in the play
        // (a filtered take, a random exhaust, a pick) holds it as the card it is. One the make makes Ethereal that its profile doesn't say is Ethereal
        // isn't that profile, and one you may skip taking may not be there: neither kept, so the hand isn't held and the take runs as before.
        if (added > 0 && profile != null && (!ethereal || profile.Fading) && !mayBeSkipped && state.PlayHandChanges is { } changes
            && ReferenceEquals(simPlayer, state.Player(state.CurrentPlay?.Owner ?? Who.You)))
            state.PlayHandChanges = new List<SimDrawGroup>(changes) { new(profile, Count: added) };
        if (added > 0 && simPlayer.AutoHand != null && returned != null) simPlayer.AutoHand = new List<SimHandCard>(simPlayer.AutoHand) { returned };
        else if (added > 0 && simPlayer.AutoHand != null) MadeJoinsAutoHand(state, simPlayer, profile, added, followed: profile != null && (!ethereal || profile.Fading) && !mayBeSkipped, firstTaken);
        // The cards a teammate's hand could hold (decision #892): one made there, or any of theirs one of their piles gave.
        if (added > 0 && simPlayer.Unseen is { } unseen)
            simPlayer.Unseen = entersTheFight ? unseen.Made(!ethereal || profile?.Fading == true ? profile : null, added) : unseen.AnyJoined();
        // Made cards: what each would be taken by (TakenBy), when known.
        for (var i = 0; i < added; i++) JoinsTakes(state, takenBy, known, intoHand: true, made: true);
    }

    /// <summary>
    /// Cards made into a hand an end-of-turn pick takes from (Stampede, Simpleton: SimPlayer.AutoHand), as the card their read profile is (decision #591):
    /// one a pick can take joins it as that card, each with an id of its own, its plays as the adapter built them for a card in your hand; one no pick
    /// takes (Stampede's non-Attacks) changes nothing the picks choose from. One whose profile isn't read, isn't the card it makes (made Ethereal where
    /// its profile isn't), may not join (a card you may skip taking), can't be read, or a pick could take with no play built, leaves the later picks
    /// unknown, as before. <paramref name="firstTaken"/>: the cards already have ids in your hand from it on (their act when exhausted), else 0.
    /// </summary>
    private static void MadeJoinsAutoHand(SimState state, SimPlayer simPlayer, SimDrawCard? profile, int added, bool followed, int firstTaken)
    {
        if (!followed || profile == null || profile.Unread != null || profile.Pickable && profile.Auto == null)
        {
            state.AutoPlaysUnknown = true;
            return;
        }
        if (!profile.Pickable) return;
        var hand = new List<SimHandCard>(simPlayer.AutoHand!);
        for (var i = 0; i < added; i++) hand.Add(profile.Auto!.CopyWithId(TakenId(firstTaken > 0 ? firstTaken + i : ++simPlayer.TakenToHand)));
        simPlayer.AutoHand = hand;
    }

    /// <summary>
    /// Cards given to <paramref name="player"/>'s hand (made into it, or moved there from a pile; never a draw, which leaves a card where it is): the
    /// ones a full hand turned away to their discard pile logged one by one (SimKeys.TurnedAwayFromHand: CardPileCmd.Add's isFullHandAdd), and that
    /// some joined, once (SimKeys.JoinedHand), under the hand's owner (decision #584). Read by the crossed potion tag (PotionTabs.HandFull). The flag
    /// is logged only where the log doesn't hold it yet, so a hand filled card by card appends once. <paramref name="ifTaken"/>: the cards turned away
    /// are a pick's you may skip (decision #408), logged under SimKeys.TurnedAwayIfTaken too: skipped, none is made.
    /// </summary>
    internal static void GivenToHand(SimState state, int player, int joined, int turnedAway, bool ifTaken = false)
    {
        // Whether a card joining may keep Retain through the turn's end flush is its caller's (decision #709: RetainJoins, by its profile).
        if (joined > 0 && !state.Fired.Has(SimKeys.Logged(SimKeys.JoinedHand, player))) state.LogFired(SimKeys.JoinedHand, owner: player);
        for (var i = 0; i < turnedAway; i++)
        {
            state.LogFired(SimKeys.TurnedAwayFromHand, owner: player);
            if (ifTaken) state.LogFired(SimKeys.TurnedAwayIfTaken, owner: player);
        }
    }

    /// <summary>
    /// A card from a pile joins its player's hand (drawn, or taken: TakeToHandAction), with <paramref name="id"/> its id there: what
    /// it changes in the hand (acts at the end of the turn, acts when exhausted, Ethereal, what Stampede or Simpleton could pick). Its
    /// count in the hand is the caller's.
    /// </summary>
    private static void JoinHand(SimState state, SimPlayer simPlayer, SimDrawCard card, int id)
    {
        if (card.Unread != null) state.Unmodelled ??= card.Unread;
        CopyJoinsHand(simPlayer, card);
        JoinsTakes(state, card.TakenBy, known: true, intoHand: true, made: false);
        // Kept for the play's pick from this hand onto the draw pile's top after it (decisions #439, #440).
        if (state.PlayHandChanges is { } changes && ReferenceEquals(simPlayer, state.Player(state.CurrentPlay?.Owner ?? Who.You)))
            state.PlayHandChanges = new List<SimDrawGroup>(changes) { new(card, Count: 1) };
        if (card.Upgradable && simPlayer.PilesUpgraded) state.Unmodelled ??= "a card that could have been upgraded in its pile joined your hand";
        // One whose upgrade is read for what it does as the turn ends (decision #363: its TurnEnd's Upgraded, Ethereal still once upgraded) isn't one an
        // upgrade of your hand could change unknown.
        var upgradeRead = card.UpgradedTo is { } upgraded && (card.TurnEnd == null || card.TurnEnd.Upgraded != null) && (!card.Fading || upgraded.Fading);
        if (card.Upgradable && (card.TurnEnd != null || card.Fading) && !upgradeRead) simPlayer.UpgradableAtTurnEnd++;
        if (card.TurnEnd != null) simPlayer.TurnEndCards = new List<TurnEndCard>(simPlayer.TurnEndCards) { card.TurnEnd };
        if (card.Exhausting != null) simPlayer.ExhaustingInHand = new List<ExhaustingCard>(simPlayer.ExhaustingInHand) { card.Exhausting with { HandCard = id } };
        if (card.Fading) { simPlayer.Fading++; simPlayer.FadingJoins(card.Type); }
        if (card.KeywordFading is { } keywordFading) simPlayer.KeywordFadingJoins(keywordFading);
        if (simPlayer.AutoHand != null && card.Pickable)
        {
            // Its own id in your hand (two copies are two cards, with one key: SimHandCard.Key); plays as the adapter built it for a card in hand.
            if (card.Auto != null)
                simPlayer.AutoHand = new List<SimHandCard>(simPlayer.AutoHand) { card.Auto.CopyWithId(id) };
            else state.AutoPlaysUnknown = true;
        }
    }

    /// <summary>The id in the hand of the <paramref name="taken"/>th card taken from a pile in this simulation.</summary>
    private static int TakenId(int taken) => -1_000_000 - taken;

    /// <summary>
    /// A play taking cards from its owner's draw or discard pile into their hand (TakeToHandAction), one after another: each leaves
    /// the pile and joins the hand (no draw: nothing that reacts to draws hears it). With no pile read (a teammate's), only the count
    /// is kept.
    /// </summary>
    internal static IEnumerable<SimState> RunTakeToHand(SimState state, TakeToHandAction take)
    {
        var player = state.CurrentPlay?.Owner ?? Who.You;
        var count = CountOf(state, take.CountFrom, take.Count);
        if (count <= 0) return new[] { state };
        if (!DrawsFromPile(state, player))
        {
            // No pile read: only the count, into the hand when it joins it.
            if (take.JoinsHand) AddToHand(state, player, Math.Min(count, take.Eligible.Values.Sum()));
            return new[] { state };
        }
        return TakeToHand(state, player, take, take.Eligible, count);
    }

    /// <summary>
    /// A player's pick of <paramref name="count"/> cards from their draw pile, each put into their hand (decision #488: StratagemPower.AfterShuffle's
    /// CardSelectCmd.FromCombatPile with CardSelectorPrefs(prompt, Amount), then CardPileCmd.Add of each to PileType.Hand): exactly that many, or every
    /// card when the pile holds fewer (the selector's least and most both its count); each joins the hand as it's taken, into a full hand going to the
    /// discard pile instead (CardPileCmd.Add). Which cards is their later decision: a branch per way of picking (decisions #437, #440), as a play's take
    /// from the pile is (TakeToHand). None for a dead player (FromCombatPile's own test). With no draw pile read, what it takes isn't known.
    /// </summary>
    internal static IEnumerable<SimState> PickFromDrawToHand(SimState state, int player, int count)
    {
        if (count <= 0 || state.Player(player) is not { Died: false }) return new[] { state };
        if (!DrawsFromPile(state, player))
        {
            state.Unmodelled ??= "a pick from a draw pile that wasn't read (Stratagem's)";
            return new[] { state };
        }
        var pile = state.Player(player)!.Draw!;
        var eligible = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var card in pile.Top) eligible[card.Key] = eligible.GetValueOrDefault(card.Key) + 1;
        foreach (var group in pile.Rest) eligible[group.Card.Key] = eligible.GetValueOrDefault(group.Card.Key) + group.Count;
        return TakeToHand(state, player, PickedIntoHand, eligible, count);
    }

    /// <summary>A pick's take as TakeToHand runs it: from the draw pile, the player's choice, each card joining the hand as it comes.</summary>
    private static readonly TakeToHandAction PickedIntoHand = new(Count: 0, new Dictionary<string, int>()) { JoinsHand = true };

    /// <summary>The profile with this key in the pile a take comes from.</summary>
    private static SimDrawCard? ProfileIn(SimDrawPile pile, bool fromDiscard, string key) => fromDiscard
        ? pile.Discard.FirstOrDefault(group => group.Card.Key == key)?.Card
        : pile.Top.FirstOrDefault(card => card.Key == key) ?? pile.Rest.FirstOrDefault(group => group.Card.Key == key)?.Card;

    /// <summary>How many cards of this profile the pile a take comes from holds now.</summary>
    private static int InPile(SimDrawPile pile, bool fromDiscard, string key) => fromDiscard
        ? pile.Discard.Where(group => group.Card.Key == key).Sum(group => group.Count)
        : pile.Top.Count(card => card.Key == key) + pile.Rest.Where(group => group.Card.Key == key).Sum(group => group.Count);

    private static IEnumerable<SimState> TakeToHand(SimState state, int player, TakeToHandAction take, IReadOnlyDictionary<string, int> eligible, int count)
    {
        var pile = state.Player(player)!.Draw!;
        // The cards it can take, by profile: as many as it could take of each, and as many as the pile still holds.
        var candidates = eligible.Where(entry => entry.Value > 0)
            .Select(entry => (Key: entry.Key, Available: Math.Min(entry.Value, InPile(pile, take.FromDiscard, entry.Key))))
            .Where(candidate => candidate.Available > 0).OrderBy(candidate => candidate.Key, StringComparer.Ordinal).ToList();
        var total = candidates.Sum(candidate => candidate.Available);
        if (count <= 0 || total == 0) return new[] { state };
        if (count >= total)
        {
            // Every one it can take: no pick to make.
            foreach (var (key, available) in candidates)
                for (var i = 0; i < available; i++) TakeOne(state, player, key, take.FromDiscard, take.JoinsHand);
            return new[] { state };
        }
        if (!take.Random)
        {
            // Your pick is your later decision: a branch per way of picking (decisions #437, #440: every card the simulation follows it could take, and
            // a plain one where there is one; one way, it takes that).
            var ways = WaysOfPicking(candidates.Select(candidate => new SimDrawGroup(ProfileIn(pile, take.FromDiscard, candidate.Key)!, candidate.Available)).ToList());
            return Choose(state, ProfileOptions(ways), (branch, option) =>
            {
                var fromHeld = TakeOneOfAProfile(branch, player, ways[option].Key, take.FromDiscard, take.JoinsHand);
                var left = Less(eligible, ways[option].Key);
                var taken = TakeToHand(branch, player, take, left, count - 1);
                return fromHeld == null ? taken : TakeToHand(fromHeld, player, take, left, count - 1).Concat(taken).ToList();
            });
        }
        var result = new List<SimState>();
        var weight = state.Weight;
        for (var i = 0; i < candidates.Count; i++)
        {
            var branch = candidates.Count == 1 ? state : state.Clone();
            branch.Weight = weight * candidates[i].Available / total;
            var fromHeld = TakeOneOfAProfile(branch, player, candidates[i].Key, take.FromDiscard, take.JoinsHand);
            var left = Less(eligible, candidates[i].Key);
            if (fromHeld != null) result.AddRange(TakeToHand(fromHeld, player, take, left, count - 1));
            result.AddRange(TakeToHand(branch, player, take, left, count - 1));
        }
        return result;
    }

    private static IReadOnlyDictionary<string, int> Less(IReadOnlyDictionary<string, int> eligible, string key) =>
        eligible.ToDictionary(entry => entry.Key, entry => entry.Key == key ? entry.Value - 1 : entry.Value);

    /// <summary>
    /// One card of this profile out of its pile into the hand (TakeOne), where the draw pile's known top holds cards only held for a put-back
    /// (decision #722: SimDrawPile.MixedTop, Ki Chant's short pile as AfterShuffle runs): they're shuffled in with the rest in the game, and a pick sees the
    /// pile unordered (CardSelectCmd's draw pile by rarity, then name), so the copy taken is one of them by their share of the profile's copies, a branch
    /// each way: <paramref name="state"/> takes one as TakeOne does, and the branch that takes one of them is returned (null where there's none to split off).
    /// </summary>
    private static SimState? TakeOneOfAProfile(SimState state, int player, string key, bool fromDiscard, bool joinsHand)
    {
        var pile = state.Player(player)!.Draw!;
        var held = 0;
        if (!fromDiscard)
            for (var i = 0; i < pile.MixedTop; i++)
                if (pile.Top[i].Key == key) held++;
        var inRest = held == 0 ? 0 : pile.Rest.Where(group => group.Card.Key == key).Sum(group => group.Count);
        if (held == 0 || inRest == 0)
        {
            TakeOne(state, player, key, fromDiscard, joinsHand);
            return null;
        }
        var weight = state.Weight;
        var fromHeld = state.Clone();
        fromHeld.Weight = weight * held / (held + inRest);
        TakeOne(fromHeld, player, key, fromDiscard, joinsHand, fromTop: true);
        state.Weight = weight * inRest / (held + inRest);
        TakeOne(state, player, key, fromDiscard, joinsHand);
        return fromHeld;
    }

    /// <summary>
    /// One card of this profile out of its pile into the hand: from the discard pile, or the draw pile's unordered rest when it's there,
    /// else its known top (<paramref name="fromTop"/>: its known top).
    /// </summary>
    private static void TakeOne(SimState state, int player, string key, bool fromDiscard, bool joinsHand, bool fromTop = false)
    {
        var simPlayer = state.MutablePlayer(player);
        var pile = simPlayer.Draw!;
        SimDrawCard card;
        if (fromDiscard)
        {
            var discardIndex = pile.Discard.FindIndex(group => group.Card.Key == key);
            card = pile.Discard[discardIndex].Card;
            simPlayer.Draw = pile.WithoutOneDiscarded(discardIndex);
        }
        else if (!fromTop && pile.Rest.FindIndex(group => group.Card.Key == key) is var restIndex and >= 0)
        {
            card = pile.Rest[restIndex].Card;
            simPlayer.Draw = pile.WithoutOneOf(restIndex);
        }
        else
        {
            var topIndex = pile.Top.FindIndex(drawCard => drawCard.Key == key);
            card = pile.Top[topIndex];
            simPlayer.Draw = pile.WithoutTopAt(topIndex);
        }
        IntoHandFromPile(state, player, card, joinsHand);
    }

    /// <summary>
    /// A card taken out of its pile joins its player's hand (CardPileCmd.Add to the hand), into a full hand going to the discard pile instead; with
    /// <paramref name="joinsHand"/> false the play's HandDelta counts it (the test shorthand).
    /// </summary>
    private static void IntoHandFromPile(SimState state, int player, SimDrawCard card, bool joinsHand)
    {
        var simPlayer = state.MutablePlayer(player);
        if (joinsHand)
        {
            // Into a full hand it goes to the discard pile instead (CardPileCmd.Add).
            if (RoomFor(state, simPlayer, wanted: 1) == 0)
            {
                simPlayer.Draw = simPlayer.Draw!.WithDiscarded(card);
                GivenToHand(state, player, joined: 0, turnedAway: 1);
                return;
            }
            simPlayer.HandCount++;
            GivenToHand(state, player, joined: 1, turnedAway: 0);
            RetainJoins(state, player, card);
        }
        simPlayer.TakenToHand++;
        JoinHand(state, simPlayer, card, TakenId(simPlayer.TakenToHand));
        if (state.PlayPickedCost is { } cost) ChangeTaken(state, simPlayer, TakenId(simPlayer.TakenToHand), cost);
    }

    /// <summary>
    /// The cost change the play made on its pick from a pile (SimState.PlayPickedCost, decision #437: Liquid Memories' card free this turn) on the card its
    /// take put into the hand (<paramref name="id"/>), where the simulation follows it there (SimPlayer.AutoHand); a new cost not known: unknown. Once.
    /// </summary>
    private static void ChangeTaken(SimState state, SimPlayer simPlayer, int id, ChangeCostsAction cost)
    {
        state.PlayPickedCost = null;
        var hand = simPlayer.AutoHand;
        if (hand == null) return;
        var index = hand.FindIndex(card => card.Id == id);
        if (index < 0) return;
        if (ChangedCost(hand[index], cost) is { } changed) simPlayer.AutoHand = new List<SimHandCard>(hand) { [index] = changed };
        else state.Unmodelled ??= CostChangeUnknown;
    }

    /// <summary>
    /// A play looking at the top of its owner's draw pile (LookAtTopAction, decision #703: Ki Chant): the cards it looks at leave the pile one by one, its
    /// known top first, then a branch per profile of the rest by its count, recorded (SimState.DrawRecord: in the key in any order, so the same cards looked
    /// at in another order merge); then your pick among them into your hand and the others discarded (LookedAtTaken). No draw: nothing that reacts to
    /// draws hears it. With no pile read, the counts on the board alone.
    /// </summary>
    internal static IEnumerable<SimState> RunLookAtTop(SimState state, LookAtTopAction look)
    {
        var player = state.CurrentPlay?.Owner ?? Who.You;
        if (!DrawsFromPile(state, player))
        {
            var onBoard = Math.Min(look.Count, look.OnBoard);
            var picked = Math.Min(look.IntoHand, onBoard);
            AddToHand(state, player, picked);
            return look.DiscardsRest && onBoard > picked ? ProcCardEvent(state, CardEvent.Discarded, onBoard - picked, player) : new[] { state };
        }
        var count = Math.Min(look.Count, state.Player(player)!.Draw!.Count);
        if (count <= 0) return new[] { state };
        var outerRecord = state.DrawRecord;
        state.DrawRecord = new List<(SimDrawCard, int)>();
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => LookAtOne(branch, player));
        return Then(states, branch =>
        {
            var looked = branch.DrawRecord!.Select(entry => entry.Card).ToList();
            branch.DrawRecord = outerRecord;
            return LookedAtTaken(branch, player, look, looked, look.IntoHand);
        });
    }

    /// <summary>The top card of a player's draw pile looked at: out of the pile and into the look's record (the known top, or a branch per profile of the rest).</summary>
    private static IEnumerable<SimState> LookAtOne(SimState state, int player)
    {
        var pile = state.Player(player)!.Draw!;
        if (pile.Top.Count > 0)
        {
            state.MutablePlayer(player).Draw = pile.WithoutTop();
            state.DrawRecord = new List<(SimDrawCard, int)>(state.DrawRecord!) { (pile.Top[0], 0) };
            return new[] { state };
        }
        var result = new List<SimState>(pile.Rest.Count);
        var total = pile.RestCount;
        var weight = state.Weight;
        for (var i = 0; i < pile.Rest.Count; i++)
        {
            var branch = pile.Rest.Count == 1 ? state : state.Clone();
            branch.Weight = weight * pile.Rest[i].Count / total;
            branch.MutablePlayer(player).Draw = pile.WithoutOneOf(i);
            branch.DrawRecord = new List<(SimDrawCard, int)>(branch.DrawRecord!) { (pile.Rest[i].Card, 0) };
            result.Add(branch);
        }
        return result;
    }

    /// <summary>
    /// The cards a look took off the pile (<paramref name="looked"/>): <paramref name="picks"/> more picked into your hand, one at a time (your later decision:
    /// a branch per way of picking, decisions #437, #440; every one of them when there are no more), each joining it as it comes (IntoHandFromPile); then, with
    /// the look's DiscardsRest, the others into your discard pile as the cards they are, then their AfterCardDiscarded (CardCmd.Discard: decision #442);
    /// without it, they'd stay in the pile, which no card does (unknown).
    /// </summary>
    private static IEnumerable<SimState> LookedAtTaken(SimState state, int player, LookAtTopAction look, List<SimDrawCard> looked, int picks)
    {
        if (picks > 0 && looked.Count > 0)
        {
            if (looked.Count <= picks)
            {
                foreach (var card in looked) IntoHandFromPile(state, player, card, joinsHand: true);
                return new[] { state };
            }
            var groups = looked.GroupBy(card => card.Key).Select(sameProfile => new SimDrawGroup(sameProfile.First(), sameProfile.Count()))
                .OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
            var ways = WaysOfPicking(groups);
            return Choose(state, ProfileOptions(ways), (branch, option) =>
            {
                IntoHandFromPile(branch, player, ways[option], joinsHand: true);
                var rest = new List<SimDrawCard>(looked);
                rest.RemoveAt(rest.FindIndex(card => card.Key == ways[option].Key));
                return LookedAtTaken(branch, player, look, rest, picks - 1);
            });
        }
        if (looked.Count == 0) return new[] { state };
        if (!look.DiscardsRest)
        {
            state.Unmodelled ??= "cards looked at on top of your draw pile and left there";
            return new[] { state };
        }
        IntoDiscardPile(state, player, looked, looked.Count);
        return ProcCardEvent(state, CardEvent.Discarded, looked.Count, player);
    }

    /// <summary>
    /// Cards auto-played from the top of a player's draw pile (CardPileCmd.AutoPlayFromDrawPile, CardPilePosition.Top; both branches): first every one of
    /// them is taken off the pile, into the play pile, the discard pile shuffled in where the draw pile runs out on the way (TakeFromDraw), then each is
    /// played, one after another (PlayNextTaken): a card it played isn't among the ones it shuffles in, and what one of them draws is under the ones taken.
    /// They're the known top cards, then cards of the rest, a branch per profile by its count (the order is hidden). Each plays as built for the pile (SimDrawCard.FromPile, or
    /// FromPileUpgraded when <paramref name="upgrade"/>): free, at a random hittable enemy for a card aimed at one (CardCmd.AutoPlay),
    /// a branch each, in the middle of whatever played it (its own state put back after, as Hellraiser's). Then it goes where its play
    /// leaves it (its result location): the discard pile, or the exhaust pile when <paramref name="forceExhaust"/> (Havoc: ExhaustOnNextPlay),
    /// it exhausts itself or a listener sends it there (Corruption's Skills).
    /// </summary>
    internal static IEnumerable<SimState> AutoPlayFromDraw(SimState state, int player, int count, bool forceExhaust, bool upgrade = false)
    {
        if (count <= 0) return new[] { state };
        // One card taken is played at once; a pile that isn't followed is unknown there.
        if (count == 1 || state.HandLeftOut || !state.TakesPart(player) || !DrawsFromPile(state, player)) return AutoPlayTop(state, player, forceExhaust, upgrade);
        // The pile's cards whose plays commute: one branch per set of cards (decision #679).
        if (AutoPlayInAnyOrder(ref state, player, count, forceExhaust, upgrade) is { } inAnyOrder) return inAnyOrder;
        var playing = state.MutablePlayer(player);
        playing.TakenFromDraw = new SimTakenCards(Array.Empty<IReadOnlyList<SimDrawGroup>>(), playing.TakenFromDraw);
        IEnumerable<SimState> states = TakeFromDraw(state, player, count);
        for (var i = 0; i < count; i++) states = Then(states, branch => PlayNextTaken(branch, player, forceExhaust, upgrade));
        return Then(states, branch =>
        {
            if (branch.Player(player) is { TakenFromDraw: { } taken }) branch.MutablePlayer(player).TakenFromDraw = taken.Around;
            return new[] { branch };
        });
    }

    /// <summary>
    /// The next <paramref name="count"/> cards an auto-play takes off the top of the draw pile before it plays any (CardPileCmd.AutoPlayFromDrawPile's first
    /// loop): the known top cards by what they are; the whole rest, where it takes that; the discard pile shuffled in, its listeners told, where the pile runs
    /// out (none from empty piles); and the last ones, off a rest that holds more, only counted (SimDrawPile.Reserved).
    /// </summary>
    private static IEnumerable<SimState> TakeFromDraw(SimState state, int player, int count)
    {
        while (count > 0)
        {
            var pile = state.Player(player)?.Draw;
            if (pile == null) break;
            if (pile.Reserved != null)
            {
                pile.Reserved.Reads.Read = true; // an auto-play inside another's card, whose own taken cards are settled first: this branch is played again
                break;
            }
            if (pile.Count == 0)
            {
                if (pile.DiscardCount == 0) break;
                state.MutablePlayer(player).Draw = pile.Shuffled();
                var left = count;
                return Then(ProcCardEvent(state, CardEvent.Shuffled, count: 1, player), branch => TakeFromDraw(branch, player, left));
            }
            var simPlayer = state.MutablePlayer(player);
            if (pile.Top.Count > 0)
            {
                simPlayer.TakenFromDraw = simPlayer.TakenFromDraw!.With(new[] { new SimDrawGroup(pile.Top[0], Count: 1) });
                simPlayer.Draw = pile.WithoutTop();
                count--;
            }
            else if (count >= pile.RestCount)
            {
                count -= pile.RestCount;
                simPlayer.TakenFromDraw = simPlayer.TakenFromDraw!.With(pile.Rest);
                simPlayer.Draw = pile.WithRest(new());
            }
            else
            {
                simPlayer.Draw = pile.WithReserved(count, new SimPileReads());
                break;
            }
        }
        return new[] { state };
    }

    /// <summary>
    /// The draw pile has run out but for the cards an auto-play has taken (SimDrawPile.Reserved): they're all that's left of its rest, so they're known by
    /// what they are, in any order, and the pile is empty. The pile given back.
    /// </summary>
    private static SimDrawPile EveryReservedTaken(SimPlayer simPlayer, SimDrawPile pile)
    {
        simPlayer.TakenFromDraw = simPlayer.TakenFromDraw!.With(pile.RestWithReserved);
        return simPlayer.Draw = pile.WithReserved(count: 0, new SimPileReads()).WithRest(new());
    }

    /// <summary>
    /// The next card an auto-play off the draw pile took is played (CardPileCmd.AutoPlayFromDrawPile's second loop; none once its player is dead): a branch
    /// per profile of the group it's of (the whole group at once where no order of it matters: PlayGroupInAnyOrder), or, of the ones only counted in the pile's rest, of the rest. One of those plays with the others still reserved
    /// there; where its play reads which cards the pile holds (SimPileReads: a pick from it, a card put among them, a shuffle), it's played again from a
    /// branch for each set of cards the reserved ones can be (SettleReserved). A draw needs none of that (DrawOne).
    /// </summary>
    private static IEnumerable<SimState> PlayNextTaken(SimState state, int player, bool forceExhaust, bool upgrade)
    {
        // A card whose play isn't built left the pile unfollowed: what comes after it isn't known (UnbuiltFromPile).
        var playing = state.Player(player);
        var pile = playing?.Draw;
        var taken = playing?.TakenFromDraw;
        if (!state.TakesPart(player) || pile == null || taken == null) return new[] { state };
        if (taken.Groups.Count > 0)
            return PlayGroupInAnyOrder(state, player, taken, forceExhaust, upgrade) ?? PlayOneOf(state, player, taken.Groups[0], upgrade, (branch, index) =>
            {
                branch.MutablePlayer(player).TakenFromDraw = taken.WithoutNext(index);
                return PlayFromPile(branch, player, taken.Groups[0][index].Card, forceExhaust, upgrade);
            });
        if (pile.Reserved == null) return new[] { state }; // the piles held fewer than it plays
        var left = pile.Reserved.Count - 1;
        var rest = pile.RestWithReserved;
        return PlayOneOf(state, player, rest, upgrade, (branch, index) =>
        {
            var reads = new SimPileReads();
            var weight = branch.Weight;
            // The branch as it is before the card plays, should it need playing again: what it's a copy of, where it's one of several.
            var before = left == 0 ? null : ReferenceEquals(branch, state) ? branch.Clone() : state;
            branch.MutablePlayer(player).Draw = pile.WithoutOneOf(index).WithReserved(left, reads);
            var played = PlayFromPile(branch, player, rest[index].Card, forceExhaust, upgrade);
            if (before == null || !reads.Read) return played;
            var unsettled = before.Clone();
            unsettled.Weight = weight;
            unsettled.MutablePlayer(player).Draw = pile.WithoutOneOf(index).WithReserved(left, reads);
            return Then(SettleReserved(unsettled, player), settled => PlayFromPile(settled, player, rest[index].Card, forceExhaust, upgrade));
        });
    }

    /// <summary>
    /// Which cards of the draw pile's rest an auto-play's reserved ones are (SimDrawPile.Reserved), a branch for each set of them by its chance (each card as
    /// likely as another: the multivariate hypergeometric chance of each profile's count): taken, in any order, and out of the pile.
    /// </summary>
    private static List<SimState> SettleReserved(SimState state, int player)
    {
        var pile = state.Player(player)!.Draw!;
        var rest = pile.RestWithReserved;
        var reserved = pile.Reserved!.Count;
        var ways = Choose(rest.Sum(group => group.Count), reserved);
        var result = new List<SimState>();
        var weight = state.Weight;
        var counts = new int[rest.Count];
        void Settle(int index, int left, double chosen)
        {
            if (index == rest.Count)
            {
                if (left > 0) return;
                var branch = state.Clone();
                branch.Weight = weight * chosen / ways;
                var simPlayer = branch.MutablePlayer(player);
                simPlayer.TakenFromDraw = simPlayer.TakenFromDraw!.With(rest.Select((group, at) => group with { Count = counts[at] }).Where(group => group.Count > 0).ToList());
                simPlayer.Draw = pile.WithReserved(count: 0, new SimPileReads()).WithRest(rest.Select((group, at) => group with { Count = group.Count - counts[at] }).Where(group => group.Count > 0).ToList());
                result.Add(branch);
                return;
            }
            for (var take = Math.Min(left, rest[index].Count); take >= 0; take--)
            {
                counts[index] = take;
                Settle(index + 1, left - take, chosen * Choose(rest[index].Count, take));
            }
        }
        Settle(index: 0, left: reserved, chosen: 1);
        return result;
    }

    private static IEnumerable<SimState> AutoPlayTop(SimState state, int player, bool forceExhaust, bool upgrade)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null || !state.TakesPart(player)) return new[] { state };
        // After a hand's draw a projection leaves out (decision #304: Mayhem's auto-pre-play phase), what's on top isn't known.
        if (state.HandLeftOut)
        {
            state.AutoPlaysUnknown = true;
            state.Unmodelled ??= "a card auto-played from the top of a draw pile after a hand's draw the projection leaves out";
            return new[] { state };
        }
        if (!DrawsFromPile(state, player))
        {
            state.AutoPlaysUnknown = true;
            state.Unmodelled ??= "a card auto-played from a draw pile the simulator doesn't read";
            return new[] { state };
        }
        var pile = simPlayer.Draw!;
        if (pile.Count == 0)
        {
            if (pile.DiscardCount == 0) return new[] { state };
            state.MutablePlayer(player).Draw = pile.Shuffled();
            return Then(ProcCardEvent(state, CardEvent.Shuffled, count: 1, player), branch => AutoPlayTop(branch, player, forceExhaust, upgrade));
        }
        if (pile.Top.Count > 0)
        {
            if (!BuiltFromPile(pile.Top[0], upgrade)) return new[] { UnbuiltFromPile(state, player) };
            state.MutablePlayer(player).Draw = pile.WithoutTop();
            return PlayFromPile(state, player, pile.Top[0], forceExhaust, upgrade);
        }
        return PlayOneOf(state, player, pile.Rest, upgrade, (branch, index) =>
        {
            branch.MutablePlayer(player).Draw = pile.WithoutOneOf(index);
            return PlayFromPile(branch, player, pile.Rest[index].Card, forceExhaust, upgrade);
        });
    }

    /// <summary>
    /// One of <paramref name="cards"/> (each as likely as another) auto-played, a branch per profile by its count: <paramref name="play"/> takes it from
    /// where it is and plays it.
    /// </summary>
    private static IEnumerable<SimState> PlayOneOf(SimState state, int player, IReadOnlyList<SimDrawGroup> cards, bool upgrade,
        Func<SimState, int, IEnumerable<SimState>> play)
    {
        var total = cards.Sum(group => group.Count);
        // The cards whose plays the board didn't build are one branch (decision #684): what each does isn't known, so neither is the pile after it. Held to
        // the game's auto-plays (decision #738), the cards of the one it played next, each with its share of the roll (the unbuilt branch where it's one).
        var unbuilt = 0;
        var groups = 0;
        var unbuiltHeld = false;
        // Asked before any branch plays (the one the branch plays from moves on to the next held card): only where they're held.
        var keptGroups = HoldsAutoPlays(state, player) ? new bool[cards.Count] : null;
        for (var i = 0; i < cards.Count; i++)
        {
            var group = cards[i];
            var kept = keptGroups == null || (keptGroups[i] = KeptByHeld(state, player, group.Card, upgrade, atTarget: false));
            if (Built(group.Card)) { if (kept) groups++; }
            else
            {
                unbuilt += group.Count;
                unbuiltHeld |= kept;
            }
        }
        if (unbuilt > 0 && !unbuiltHeld) unbuilt = 0;
        if (unbuilt > 0) groups++;
        if (groups == 0) return NoneHeld(state);
        var result = new List<SimState>();
        var weight = state.Weight;
        for (var i = 0; i < cards.Count; i++)
        {
            if (!Built(cards[i].Card) || keptGroups?[i] == false) continue;
            var branch = groups == 1 ? state : state.Clone();
            branch.Weight = weight * cards[i].Count / total;
            result.AddRange(play(branch, i));
        }
        if (unbuilt > 0)
        {
            state.Weight = weight * unbuilt / total;
            result.Add(UnbuiltFromPile(state, player));
        }
        return result;

        bool Built(SimDrawCard card) => BuiltFromPile(card, upgrade);
    }

    /// <summary>The board built the card's play off the draw pile (upgraded first: The Devil+).</summary>
    private static bool BuiltFromPile(SimDrawCard card, bool upgrade) => (upgrade ? card.FromPileUpgraded : card.FromPile) != null;

    /// <summary>
    /// A card auto-played off the draw pile whose play the board didn't build (decision #684): what it does isn't known, and so isn't what's in the pile
    /// after it (it may draw, pick or shuffle), which isn't followed from there (SimPlayer.Draw: none). Every such card is this one branch: each was a
    /// branch of its own that differed from the others only in the card it took off the pile, and an auto-play of ten off a pile of such cards kept every
    /// set of them apart (The Fool's report: 150,000 states and the memory cap). Cards of a later auto-play or draw from the pile are unknown or counted.
    /// </summary>
    private static SimState UnbuiltFromPile(SimState state, int player)
    {
        state.AutoPlaysUnknown = true;
        state.Unmodelled ??= "a card auto-played from your draw pile whose play isn't built";
        state.MutablePlayer(player).Draw = null;
        return state;
    }

    /// <summary>
    /// A card off the top of the draw pile plays itself (AutoPlayFromDraw), then goes where it goes; or a card a card's auto-play takes from a pile
    /// (AutoPlayCardsAction: decision #360), at the play's target when <paramref name="atPlayTarget"/> (CardCmd.AutoPlay given it: Knife Trap's), and
    /// back to its exhaust pile with <paramref name="exhaustedBack"/> when its play exhausts it (one taken from there); or a copy its own hook plays
    /// (decision #553: SimEngine.CopyPlaysItself), as <paramref name="playsAs"/>. It lands in another pile as <paramref name="landsAs"/> where that's given
    /// (a card of your exhaust pile's list: its profile in your other piles, decision #746), else as <paramref name="card"/>. <paramref name="forceExhaust"/>
    /// is its ExhaustOnNextPlay as it plays (Havoc's, or one Havoc exhausted unplayed still carries: decision #825); exhausted unplayed, it still carries it
    /// (CardModel.MoveToResultPileWithoutPlaying doesn't clear it), and <paramref name="exhaustedBack"/> is told so; played, its result location cleared it.
    /// </summary>
    private static IEnumerable<SimState> PlayFromPile(SimState state, int player, SimDrawCard card, bool forceExhaust, bool upgrade, bool atPlayTarget = false,
        Action<SimState, bool>? exhaustedBack = null, SimHandCard? playsAs = null, SimDrawCard? landsAs = null)
    {
        var lands = landsAs ?? card;
        if (playsAs == null && card.Upgradable && state.Player(player) is { PilesUpgraded: true }) state.Unmodelled ??= "a card that could have been upgraded in your draw pile played itself from there";
        var built = playsAs ?? (upgrade ? card.FromPileUpgraded : card.FromPile);
        if (built == null)
        {
            state.AutoPlaysUnknown = true;
            state.Unmodelled ??= "a card auto-played from your draw pile whose play isn't built";
            return new[] { state };
        }
        // A listener's ShouldPlay says no (Smoggy's Smog cards, decision #475): to its result pile unplayed (CardCmd.AutoPlay's MoveToResultPileWithoutPlaying).
        if (RefusesToPlay(state, built.Plays)) return Unplayed(built);
        var target = state.CurrentPlay?.Target ?? Who.None;
        // At the target it's given, alive or not (CardCmd.AutoPlay picks one only when it's given none).
        var plays = atPlayTarget && !AimedAtNoOne(built.Plays)
            ? built.Plays.Where(play => play.TargetId == target).ToList()
            : AtAnyTarget(state, built.Plays);
        if (atPlayTarget && plays.Count == 0 && built.Plays.Count > 0)
        {
            if (player == Who.You) state.AutoPlayed++;
            state.Unmodelled ??= AtTargetUnbuilt;
            return new[] { state };
        }
        // Unplayable, or no enemy to hit: to its result pile unplayed (CardCmd.MoveToResultPileWithoutPlaying), no card play logged (decision #823).
        if (plays.Count == 0) return Unplayed(built);
        if (player == Who.You) state.AutoPlayed++;
        // Held to the game's auto-plays (decision #738): the card it played next, at the enemy it aimed it at.
        var heldPlays = HeldPlays(state, player, plays, NextHeld(state)?.IsPileCard(card.Key) == true);
        if (heldPlays == null) return new[] { state };
        plays = heldPlays;
        // A copy whose own hooks act wherever it is (decision #549) is in the play pile while it plays.
        var followed = PileCopyPlays(state, player, lands);
        var frame = state.SaveFrame();
        var result = new List<SimState>();
        var weight = state.Weight / plays.Count;
        foreach (var play in plays)
        {
            var branch = plays.Count == 1 ? state : state.Clone();
            branch.Weight = weight;
            var sub = new BranchSet(branch, nested: true);
            RunScript(sub, SimScript.Of(play, fromPile: true, exhaustOnNextPlay: forceExhaust));
            foreach (var copy in sub.States)
            {
                // Where its play left it (CardModel.OnPlayWrapper's result location, through every listener: Corruption's Skills to the exhaust
                // pile, Rebound's to the top of the draw pile, Feral's to your hand), its exhaust already counted by its card play.
                var location = copy.PlayResultLocation;
                if (followed) PileCopyResolves(copy, player, lands, location);
                copy.RestoreFrame(frame);
                switch (location)
                {
                    // One taken from your exhaust pile goes back its own way; one from your draw or discard pile joins that pile's listed cards as it is there
                    // (decision #735), not upgraded first (its upgraded profile there isn't carried: the list falls behind its count, unknown as before).
                    case SimResultLocation.Exhaust when exhaustedBack != null: exhaustedBack(copy, false); break;
                    case SimResultLocation.Exhaust when playsAs == null && !upgrade: ExhaustedIntoPile(copy, player, new[] { card }, inOrder: true); break;
                    // Upgraded first, or played as its own hook builds it: only a followed copy joins the list (decision #746), the rest its count.
                    case SimResultLocation.Exhaust: ExhaustedIntoPile(copy, player, new[] { lands }, inOrder: true, every: false); break;
                    case SimResultLocation.DrawTop: OnTop(copy, player, lands); break;
                    case SimResultLocation.Default: Discarded(copy, player, lands); break;
                    // In your hand (SimEngine.RunCardPlay put it there), or nowhere (a Power).
                }
                result.Add(copy);
            }
        }
        return result;

        // Where it goes unplayed: its discard pile as it lands; or, exhausted, back its own way from your exhaust pile, else into that pile's list as a played
        // one that exhausts joins it.
        IEnumerable<SimState> Unplayed(SimHandCard playing) => UnplayedToResultPile(state, player, playing.Plays.Count > 0 ? playing.Plays[0].Card?.Card : null, forceExhaust,
            intoExhaustPile: branch =>
            {
                if (exhaustedBack != null) exhaustedBack(branch, forceExhaust);
                else if (playsAs == null && !upgrade) ExhaustedIntoPile(branch, player, new[] { card }, inOrder: true, exhaustOnNextPlay: forceExhaust);
                else ExhaustedIntoPile(branch, player, new[] { lands }, inOrder: true, every: false, exhaustOnNextPlay: forceExhaust);
            },
            intoDiscardPile: branch =>
            {
                PileCopyUnplayed(branch, player, lands);
                Discarded(branch, player, lands);
            },
            card.Exhausting);
    }

    /// <summary>
    /// Where a card an auto-play doesn't play goes (a listener's ShouldPlay says no, it's Unplayable, no enemy to aim at: CardCmd.AutoPlay's
    /// MoveToResultPileWithoutPlaying, then CardModel.MoveToResultPileWithoutPlaying, the same on both branches; decisions #820, #822): a replay's copy
    /// (IsDupe) leaves the fight (CardPileCmd.RemoveFromCombat, whose AfterCardChangedPiles no simulated listener answers); one that exhausts itself
    /// (<see cref="ExhaustsUnplayed"/>) goes into its owner's exhaust pile (<paramref name="intoExhaustPile"/>), then its exhaust is heard
    /// (<see cref="UnplayedExhaustHeard"/>); any other goes to their discard pile (<paramref name="intoDiscardPile"/>). A card whose play isn't built
    /// (<paramref name="played"/> null: an Unplayable card from a pile) exhausts only where the auto-play makes it (<paramref name="exhaustOnNextPlay"/>).
    /// </summary>
    /// <param name="exhausting">Its own exhaust's energy as its profile carries it, for a card whose play isn't built (SimDrawCard.Exhausting).</param>
    private static IEnumerable<SimState> UnplayedToResultPile(SimState state, int player, SimCard? played, bool exhaustOnNextPlay, Action<SimState> intoExhaustPile,
        Action<SimState> intoDiscardPile, ExhaustingCard? exhausting = null)
    {
        if (played is { Dupe: true }) return new[] { state };
        if (!ExhaustsUnplayed(played, exhaustOnNextPlay))
        {
            intoDiscardPile(state);
            return new[] { state };
        }
        intoExhaustPile(state);
        return UnplayedExhaustHeard(state, player, played, exhausting);
    }

    /// <summary>
    /// A card an auto-play doesn't play is exhausted (CardModel.MoveToResultPileWithoutPlaying): ExhaustOnNextPlay (Havoc's, set by AutoPlayFromDrawPile before
    /// CardCmd.AutoPlay) or the Exhaust keyword, a Power's too (SimCard.ExhaustsUnplayedOnly); not where a model would send it there once played (Corruption's
    /// ModifyCardPlayResultLocation is a played card's).
    /// </summary>
    private static bool ExhaustsUnplayed(SimCard? played, bool exhaustOnNextPlay) => exhaustOnNextPlay || played is { ExhaustsSelf: true } or { ExhaustsUnplayedOnly: true };

    /// <summary>
    /// The exhaust of a card an auto-play didn't play, once it's in its owner's exhaust pile (CardCmd.Exhaust: the fight's log's CardExhausted, then
    /// Hook.AfterCardExhausted, not caused by Ethereal), as an indirect event about it; then its own hook's energy (Drum of Battle's: ExhaustedEnergy, after
    /// the others, as a played card's own exhaust), its enchantment's replays as the board read them (no play of it spent them).
    /// </summary>
    private static IEnumerable<SimState> UnplayedExhaustHeard(SimState state, int player, SimCard? played, ExhaustingCard? exhausting)
    {
        var heard = ProcCardEvent(state, CardEvent.Exhausted, count: 1, player, indirect: true, card: played);
        if (played != null)
            return played.ExhaustEnergy > 0
                ? Then(heard, branch => ExhaustedEnergy(branch, player, played, played.ExhaustEnergy, played.ExhaustTimes, played.ExhaustReplays))
                : heard;
        return exhausting != null ? Then(heard, branch => ExhaustedEnergy(branch, player, exhausting)) : heard;
    }

    /// <summary>
    /// A card from its owner's hand that an auto-play doesn't play goes to their discard pile (decision #820: CardCmd.AutoPlay's MoveToResultPileWithoutPlaying,
    /// CardPileCmd.Add to the discard pile), as <paramref name="card"/>: a card drawn as its profile, a hand card as its play's (SimPlay.PileProfile), one not
    /// read as a card of unknown kind there. A teammate's piles followed by count gain one there.
    /// </summary>
    internal static void UnplayedIntoDiscardPile(SimState state, int player, SimDrawCard? card)
    {
        if (!DrawsFromPile(state, player))
        {
            IntoCountedDiscardPile(state, player, count: 1); // a teammate's piles by count (decision #730)
            return;
        }
        Discarded(state, player, card ?? new SimDrawCard(UnreadUnplayed) { Unread = UnreadUnplayed });
    }

    private const string UnreadUnplayed = "a card of your hand an auto-play didn't play went to your discard pile, and what it is there isn't read";

    /// <summary>A card into its owner's discard pile; nothing for an owner whose piles aren't followed by card (decision #553: a teammate's Howl from Beyond).</summary>
    private static void Discarded(SimState state, int player, SimDrawCard card)
    {
        if (state.Player(player)?.Draw == null) return;
        var simPlayer = state.MutablePlayer(player);
        simPlayer.Draw = simPlayer.Draw!.WithDiscarded(card);
    }

    /// <summary>A card put on top of its owner's draw pile (CardPilePosition.Top), known there; nothing for an owner whose piles aren't followed by card.</summary>
    private static void OnTop(SimState state, int player, SimDrawCard card)
    {
        if (state.Player(player)?.Draw == null) return;
        var simPlayer = state.MutablePlayer(player);
        simPlayer.Draw = simPlayer.Draw!.WithTopAt(index: 0, card);
    }

    /// <summary>
    /// CardPileCmd.AddGeneratedCardToCombat of a card into a player's draw pile at a random spot, as the game does it: the card into the pile
    /// (IntoDrawPile), then Hook.AfterCardGeneratedForCombat told of it for its creator (none: no one's created-card hooks; the fight's log has it
    /// under its creator, CombatHistory.CardGenerated, so none for no one).
    /// </summary>
    internal static IEnumerable<SimState> MadeIntoDrawPile(SimState state, PendingMade made)
    {
        var placed = IntoDrawPile(state, made.Player, made.Card);
        return made.Made is not { } card ? placed : Then(placed.ToList(), branch => ProcCardEvent(branch, CardEvent.Generated, count: 1, made.Creator, card: card));
    }

    /// <summary>
    /// A card made into a player's draw pile at a random spot (CardPileCmd.AddGeneratedCardToCombat, CardPilePosition.Random: Personal
    /// Hive's Dazed, Biiig Hug's Soot), so a later draw in the same simulation can draw it: with cards known on top, a branch for each
    /// spot among them (1 in the pile's count + 1 each) and one for anywhere below them, into the unordered rest. Its profile is the
    /// board's (SimPlayer.MadeCards); with none read (no pile, or not built), what it does later isn't known.
    /// </summary>
    internal static IEnumerable<SimState> IntoDrawPile(SimState state, int player, string card)
    {
        if (!DrawsFromPile(state, player))
        {
            IntoCountedDrawPile(state, player, count: 1, made: true); // a teammate's piles by count (decision #730)
            return new[] { state };
        }
        var simPlayer = state.Player(player)!;
        var profile = simPlayer.MadeCards?.GetValueOrDefault(card);
        if (profile == null)
        {
            state.Unmodelled ??= $"a {card} made into your draw pile, whose draw isn't built";
            return new[] { state };
        }
        return IntoDrawPile(state, player, profile);
    }

    /// <summary>A card made into a player's draw pile at a random spot (<see cref="IntoDrawPile(SimState, int, string)"/>) as <paramref name="profile"/>.</summary>
    internal static IEnumerable<SimState> IntoDrawPile(SimState state, int player, SimDrawCard profile)
    {
        var pile = state.Player(player)!.Draw!;
        var slots = pile.Count + 1;
        var result = new List<SimState>();
        var weight = state.Weight;
        // The cards only held on top for a put-back (decision #722: SimDrawPile.MixedTop, Biiig Hug's Soot as Ki Chant shuffles) are shuffled in with the rest:
        // a spot among them is a spot in the rest, which they leave once they're put back.
        var held = pile.MixedTop;
        for (var i = held; i <= pile.Top.Count; i++)
        {
            var branch = state.Branch(last: i == pile.Top.Count);
            branch.Weight = weight * (i < pile.Top.Count ? 1 : pile.RestCount + held + 1) / slots;
            branch.MutablePlayer(player).Draw = i < pile.Top.Count ? pile.WithTopAt(i, profile) : pile.WithInRest(profile);
            result.Add(branch);
        }
        return result;
    }

    /// <summary>
    /// The card is in your hand: what it changes there, then the draw reactions (Hook.AfterCardDrawn: every listener's Early, then
    /// every listener's AfterCardDrawn, in listener order: Iteration's and Pagestorm's draws among your powers, Void's own energy
    /// loss after your relics) and the draws they chain.
    /// </summary>
    private static IEnumerable<SimState> Drawn(SimState state, int player, SimDrawCard card, bool indirect, bool record = false)
    {
        var simPlayer = state.MutablePlayer(player);
        simPlayer.HandCount++;
        simPlayer.Drawn++;
        RetainJoins(state, player, card); // decision #709: by its profile
        // The draw a card acts on (RunDrawnCard): this card, and its id in AutoHand. Copied, not added to: branches share the list.
        if (record && state.DrawRecord != null) state.DrawRecord = new List<(SimDrawCard, int)>(state.DrawRecord) { (card, -1000 - simPlayer.Drawn) };
        var id = -1000 - simPlayer.Drawn;
        JoinHand(state, simPlayer, card, id);
        // Hook.AfterCardDrawn's early pass (an AfterCardDrawnEarly may auto-play it: Hellraiser's Strike, decision #718), then the AfterCardDrawn pass
        // (SimEngine.FireCardEvent): Confused's and the card's own Slither's rolls of its cost among them, read from their code (decisions #719, #725).
        return FireCardEvent(state, CardEvent.Drawn, player, indirect, drawn: card, drawnId: id);
    }

    internal const string DrawnCostUnread = "a cost set at random as a card was drawn, on a card whose cost before global modifiers isn't read";

    /// <summary>
    /// The cost of the card being drawn set for the combat to a roll by a draw hook read from its code (RollDrawnCostStep: Confused's on any card its owner
    /// draws whose cost isn't below 0, decision #719; the card's own Slither's on its card in its owner's hand, decision #725), each of
    /// <paramref name="choices"/> costs as likely (CardEnergyCost.SetThisCombat: an absolute local modifier after its others, so its cost before global
    /// modifiers is the roll; an X cost keeps its own). Where something reads the card's cost later this turn, a branch per cost: Simpleton's pick and
    /// Mummified Hand's from your hand (its SimPlayer.AutoHand entry, while Simpleton is on you), and Scrape's test of what it drew (its SimState.DrawRecord
    /// entry, while its profile keeps its cost: SimDrawCard.Free). Elsewhere nothing the simulation follows reads it, and nothing branches. A card that left
    /// its owner's hand in the draw's early pass (Hellraiser's Strike) isn't read this turn; a draw whose card isn't read (no profile) has no cost the
    /// simulation reads. None of the other draw reactions reads the drawn card's cost (one read from its code that did would be flagged:
    /// SimAdapter.DrawnCardNotKept).
    /// </summary>
    internal static IEnumerable<SimState> RollDrawnCost(SimState state, int player, int choices)
    {
        var card = state.DrawnCard;
        if (state.DrawnCardLeftHand || card == null || state.Player(player) is null) return new[] { state };
        return RollDrawnCost(state, player, card, state.DrawnCardId, choices);
    }

    /// <summary>
    /// The cost of the card being drawn changed by its own draw hook (decision #753: ChangeDrawnCostStep, Kingly Kick's base.EnergyCost.AddThisCombat(-1)
    /// as it's drawn): a local modifier after its others (LocalCostModifier.Modify, at least 0; an X cost or one below 0 keeps its own), on the drawn card
    /// where something reads its cost later this turn: its entry in its owner's followed hand (SimPlayer.AutoHand, UnplayableHand: Simpleton's and Mummified
    /// Hand's picks) and Scrape's record of what it drew (SimState.DrawRecord, while its profile keeps its cost). A cost raised from 0 isn't known (it may
    /// stand below 0 before the clamp): unknown there. A card that left its owner's hand in the draw's early pass (Hellraiser's Strike) isn't read.
    /// </summary>
    internal static IEnumerable<SimState> ChangeDrawnCost(SimState state, int player, CostChange change, int amount)
    {
        if (state.DrawnCardLeftHand || state.DrawnCard == null) return new[] { state };
        var simPlayer = state.Player(player);
        if (simPlayer == null) return new[] { state };
        var id = state.DrawnCardId;
        var action = new ChangeCostsAction(CostsOf.Picked, change, amount);
        foreach (var unplayable in new[] { false, true })
        {
            var cards = unplayable ? simPlayer.UnplayableHand : simPlayer.AutoHand;
            if (cards == null) continue;
            var index = cards.FindIndex(handCard => handCard.Id == id);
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
        // Scrape's record: the entry as the draw's listeners before this one left it (Confused's roll among your powers comes first).
        var record = state.DrawRecord;
        if (record != null && record.FindLastIndex(draw => draw.Id == id) is >= 0 and var recorded
            && record[recorded].Item1 is { Free: not null, LocalCost: >= 0 and var local } recordedCard)
        {
            int? cost = change switch
            {
                CostChange.Set => Math.Max(0, amount),
                CostChange.Add when amount > 0 && local == 0 => null,
                CostChange.Add => Math.Max(0, local + amount),
                _ => null,
            };
            if (cost == null)
            {
                state.Unmodelled ??= CostChangeUnknown;
                return new[] { state };
            }
            state.DrawRecord = new List<(SimDrawCard, int)>(record) { [recorded] = (recordedCard with { LocalCost = cost }, id) };
        }
        return new[] { state };
    }

    private static IEnumerable<SimState> RollDrawnCost(SimState state, int player, SimDrawCard card, int id, int choices)
    {
        var simPlayer = state.Player(player)!;
        var hand = simPlayer.Simpleton > 0 ? simPlayer.AutoHand : null;
        var inHand = hand?.FindIndex(handCard => handCard.Id == id) ?? -1;
        var auto = inHand >= 0 ? hand![inHand] : null;
        // An X cost keeps its own (GetWithModifiers returns its base), as does one below 0 (Unplayable: Confused passes over it, Slither can't enchant it).
        if (auto != null && (auto.Cost == XCost || auto.LocalCost < 0)) auto = null;
        var record = state.DrawRecord;
        var recorded = record != null && card.Free != null && card.LocalCost is >= 0 ? record.FindLastIndex(draw => draw.Id == id) : -1;
        if (auto == null && recorded < 0) return new[] { state };
        if (auto is { LocalCost: null })
        {
            state.Unmodelled ??= DrawnCostUnread;
            return new[] { state };
        }
        var result = new List<SimState>(choices);
        var weight = state.Weight / choices;
        for (var cost = 0; cost < choices; cost++)
        {
            var branch = state.Branch(last: cost == choices - 1);
            branch.Weight = weight;
            if (auto != null) branch.MutablePlayer(player).AutoHand = new List<SimHandCard>(hand!) { [inHand] = auto.WithLocalCost(cost) };
            if (recorded >= 0) branch.DrawRecord = new List<(SimDrawCard, int)>(record!) { [recorded] = (card with { LocalCost = cost }, id) };
            result.Add(branch);
        }
        return result;
    }

}
