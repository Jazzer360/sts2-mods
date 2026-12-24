namespace SpireQoL.Sim;

/// <summary>
/// The history ledger (decision #191): the counts of the game's log of the fight the board's cards, relics and powers ask about
/// (SimState.History), each player's seeded by the adapter from the game's log in the start state, then counted forward here by the
/// simulator's own events, at the place the game logs each one (just before its After hook). This turn's counts start over as the
/// enemies' turn starts (the entries the player's turn left no longer happened "this turn": CombatHistoryEntry.HappenedThisTurn).
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// Counts an event the game logs into every player's ledger whose queries count it. A query that counts a card play once (PerCardPlay) counts
    /// only the play in progress's first such entry, and one that leaves the hook's play out (ExceptThisPlay) keeps what the play logged
    /// (SimState.PlayLogged): such a query counts only entries of a card play, in that play's player's ledger alone (HistoryQueryReader reads no other).
    /// </summary>
    internal static void Record(SimState state, HistoryEvent entry)
    {
        var queries = state.History;
        if (queries.Count == 0) return;
        foreach (var query in queries)
        {
            if (query.Kind != entry.Kind || query.IsTurnPlayCount) continue;
            var byPlay = query.PerCardPlay || query.ExceptThisPlay;
            if (byPlay && (entry.PlayOwner == null || state.CurrentPlay == null)) continue;
            if (query.PerCardPlay && state.PlayLogged[query.Key] > 0) continue;
            foreach (var id in state.PlayerIds)
            {
                if (state.Player(id) == null) continue;
                var unknown = entry.Unknown(query) && entry.CountsFor(HistoryEvent.WithoutUnknownTests(query), id);
                if (!unknown && !entry.CountsFor(query, id)) continue;
                var player = state.MutablePlayer(id);
                var counts = query.Scope == HistoryScope.ThisTurn ? player.Turn : player.Fight;
                // A last-player-turn query counts the player turn going on under a name of its own (its count is the last one's until their next turn starts).
                var key = query.Scope == HistoryScope.LastPlayerTurn ? query.ThisPlayerTurnKey : query.Key;
                // A query summing the entries' amounts adds this one's (decision #673: Radiate's stars gained); any other counts it.
                counts = unknown ? counts.With(key, counts[key], data: 1) : counts.Add(key, delta: query.SumsAmount ? entry.Amount ?? 0 : 1);
                if (query.Scope == HistoryScope.ThisTurn) player.Turn = counts;
                else player.Fight = counts;
                if (byPlay && !unknown) state.PlayLogged = state.PlayLogged.Add(query.Key, delta: query.SumsAmount ? entry.Amount ?? 0 : 1);
            }
        }
    }

    /// <summary>
    /// A player's count of a query (its ledger entry); null when an event it may count wasn't read (its card's kind), or when the start state
    /// has no seed for it. <paramref name="play"/>: the hook's card play, whose own entries a query that leaves them out doesn't count (the play in
    /// progress: what it logged, SimState.PlayLogged; one not started yet logged nothing); null where the hook has none.
    /// </summary>
    public static int? HistoryCount(SimState state, int player, HistoryQuery query, SimCardPlay? play = null)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null) return 0;
        // A question the adapter didn't seed has no count to go on: unknown, never 0.
        if (!query.IsTurnPlayCount && !state.History.Contains(query)) return null;
        var counts = query.Scope == HistoryScope.ThisTurn ? simPlayer.Turn : simPlayer.Fight;
        if (counts.DataOf(query.Key) != 0 && !query.IsTurnPlayCount) return null;
        var count = counts[query.Key];
        if (!query.ExceptThisPlay || play == null || state.CurrentPlay == null) return count;
        // Another play than the one in progress: what it logged isn't kept.
        if (play != state.CurrentPlay) return null;
        return play.Owner == player ? count - state.PlayLogged[query.Key] : count;
    }

    /// <summary>
    /// Why a player's count of a query is unknown (HistoryCount gave null), in words the audits count (decision #675): the start state has no seed for it, an
    /// event of the prediction it may count whose card's class or kind isn't read (a card made by a roll, a pick or a copy), one whose amount isn't read, or
    /// another play's own entries.
    /// </summary>
    internal static string HistoryUnknownWhy(SimState state, int player, HistoryQuery query)
    {
        if (!query.IsTurnPlayCount && !state.History.Contains(query)) return BoardCountNotSeeded;
        var counts = state.Player(player) is { } simPlayer ? query.Scope == HistoryScope.ThisTurn ? simPlayer.Turn : simPlayer.Fight : NamedCounts.Empty;
        if (counts.DataOf(query.Key) == 0) return BoardCountOtherPlay;
        if (query.SumsAmount || (query.Details & HistoryDetail.AmountAboveZero) != 0) return query.Kind == HistoryKind.StarsModified ? BoardCountStarsUnread : BoardCountAmountUnread;
        return query.Kind == HistoryKind.CardGenerated ? BoardCountMadeCardUnread : BoardCountCardUnread;
    }

    internal const string BoardCountNotSeeded = "a count of the fight's log the start state has no seed for";
    internal const string BoardCountOtherPlay = "a count of the fight's log leaving out another play's entries";
    internal const string BoardCountStarsUnread = "a count of the stars gained after a gain whose amount isn't read";
    internal const string BoardCountAmountUnread = "a sum of the fight's log after an entry whose amount isn't read";
    internal const string BoardCountMadeCardUnread = "a count of the cards made by class, type or tag after a card made whose class isn't read";
    internal const string BoardCountCardUnread = "a count of the fight's log by card after an entry whose card isn't read";

    /// <summary>A card play's entry (CardPlayStartedEntry, CardPlayFinishedEntry) for the ledger's queries of plays.</summary>
    private static void RecordPlay(SimState state, SimCardPlay play, PlayStage stage)
    {
        var details = HistoryDetail.None;
        if (play.PlayIndex == 0) details |= HistoryDetail.FirstInSeries;
        if (!play.AutoPlay) details |= HistoryDetail.NotAutoPlay;
        if (play.Card.Energy == 0) details |= HistoryDetail.ZeroEnergy; // Resources.EnergyValue: an X cost's X too
        if (stage == PlayStage.Finished && play.Card.Ethereal) details |= HistoryDetail.Ethereal;
        if (!play.Card.Dupe) details |= HistoryDetail.NotACopy;
        var kind = stage == PlayStage.Started ? HistoryKind.CardPlayStarted : HistoryKind.CardPlayFinished;
        var entry = new HistoryEvent(kind, play.Owner) { Details = details, CardType = play.Card.Type, CardTags = play.Card.Tags, CardKnown = true };
        Record(state, entry);
        NoteLastPlay(state, entry, play.Card);
    }

    /// <summary>
    /// The entry the game logs for a card event (CardDrawn, CardExhausted, CardDiscarded, CardGenerated, EnergySpent, StarsModified), its
    /// card's kind when the event knows it. A stars event's amount (decision #673): a gain's <paramref name="amount"/> (PlayerCmd.GainStars' amount, the
    /// change PlayerCombatState.Stars logs; null where it isn't known), a spend's the card's stars taken away.
    /// </summary>
    private static void RecordCardEvent(SimState state, CardEvent cardEvent, int player, int? amount)
    {
        if (state.History.Count == 0 || !Who.IsPlayer(player)) return;
        var entry = cardEvent switch
        {
            CardEvent.Drawn => new HistoryEvent(HistoryKind.CardDrawn, player) { Details = HistoryDetail.NotHandDraw, CardType = DrawnType(state), CardKnown = state.DrawnCard != null },
            CardEvent.Exhausted => new HistoryEvent(HistoryKind.CardExhausted, player),
            CardEvent.Discarded => new HistoryEvent(HistoryKind.CardDiscarded, player),
            // A made card's class and type when the code that made it names it (the event's card); otherwise the pool it was drawn from, where that's
            // read (decision #682: what its cards all answer is settled), else unknown. A read model's roll (SimCard.RandomClass: Calamity's Attacks, Spectrum
            // Shift's colorless cards) is its pool's too (decision #686), never a known card of no class, no tag and no name.
            CardEvent.Generated => state.EventCard is { RandomClass: false } made
                ? new HistoryEvent(HistoryKind.CardGenerated, player) { CardType = made.Type, CardTags = made.Tags, Card = new CardId(made.Name), CardKnown = true }
                : new HistoryEvent(HistoryKind.CardGenerated, player) { Pool = state.EventPool },
            // One event for each energy spent (CountEvent takes one energy each), so each adds 1 to a sum of the energy (Helix Drill's: decision #674).
            CardEvent.EnergySpent => new HistoryEvent(HistoryKind.EnergySpent, player) { Amount = 1 },
            CardEvent.StarsGained => new HistoryEvent(HistoryKind.StarsModified, player) { Amount = amount },
            CardEvent.StarsSpent => new HistoryEvent(HistoryKind.StarsModified, player) { Amount = state.CurrentPlay is { } spending ? -spending.Card.Stars : null },
            _ => (HistoryEvent?)null,
        };
        if (entry is { } logged) Record(state, logged);
    }

    /// <summary>
    /// The type of the card drawn as its profile has it: a Status when its profile says so (SimDrawCard.Status: the adapter marks the Status cards
    /// when something on the board reads them), else the type it read (none when nothing reads it).
    /// </summary>
    private static SimCardType DrawnType(SimState state) => state.DrawnCard is { Status: true } ? SimCardType.Status : state.DrawnCard?.Type ?? SimCardType.None;

    /// <summary>
    /// DamageReceivedEntry for a player: the HP they lost (Result.UnblockedDamage), whether block took all of it (Result.WasFullyBlocked) and the
    /// damage's props. CreatureCmd.Damage logs it only while the fight is in progress and not ending (decision #469), asked as the damage's results
    /// are applied.
    /// </summary>
    private static void RecordDamageReceived(SimState state, int player, SimProps props, int lost, bool fullyBlocked)
    {
        if (state.History.Count == 0 || FightOver(state)) return;
        var details = lost > 0 ? HistoryDetail.Unblocked : HistoryDetail.None;
        if (!fullyBlocked) details |= HistoryDetail.NotFullyBlocked;
        if (props.IsPoweredAttack()) details |= HistoryDetail.PoweredAttack;
        Record(state, new HistoryEvent(HistoryKind.DamageReceived, player) { Details = details });
    }

    /// <summary>
    /// The players' next turn starts (PlayerCombatState.IncrementTurnNumber as the side switches to them): each last-player-turn query's count is the
    /// turn that just ended's (their turn and the enemies' turn after it), and the new player turn's starts at none.
    /// </summary>
    internal static void PlayerTurnCountsMoveOn(SimState state)
    {
        foreach (var query in state.History)
        {
            if (query.Scope != HistoryScope.LastPlayerTurn) continue;
            var key = query.ThisPlayerTurnKey;
            foreach (var id in state.PlayerIds)
            {
                var simPlayer = state.Player(id);
                if (simPlayer == null || !state.TurnIsFor(id)) continue;
                var fight = simPlayer.Fight;
                var moved = fight.With(query.Key, fight[key], data: fight.DataOf(key)).With(key, 0, data: 0);
                if (!ReferenceEquals(moved, fight)) state.MutablePlayer(id).Fight = moved;
            }
        }
    }

    /// <summary>The enemies' turn starts: the counts of the players' turn start over (nothing of theirs happened this turn yet).</summary>
    private static void TurnCountsStartOver(SimState state)
    {
        foreach (var id in state.PlayerIds)
            if (state.Player(id) is { Turn.Count: > 0 }) state.MutablePlayer(id).Turn = NamedCounts.Empty;
    }
}
