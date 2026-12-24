namespace SpireQoL.Sim;

/// <summary>Cards in a player's piles a card plays (CardCmd.AutoPlay, decision #360; decompile v0.114.0).</summary>
public static partial class SimEngine
{
    /// <summary>
    /// AutoPlayCardsAction: the cards of the play owner's pile its code takes, one after another, each played free with its own play (CardCmd.AutoPlay;
    /// SimDrawCard.FromPile for a pile's card, SimHandCard.Plays for a hand card), in the middle of the card that plays them (its own state put back
    /// after). One random card a round (a branch per card there by its count, never the pile's order); or the list its code makes as it begins, each
    /// card in the pile's order, or shuffled and its first so many (a branch per card left by its count, each round). It stops once the fight is over
    /// (CardCmd.AutoPlay does nothing then). What can't be followed is unknown where it runs, never left out: cards the board didn't read for this
    /// auto-play, a card its filter can't be asked of, a hand or pile that changed in a way the simulator doesn't follow card by card.
    /// </summary>
    private static void RunAutoPlayCards(BranchSet branches, AutoPlayCardsAction action)
    {
        if (action.Way == AutoPlayWay.Random)
        {
            for (var i = 0; i < action.Count; i++) branches.Each(branch => AutoPlayRandom(branch, action));
            return;
        }
        branches.Do(branch => ListCards(branch, action));
        var most = branches.States.Count == 0 ? 0 : branches.States.Max(branch => branch.Player(Owner(branch))?.PileAutoPlays?.Listed?.Left ?? 0);
        for (var i = 0; i < most; i++) branches.Each(branch => AutoPlayListed(branch, action));
        branches.Do(branch =>
        {
            if (branch.Player(Owner(branch)) is { PileAutoPlays.Listed: not null }) Listed(branch, Owner(branch), listed: null);
        });
    }

    private static int Owner(SimState state) => state.CurrentPlay?.Owner ?? Who.You;

    // ------------------------------------------------------------------ auto-plays held to the ones the game made (the play audit's: decision #738)

    /// <summary>Why a held play is unknown: the game auto-played a card inside it that no branch of the simulation plays there (SimState.MadeAutoPlays).</summary>
    internal const string AutoPlayNotFollowed = "a card auto-played inside the play that no branch of its simulation plays there";

    /// <summary>This player's auto-plays are held to the ones the game made: yours, in the play audit's run (decision #738).</summary>
    private static bool HoldsAutoPlays(SimState state, int player) => state.MadeAutoPlays != null && player == Who.You;

    /// <summary>The card the game auto-played next, where the auto-plays are held; null when it played no more.</summary>
    private static SimMadeAutoPlay? NextHeld(SimState state) =>
        state.MadeAutoPlays is { } made && state.MadeAutoPlayAt >= 0 && state.MadeAutoPlayAt < made.Count ? made[state.MadeAutoPlayAt] : null;

    /// <summary>The branch played a card the game didn't, there: unknown (AutoPlayNotFollowed), and it follows no more of them (MadeAutoPlayAt -1).</summary>
    private static void NotFollowed(SimState state)
    {
        state.Unmodelled ??= AutoPlayNotFollowed;
        state.MadeAutoPlayAt = -1;
    }

    /// <summary>
    /// A hand card a random or listed auto-play may take, held to the game's (decision #738): any where they aren't held; else one that wouldn't play (a
    /// listener's ShouldPlay says no, or, given no target, no enemy to aim at: the game logs no play of it, decision #824), or the card the game played next.
    /// </summary>
    private static bool KeptByHeld(SimState state, int player, SimHandCard card, bool atTarget) =>
        !HoldsAutoPlays(state, player) || card.Plays.Count > 0 && WontPlay(state, card.Plays, atTarget) || NextHeld(state)?.IsHandCard(card.Id) == true;

