using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// The kinds of entries in the game's log of the fight (CombatManager.Instance.History, MegaCrit.Sts2.Core.Combat.History.Entries), as
/// the history ledger counts them (decision #191).
/// </summary>
public enum HistoryKind
{
    CardPlayStarted, CardPlayFinished, CardDrawn, CardDiscarded, CardExhausted, CardGenerated, CardAfflicted, DamageReceived,
    CreatureAttacked, BlockGained, PowerReceived, EnergySpent, OrbChanneled, StarsModified, Summoned, ArrowShot, MonsterPerformedMove,
    PotionUsed,
}

/// <summary>
/// Which entries a query counts by when they happened: this side's turn (CombatHistoryEntry.HappenedThisTurn), the whole fight, or the owner's last
/// player turn (HappenedLastPlayerTurn(owner): the entry's turn number for that player is one before theirs now, their turn and the enemies' turn after
/// it, as PlayerCombatState.TurnNumber goes up only as the side switches to the players).
/// </summary>
public enum HistoryScope { ThisTurn, ThisFight, LastPlayerTurn }

/// <summary>
/// Whose entries a query counts, by the entry's own creature or player (the play's player, who drew or exhausted the card, who made it,
/// who applied the power, who took the damage, who attacked): anyone's, the owner's (the player whose card, relic or power asks), or the
/// owner's Osty's; or an entry whose card play is the owner's (OwnersPlay: BlockGainedEntry's e.CardPlay.Player, whose own creature is the one
/// that gained the block).
/// </summary>
public enum HistoryWhose { Anyone, Owner, OwnersOsty, OwnersPlay }

/// <summary>The tests of an entry's detail a query makes besides its kind, scope and whose (each one the game's code makes: decision #191).</summary>
[Flags]
public enum HistoryDetail
{
    None = 0,
    /// <summary>DamageReceivedEntry: Result.UnblockedDamage &gt; 0 (Spite, Tear Asunder).</summary>
    Unblocked = 1,
    /// <summary>A play's Resources.EnergyValue == 0: played for no energy (Feral).</summary>
    ZeroEnergy = 2,
    /// <summary>A play's IsFirstInSeries: not a replay's later play (Echo Form).</summary>
    FirstInSeries = 4,
    /// <summary>CardPlayFinishedEntry.WasEthereal (Banshee's Cry, Pull From Below).</summary>
    Ethereal = 8,
    /// <summary>A play that isn't an auto-play (!CardPlay.IsAutoPlay: Pael's Eye).</summary>
    NotAutoPlay = 16,
    /// <summary>CardDrawnEntry: not the turn's hand draw (!FromHandDraw: Death March).</summary>
    NotHandDraw = 32,
    /// <summary>The damage's props are a powered attack (Result.Props.IsPoweredAttack()).</summary>
    PoweredAttack = 64,
    /// <summary>BlockGainedEntry: its props are a card's or a monster's move (Props.IsCardOrMonsterMove(): Unmovable).</summary>
    CardOrMove = 128,
    /// <summary>DamageReceivedEntry: !Result.WasFullyBlocked (Emotion Chip): not every point of it taken by block (an Unblockable hit, or one with no block to take it, included).</summary>
    NotFullyBlocked = 256,
    /// <summary>The entry's amount is above 0 (StarsModifiedEntry: e.Amount &gt; 0, a gain and not a spend: Radiate's, decision #673).</summary>
    AmountAboveZero = 512,
    /// <summary>A play whose card isn't a copy that played itself (!CardPlay.Card.IsDupe: History Course's, decision #910).</summary>
    NotACopy = 1024,
}