    /// <summary>
    /// A pile's card an auto-play may take, held to the game's (decision #738): any where they aren't held; else one that wouldn't play (unplayable, a
    /// listener's ShouldPlay says no, or, given no target, no enemy to aim at: the game logs no play of it, decision #824), or one of the profile the game
    /// played next (one whose play isn't built too: unknown then).
    /// </summary>
    private static bool KeptByHeld(SimState state, int player, SimDrawCard card, bool upgrade, bool atTarget)
    {
        if (!HoldsAutoPlays(state, player)) return true;
        if ((upgrade ? card.FromPileUpgraded : card.FromPile) is { } built && (built.Plays.Count == 0 || WontPlay(state, built.Plays, atTarget))) return true;
        return NextHeld(state)?.IsPileCard(card.Key) == true;
    }

    /// <summary>
    /// CardCmd.AutoPlay won't play the card (both branches; decisions #820, #823): a listener's ShouldPlay says no, or, given no target
    /// (<paramref name="atTarget"/> false), it's aimed at an enemy and none is hittable (<see cref="AtAnyTarget"/>).
    /// </summary>
    private static bool WontPlay(SimState state, IReadOnlyList<SimPlay> plays, bool atTarget) =>
        RefusesToPlay(state, plays) || !atTarget && AtAnyTarget(state, plays).Count == 0;

    /// <summary>
    /// The plays of a card CardCmd.AutoPlay is given no target for (both branches): a card aimed at no one, its one play; one aimed at an enemy, its plays at
    /// a hittable one (the game picks among CombatState.HittableEnemies at random), one aimed at a teammate of its owner's, its plays at a living one (decision
    /// #926: at random too). None: it finds no target, and goes to its result pile unplayed.
    /// </summary>
    private static IReadOnlyList<SimPlay> AtAnyTarget(SimState state, IReadOnlyList<SimPlay> plays) =>
        AimedAtNoOne(plays) ? plays
            : plays.Where(play => AimedAtAPlayer(play) ? state.Player(play.TargetId) is { Hp: > 0 } : state.Enemy(play.TargetId) is { Alive: true, Hittable: true }).ToList();

    private static bool AimedAtNoOne(IReadOnlyList<SimPlay> plays) => plays.Count == 1 && plays[0].TargetId < 0 && !AimedAtAPlayer(plays[0]);

    /// <summary>A card's play at another player: a teammate, or you for a teammate's card.</summary>
    private static bool AimedAtAPlayer(SimPlay play) => Who.TeammateIndex(play.TargetId) >= 0 || play.TargetId == Who.You && play.Card is { Owner: not Who.You };

    /// <summary>
    /// An auto-play none of whose cards is the one the game played next (decision #738): the branch is unknown (AutoPlayNotFollowed), never one the game didn't
    /// make. Where the auto-plays aren't held this never comes.
    /// </summary>
    private static IEnumerable<SimState> NoneHeld(SimState state)
    {
        NotFollowed(state);
        return new[] { state };
    }

    /// <summary>
    /// A card of yours about to play by an auto-play (its card play logged in the game's history), held to the game's (decision #738): it's the card the game
    /// played next (<paramref name="isHeld"/>), and its plays are the ones at the enemy the game aimed it at (any, for a card aimed at none or one the board
    /// didn't have); the branch moves on to the next held card. Null where they're held and it isn't, or it has no play there: the branch is unknown
    /// (AutoPlayNotFollowed). <paramref name="plays"/> where nothing is held.
    /// </summary>
    private static IReadOnlyList<SimPlay>? HeldPlays(SimState state, int player, IReadOnlyList<SimPlay> plays, bool isHeld)
    {
        if (!HoldsAutoPlays(state, player)) return plays;
        var next = NextHeld(state);
        if (next == null || !isHeld)
        {
            NotFollowed(state);
            return null;
        }
        state.MadeAutoPlayAt++;
        if (next.Target == Who.None || AimedAtNoOne(plays)) return plays;
        var held = plays.Where(play => play.TargetId == next.Target).ToList();
        if (held.Count > 0) return held;
        NotFollowed(state);
        return null;
    }

    /// <summary>
    /// The play is over (decision #738): where its auto-plays are held, a branch that played a card the game didn't, or fewer of them than it did, is left out
    /// (one that went unmodelled before it got to them all stays: it may be what happened), and what's held stops, so the end of the turn's auto-plays run as
    /// in any prediction. A play none of whose branches played them all is unknown (AutoPlayNotFollowed) in each, never left without a branch.
    /// </summary>
    internal static void AutoPlaysHeldToTheEnd(BranchSet branches)
    {
        if (branches.States.Count == 0) return;
        var made = branches.States[0].MadeAutoPlays;
        if (made == null) return;
        var kept = branches.States.Where(branch => branch.MadeAutoPlayAt == made.Count || branch.MadeAutoPlayAt >= 0 && branch.Unmodelled != null).ToList();
        if (kept.Count == 0)
        {
            kept = branches.States;
            foreach (var branch in kept) branch.Unmodelled ??= AutoPlayNotFollowed;
        }
        foreach (var branch in kept) branch.MadeAutoPlays = null;
        branches.States = kept;
    }

    /// <summary>Whether a card's keys list the auto-play (true), can't tell (null: its filter can't be asked of it), or don't (false).</summary>
    private static bool? Lists(IReadOnlyList<string>? keys, string key) => keys == null ? false : keys.Contains(key) ? true : keys.Contains(key + "?") ? null : false;

    /// <summary>The board read the owner's cards for this auto-play (SimPlayer.AutoPlayKeys); else the branch is unknown.</summary>
    private static bool ReadFor(SimState state, SimPlayer player, AutoPlayCardsAction action)
    {
        if (player.PileAutoPlays?.Keys.Contains(action.Key) == true) return true;
        state.Unmodelled ??= $"{action.Key}: the cards it auto-plays weren't read on this board";
        return false;
    }

    /// <summary>One card at random among the ones there now its filter lets through (or its fallback's, with none), played.</summary>
    private static IEnumerable<SimState> AutoPlayRandom(SimState state, AutoPlayCardsAction action)
    {
        var owner = Owner(state);
        var simPlayer = state.Player(owner);
        if (simPlayer == null || !state.TakesPart(owner) || FightOver(state) || !ReadFor(state, simPlayer, action)) return new[] { state };
        switch (action.Pile)
        {
            case SimPile.Hand:
            {
                if (simPlayer.AutoHand == null || state.AutoPlaysUnknown)
                {
                    state.Unmodelled ??= $"{action.Key}: an auto-play from a hand that changed in a way not simulated";
                    return new[] { state };
                }
                var playing = state.CurrentPlay?.Card.HandId ?? 0;
                var candidates = simPlayer.AutoHand.Where(card => card.Id != playing && Lists(card.AutoPlayedBy, action.Key) != false).ToList();
                if (candidates.Any(card => Lists(card.AutoPlayedBy, action.Key) == null))
                {
                    state.Unmodelled ??= $"{action.Key}: a card in your hand its filter can't be asked of";
                    return new[] { state };
                }
                return PlayFromHand(state, owner, candidates, action);
            }
            case SimPile.Draw:
            {
                var pile = simPlayer.Draw;
                if (pile == null)
                {
                    state.Unmodelled ??= $"{action.Key}: an auto-play from a draw pile the simulator doesn't know card by card";
                    return new[] { state };
                }
                var picks = Candidates(pile, action.Key);
                if (picks == null || picks.Count == 0 && action.Fallback != null && (picks = Candidates(pile, action.Fallback)) == null)
                {
                    state.Unmodelled ??= $"{action.Key}: a card in your draw pile its filter can't be asked of";
                    return new[] { state };
                }
                if (picks.Count == 0) return new[] { state };
                var total = picks.Sum(pick => pick.Count);
                // Held to the game's auto-plays (decision #738): the cards of the one it played next, each with its share of the roll.
                var kept = HoldsAutoPlays(state, owner) ? picks.Where(pick => KeptByHeld(state, owner, pick.Card, action.Upgraded, action.AtTarget)).ToList() : picks;
                if (kept.Count == 0) return NoneHeld(state);
                var result = new List<SimState>();
                // The last option is the branch it rolls from (decisions #498, #502, #504: a copy fewer; each copy is made from it before it changes).
                var weight = state.Weight;
                for (var i = 0; i < kept.Count; i++)
                {
                    var (card, count, top, group) = kept[i];
                    var branch = state.Branch(last: i == kept.Count - 1);
                    branch.Weight = weight * count / total;
                    branch.MutablePlayer(owner).Draw = top >= 0 ? pile.WithoutTopAt(top) : pile.WithoutOneOf(group);
                    result.AddRange(PlayFromPile(branch, owner, card, forceExhaust: false, action.Upgraded, action.AtTarget));
                }
                return result;
            }
            default:
                state.Unmodelled ??= $"{action.Key}: a random auto-play from your {action.Pile} pile isn't followed";
                return new[] { state };
        }
    }