/// <summary>
/// One question about the game's log of the fight (decision #191): entries of a kind, in a scope, whose, with the detail its code tests
/// (a card's type or tag, a power's class, a made card's class, an orb's kind, the detail flags). The ledger keeps its count per player
/// (SimPlayer.Turn for this turn, SimPlayer.Fight for the fight) under its <see cref="Key"/>: seeded by the adapter from the game's log,
/// then counted forward by the simulator's own events (SimEngine.Record). Read from the game's code by HistoryQueryReader, so a card,
/// relic or power that asks it needs no code of its own.
/// </summary>
public sealed record HistoryQuery(HistoryKind Kind, HistoryScope Scope, HistoryWhose Whose)
{
    public HistoryDetail Details { get; init; }
    /// <summary>The entry's card's type (None: any): a play's card, the card drawn, exhausted, discarded, made.</summary>
    public SimCardType CardType { get; init; }
    /// <summary>The entry's card has this tag (CardTag; null: any).</summary>
    public SimCardTag? CardTag { get; init; }
    /// <summary>PowerReceivedEntry.Power is this power (null: any).</summary>
    public PowerId? Power { get; init; }
    /// <summary>The entry's card is of this class (CardGeneratedEntry.Card is Sadness; null: any).</summary>
    public CardId? Card { get; init; }
    /// <summary>OrbChanneledEntry.Orb is of this kind (None: any).</summary>
    public OrbKind? Orb { get; init; }
    /// <summary>CardAfflictedEntry.Affliction is of this class (Chains of Binding's Bound, decision #891; None: any).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SimAffliction Affliction { get; init; }
    /// <summary>
    /// The entries counted once per card play (DistinctBy(..., e => e.CardPlay): Unmovable's card plays that gained block, beta): the ledger counts a
    /// play's first entry only. Read only where every entry counted has its owner's card play (the play's player's ledger alone counts it).
    /// </summary>
    public bool PerCardPlay { get; init; }
    /// <summary>
    /// The entries of the hook's own card play left out (e.CardPlay != cardPlay: Unmovable's the block it's asked about): its count less what the play
    /// in progress logged (SimState.PlayLogged), as the play's player's ledger has them.
    /// </summary>
    public bool ExceptThisPlay { get; init; }
    /// <summary>
    /// The entries' amounts summed, not the entries counted (Sum(e =&gt; e.Amount): Radiate's stars gained this turn, StarsModifiedEntry.Amount;
    /// decision #673; Helix Drill's energy spent this turn, EnergySpentEntry.Amount, decision #674): each entry adds its own amount (HistoryEvent.Amount),
    /// and one whose amount isn't known makes the count unknown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SumsAmount { get; init; }

    /// <summary>
    /// Its name in the ledger. The plays of the turn a player started or finished, by type or by one tag, keep the names their counts
    /// had before the ledger (SimKeys.Plays: "Started", "Finished:Attack", "Started#Wah"), which replay cases and reports hold.
    /// </summary>
    [JsonIgnore]
    public string Key => Keys.GetOrAdd(this, query => query.Name());

    /// <summary>Each query's name, made once (reading it allocates nothing after); a field on the record would take part in its equality.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<HistoryQuery, string> Keys = new();

    /// <summary>
    /// A last-player-turn query's count of the player turn going on now (its entries so far), under a name of its own in the fight's counts: the
    /// ledger counts it forward, and it becomes the query's own count (<see cref="Key"/>: the last player turn's) as their next turn starts.
    /// </summary>
    [JsonIgnore]
    public string ThisPlayerTurnKey => ThisPlayerTurnKeys.GetOrAdd(this, query => query.Key + "/so far");

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<HistoryQuery, string> ThisPlayerTurnKeys = new();

    /// <summary>
    /// The plays of the turn a player started or finished, all, of a type or of one tag (SimKeys.Plays): counted by SimKeys.CountPlay as each
    /// play starts and finishes, never by SimEngine.Record.
    /// </summary>
    [JsonIgnore]
    public bool IsTurnPlayCount =>
        Kind is HistoryKind.CardPlayStarted or HistoryKind.CardPlayFinished && Scope == HistoryScope.ThisTurn && Whose == HistoryWhose.Owner
        && Details == HistoryDetail.None && Power == null && Card == null && Orb == null && Affliction == SimAffliction.None && !SumsAmount && (CardType == SimCardType.None || CardTag == null);

    private string Name()
    {
        if (IsTurnPlayCount)
        {
            var stage = Kind == HistoryKind.CardPlayStarted ? PlayStage.Started : PlayStage.Finished;
            return CardTag is { } tag ? SimKeys.Plays(stage, tag) : CardType != SimCardType.None ? SimKeys.Plays(stage, CardType) : SimKeys.Plays(stage);
        }
        var parts = new List<string> { "history:" + Kind, Scope switch { HistoryScope.ThisTurn => "turn", HistoryScope.LastPlayerTurn => "last player turn", _ => "fight" }, Whose.ToString() };
        if (Details != HistoryDetail.None) parts.Add(Details.ToString().Replace(", ", "+", StringComparison.Ordinal));
        if (CardType != SimCardType.None) parts.Add("type " + CardType);
        if (CardTag is { } cardTag) parts.Add("tag " + cardTag);
        if (Power is { } power) parts.Add("power " + power.Name);
        if (Card is { } card) parts.Add("card " + card.Name);
        if (Orb is { } orb) parts.Add("orb " + orb);
        if (Affliction != SimAffliction.None) parts.Add("affliction " + Affliction);
        if (PerCardPlay) parts.Add("once per play");
        if (ExceptThisPlay) parts.Add("not this play");
        if (SumsAmount) parts.Add("amount summed");
        return string.Join("/", parts);
    }