    /// <summary>The draw pile's cards an auto-play's filter lets through: each known top card, then each profile of the rest; null when one can't be asked.</summary>
    private static List<(SimDrawCard Card, int Count, int Top, int Group)>? Candidates(SimDrawPile pile, string key)
    {
        var candidates = new List<(SimDrawCard, int, int, int)>();
        for (var i = 0; i < pile.Top.Count; i++)
            switch (Lists(pile.Top[i].AutoPlayedBy, key))
            {
                case null: return null;
                case true: candidates.Add((pile.Top[i], 1, i, -1)); break;
            }
        for (var i = 0; i < pile.Rest.Count; i++)
            switch (Lists(pile.Rest[i].Card.AutoPlayedBy, key))
            {
                case null: return null;
                case true: candidates.Add((pile.Rest[i].Card, pile.Rest[i].Count, -1, i)); break;
            }
        return candidates;
    }

    /// <summary>
    /// One of <paramref name="candidates"/> from the owner's hand played (CombatCardSelection: each equally likely), at a random hittable enemy for a card
    /// aimed at one (its plays, one per such enemy), in the middle of the play that auto-plays it (its own state put back after).
    /// </summary>
    private static IEnumerable<SimState> PlayFromHand(SimState state, int owner, List<SimHandCard> candidates, AutoPlayCardsAction action)
    {
        if (candidates.Count == 0) return new[] { state };
        var yours = owner == Who.You;
        // Held to the game's auto-plays (decision #738): the card it played next, with its share of the roll.
        var weight = state.Weight / candidates.Count;
        if (HoldsAutoPlays(state, owner) && (candidates = candidates.Where(card => KeptByHeld(state, owner, card, action.AtTarget)).ToList()).Count == 0) return NoneHeld(state);
        var frame = state.SaveFrame();
        var result = new List<SimState>();
        // The last option is the branch it rolls from (decision #502: a copy fewer, as every roll's; each copy is made from it before it changes).
        for (var i = 0; i < candidates.Count; i++)
        {
            var card = candidates[i];
            var branch = state.Branch(last: i == candidates.Count - 1);
            branch.Weight = weight;
            var simPlayer = branch.MutablePlayer(owner);
            simPlayer.AutoHand = simPlayer.AutoHand!.Where(handCard => handCard.Id != card.Id).ToList();
            KeepReplayAhead(simPlayer, card);
            // A listener's ShouldPlay says no (Smoggy's Smog cards, decision #475): to the discard pile unplayed (CardCmd.AutoPlay).
            if (RefusesToPlay(branch, card.Plays))
            {
                result.AddRange(LeavesHandUnplayed(branch, owner, card));
                continue;
            }
            if (card.Plays.Count == 0)
            {
                if (yours) branch.AutoPlayed++;
                HandCopyAutoPlayed(simPlayer, card.Name, landsAs: null);
                branch.AutoPlaysUnknown = true;
                branch.Unmodelled ??= $"{action.Key}: {card.Name} auto-played from your hand, a play that isn't simulated";
                result.Add(branch);
                continue;
            }
            var target = branch.CurrentPlay?.Target ?? Who.None;
            IReadOnlyList<SimPlay>? plays = action.AtTarget && !AimedAtNoOne(card.Plays)
                ? card.Plays.Where(play => play.TargetId == target).ToList()
                : AtAnyTarget(branch, card.Plays);
            if (plays.Count == 0 && action.AtTarget)
            {
                // Given the play's target, CardCmd.AutoPlay plays it there, alive or not: a play not built at it is unknown, as a pile's card's (PlayFromPile).
                if (yours) branch.AutoPlayed++;
                branch.AutoPlaysUnknown = true;
                branch.Unmodelled ??= AtTargetUnbuilt;
                result.Add(branch);
                continue;
            }
            if (plays.Count == 0)
            {
                // No enemy to hit: it goes to the discard pile unplayed (CardCmd.AutoPlay), no card play logged (decision #823).
                result.AddRange(LeavesHandUnplayed(branch, owner, card));
                continue;
            }
            if (yours) branch.AutoPlayed++;
            if ((plays = HeldPlays(branch, owner, plays, NextHeld(branch)?.IsHandCard(card.Id) == true)) == null)
            {
                result.Add(branch);
                continue;
            }
            // Played: a copy whose own hooks act wherever it is goes from your hand to the play pile and then where its play sends it, as a card played from
            // your hand does (decision #737: CopyPlayed, PlayedCopyResolves; the discard pile holding it as its profile where its play carries one).
            var targetWeight = branch.Weight / plays.Count;
            for (var j = 0; j < plays.Count; j++)
            {
                var play = plays[j];
                var copy = branch.Branch(last: j == plays.Count - 1);
                copy.Weight = targetWeight;
                var sub = new BranchSet(copy, nested: true);
                ApplyPlay(sub, play);
                foreach (var after in sub.States)
                {
                    after.RestoreFrame(frame);
                    result.Add(after);
                }
            }
        }
        return result;
    }

    /// <summary>The list an auto-play of a list makes as it begins (SimPileAutoPlays.Listed): its filter's cards there now.</summary>
    private static void ListCards(SimState state, AutoPlayCardsAction action)
    {
        var owner = Owner(state);
        var simPlayer = state.Player(owner);
        if (simPlayer == null || !state.TakesPart(owner) || FightOver(state) || !ReadFor(state, simPlayer, action)) return;
        if (simPlayer.PileAutoPlays!.Listed != null)
        {
            state.Unmodelled ??= $"{action.Key}: an auto-play of a list inside another's";
            return;
        }
        switch (action.Pile, action.Way)
        {
            case (SimPile.Hand, AutoPlayWay.Each) when simPlayer.AutoHand != null && !state.AutoPlaysUnknown:
            {
                var playing = state.CurrentPlay?.Card.HandId ?? 0;
                var listed = simPlayer.AutoHand.Where(card => card.Id != playing && Lists(card.AutoPlayedBy, action.Key) != false).ToList();
                if (listed.Any(card => Lists(card.AutoPlayedBy, action.Key) == null))
                {
                    state.Unmodelled ??= $"{action.Key}: a card in your hand its filter can't be asked of";
                    return;
                }
                Listed(state, owner, new SimListedCards(listed.Select(card => card.Id).ToList(), Array.Empty<SimDrawGroup>(), listed.Count));
                return;
            }
            case (SimPile.Discard, AutoPlayWay.Shuffled) when simPlayer.Draw is { } pile:
            {
                var listed = new List<SimDrawGroup>();
                foreach (var group in pile.Discard)
                    switch (Lists(group.Card.AutoPlayedBy, action.Key))
                    {
                        case null:
                            state.Unmodelled ??= $"{action.Key}: a card in your discard pile its filter can't be asked of";
                            return;
                        case true: listed.Add(group); break;
                    }
                var count = listed.Sum(group => group.Count);
                Listed(state, owner, new SimListedCards(Array.Empty<int>(), listed, Math.Min(action.Count, count)));
                return;
            }
            case (SimPile.Exhaust, AutoPlayWay.Each) when simPlayer.ExhaustCards is { Whole: true } exhausted:
            {
                if (exhausted.Cards.Count != simPlayer.ExhaustPile)
                {
                    state.Unmodelled ??= $"{action.Key}: cards exhausted in this simulation aren't followed one by one";
                    return;
                }
                var listed = new List<SimDrawGroup>();
                // The cards it lists of a group that went there in an order not held (decision #746: SimExhaustedCard.AfterUnordered) must be alike.
                string? groupKey = null;
                foreach (var exhaustedCard in exhausted.Cards)
                {
                    if (exhaustedCard.Listed.Unread != null)
                    {
                        state.Unmodelled ??= $"{action.Key}: a card in your exhaust pile whose profile there isn't read";
                        return;
                    }
                    if (!exhaustedCard.AfterUnordered) groupKey = null;
                    switch (Lists(exhaustedCard.Listed.AutoPlayedBy, action.Key))
                    {
                        case null:
                            state.Unmodelled ??= $"{action.Key}: a card in your exhaust pile its filter can't be asked of";
                            return;
                        case true:
                            if (groupKey != null && groupKey != exhaustedCard.Listed.Key)
                            {
                                state.Unmodelled ??= $"{action.Key}: cards that went into your exhaust pile together, in an order not held, differ";
                                return;
                            }
                            groupKey = exhaustedCard.Listed.Key;
                            listed.Add(new SimDrawGroup(exhaustedCard.Listed, Count: 1));
                            break;
                    }
                }
                Listed(state, owner, new SimListedCards(Array.Empty<int>(), listed, listed.Count));
                return;
            }
        }
        state.Unmodelled ??= $"{action.Key}: an auto-play of cards in your {action.Pile} pile the simulator doesn't follow card by card here";
    }