    public override string ToString() => Key;
}

/// <summary>
/// Something the simulator did that the game logs (decision #191): an entry's kind, whose it is (a player's id, or Who.YourOsty), and its
/// detail, which each query of the ledger tests (HistoryQuery). Made where the game logs it, just before its After hook.
/// </summary>
public readonly record struct HistoryEvent(HistoryKind Kind, int Whose)
{
    public HistoryDetail Details { get; init; }
    public SimCardType CardType { get; init; }
    public IReadOnlyCollection<SimCardTag>? CardTags { get; init; }
    public PowerId? Power { get; init; }
    public CardId? Card { get; init; }
    public OrbKind? Orb { get; init; }
    /// <summary>The affliction a card was given (CardAfflictedEntry.Affliction, decision #891).</summary>
    public SimAffliction Affliction { get; init; }
    /// <summary>Whether the event's detail is known: an event whose card isn't read can't say whether a query by type or class counts it.</summary>
    public bool CardKnown { get; init; }
    /// <summary>The player whose card play logged it, the play in progress (BlockGainedEntry.CardPlay); null for an entry of no card play.</summary>
    public int? PlayOwner { get; init; }
    /// <summary>
    /// The entry's amount, where it has one (StarsModifiedEntry.Amount: the stars a gain gave, a spend's taken away, decision #673; EnergySpentEntry.Amount:
    /// 1, the simulation spending energy one event at a time, decision #674); null where it isn't known. What a query that sums the amounts adds (HistoryQuery.SumsAmount), and what its e.Amount &gt; 0 tests (AmountAboveZero).
    /// </summary>
    public int? Amount { get; init; }
    /// <summary>
    /// The cards a made card whose class isn't read can be (CardGeneratedEntry of a roll or a pick: decision #682), where its pool is read; null where it
    /// isn't. A question by class, type or tag that every card of it answers the same way is settled for the event (SimCardPool.Passes).
    /// </summary>
    public SimCardPool? Pool { get; init; }

    /// <summary>Whether <paramref name="query"/> counts this event for the player <paramref name="player"/> (whose ledger it is).</summary>
    public bool CountsFor(HistoryQuery query, int player)
    {
        var details = Amount > 0 ? Details | HistoryDetail.AmountAboveZero : Details;
        if (query.Kind != Kind || (query.Details & ~details) != 0) return false;
        var whose = query.Whose switch
        {
            HistoryWhose.Anyone => true,
            HistoryWhose.Owner => Whose == player,
            HistoryWhose.OwnersPlay => PlayOwner == player,
            _ => Whose == Who.OstyOf(player),
        };
        if (!whose) return false;
        // A card not read whose pool settles the question: what its pool's cards all answer.
        if (!CardKnown && TestsCard(query) && Pool is { } pool) return pool.Passes(query) == true;
        if (query.CardType != SimCardType.None && CardType != query.CardType) return false;
        if (query.CardTag is { } tag && CardTags?.Contains(tag) != true) return false;
        if (query.Power is { } power && Power != power) return false;
        if (query.Card is { } card && Card != card) return false;
        if (query.Orb is { } orb && Orb != orb) return false;
        if (query.Affliction != SimAffliction.None && Affliction != query.Affliction) return false;
        return true;
    }

    /// <summary>
    /// A query that tests a detail this event can't say (its card wasn't read, and its pool, where read, doesn't settle it: decision #682; its amount,
    /// where the query sums it or tests it: decision #673): whether it counts, or what it adds, isn't known.
    /// </summary>
    public bool Unknown(HistoryQuery query) =>
        !CardKnown && TestsCard(query) && Pool?.Passes(query) == null
        || Amount == null && (query.SumsAmount || (query.Details & HistoryDetail.AmountAboveZero) != 0);

    /// <summary>The query tests the entry's card: its type, a tag or its class.</summary>
    private static bool TestsCard(HistoryQuery query) => query.CardType != SimCardType.None || query.CardTag != null || query.Card != null;

    /// <summary>The query without the tests <see cref="Unknown"/> can't answer: whether the event would count for it otherwise.</summary>
    public static HistoryQuery WithoutUnknownTests(HistoryQuery query) =>
        query with { CardType = SimCardType.None, CardTag = null, Card = null, Details = query.Details & ~HistoryDetail.AmountAboveZero };
}