    /// <summary>The next card of the list played: the hand's next card, the exhaust pile's next, or one of the shuffled ones left (a branch each by its count).</summary>
    private static IEnumerable<SimState> AutoPlayListed(SimState state, AutoPlayCardsAction action)
    {
        var owner = Owner(state);
        var simPlayer = state.Player(owner);
        var listed = simPlayer?.PileAutoPlays?.Listed;
        if (simPlayer == null || listed is not { Left: > 0 }) return new[] { state };
        if (!state.TakesPart(owner) || FightOver(state))
        {
            Listed(state, owner, listed with { Left = 0 });
            return new[] { state };
        }
        if (listed.HandCards.Count > 0)
        {
            var id = listed.HandCards[0];
            Listed(state, owner, listed with { HandCards = listed.HandCards.Skip(1).ToList(), Left = listed.Left - 1 });
            var card = state.AutoPlaysUnknown ? null : simPlayer.AutoHand?.FirstOrDefault(handCard => handCard.Id == id);
            if (card == null)
            {
                state.Unmodelled ??= $"{action.Key}: a card it listed in your hand left it, or the hand changed in a way not simulated, before its turn";
                return new[] { state };
            }
            return PlayFromHand(state, owner, new List<SimHandCard> { card }, action);
        }
        if (action.Pile == SimPile.Exhaust) return PlayFromExhaust(state, owner, listed, action);
        // A shuffled list: any card left, by its count.
        var total = listed.PileCards.Sum(group => group.Count);
        // Held to the game's auto-plays (decision #738): the cards of the one it played next, each with its share of the roll.
        var last = listed.PileCards.Count - 1;
        if (HoldsAutoPlays(state, owner))
        {
            last = -1;
            for (var i = 0; i < listed.PileCards.Count; i++)
                if (KeptByHeld(state, owner, listed.PileCards[i].Card, action.Upgraded, action.AtTarget)) last = i;
            if (last < 0) return NoneHeld(state);
        }
        var result = new List<SimState>();
        // The last option is the branch it rolls from (decisions #498, #502, #504: a copy fewer; each copy is made from it before it changes).
        var weight = state.Weight;
        for (var i = 0; i <= last; i++)
        {
            var group = listed.PileCards[i];
            if (!KeptByHeld(state, owner, group.Card, action.Upgraded, action.AtTarget)) continue;
            var branch = state.Branch(last: i == last);
            branch.Weight = weight * group.Count / total;
            var index = i;
            Listed(branch, owner, listed with
            {
                PileCards = listed.PileCards.Select((other, at) => at == index ? other with { Count = other.Count - 1 } : other).Where(other => other.Count > 0).ToList(),
                Left = listed.Left - 1,
            });
            var player = branch.MutablePlayer(owner);
            // A pile no longer followed by card (decision #684: a card auto-played off it whose play isn't built) doesn't say where the card is.
            var at = player.Draw?.Discard.FindIndex(discarded => discarded.Card.Key == group.Card.Key) ?? -1;
            if (at < 0)
            {
                branch.Unmodelled ??= player.Draw == null ? $"{action.Key}: your piles stopped being followed by card before its turn"
                    : $"{action.Key}: a card it listed in your discard pile left it before its turn";
                result.Add(branch);
                continue;
            }
            player.Draw = player.Draw!.WithoutOneDiscarded(at);
            result.AddRange(PlayFromPile(branch, owner, group.Card, forceExhaust: false, action.Upgraded, action.AtTarget));
        }
        return result;
    }

    /// <summary>
    /// The exhaust pile's next listed card played: it leaves the pile (SimPlayer.ExhaustCards, ExhaustPile), plays, and goes back there when its play
    /// exhausts it (its own exhaust counts it in again: upgraded, when the auto-play upgraded it), else to the discard pile.
    /// </summary>
    private static IEnumerable<SimState> PlayFromExhaust(SimState state, int owner, SimListedCards listed, AutoPlayCardsAction action)
    {
        var card = listed.PileCards[0].Card;
        Listed(state, owner, listed with { PileCards = listed.PileCards.Skip(1).ToList(), Left = listed.Left - 1 });
        var player = state.MutablePlayer(owner);
        var exhausted = player.ExhaustCards;
        var at = exhausted?.IndexOfListed(card.Key) ?? -1;
        if (at < 0 || exhausted!.Cards.Count != player.ExhaustPile)
        {
            state.Unmodelled ??= $"{action.Key}: a card it listed in your exhaust pile left it, or cards were exhausted that aren't followed one by one, before its turn";
            return new[] { state };
        }
        if (card.Upgradable && exhausted.Upgraded) state.Unmodelled ??= $"{action.Key}: a card that could have been upgraded in your exhaust pile played from there";
        var taken = exhausted.Cards[at];
        player.ExhaustCards = exhausted.Without(at);
        player.ExhaustPile--;
        // Upgraded first (Knife Trap+): what goes back is the upgraded card, in your other piles its upgraded profile where that's read (a followed copy's own
        // profile where it isn't: it's still followed).
        var upgraded = action.Upgraded && card.FromPileUpgraded != null;
        var back = upgraded ? card with { Key = card.Key + "|upgraded", FromPile = card.FromPileUpgraded } : card;
        var pile = upgraded && taken.Pile is { Upgradable: true } own ? own.UpgradedTo ?? (taken.IsCopy ? own : null) : taken.Pile;
        // It lands in another pile as its profile there (decision #746), where the list holds it.
        // Havoc's ExhaustOnNextPlay, where it exhausted the card unplayed, is still on it (decision #825): its play exhausts it again.
        return PlayFromPile(state, owner, card, forceExhaust: taken.ExhaustOnNextPlay, action.Upgraded, action.AtTarget,
            exhaustedBack: (branch, flagged) => ExhaustedBack(branch, owner, new SimExhaustedCard(back) { Pile = pile, ExhaustOnNextPlay = flagged }), landsAs: upgraded ? pile : taken.Pile);
    }

    /// <summary>The owner's auto-play under way listing <paramref name="listed"/> (SimPileAutoPlays.Listed).</summary>
    private static void Listed(SimState state, int owner, SimListedCards? listed)
    {
        var player = state.MutablePlayer(owner);
        player.PileAutoPlays = player.PileAutoPlays! with { Listed = listed };
    }
}
