using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The history ledger's seed (decision #191): which questions to the game's log of the fight this board's cards, relics and powers ask
/// (read from their code: ProgramReader.HistoryQueries, translated by HistoryQueryReader), and each player's count of each from the
/// game's log, taken once, in the snapshot the rest of the start state is read in. The simulator counts forward from there; it never
/// reads the game's log while it runs.
/// </summary>
internal static class HistoryLedger
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<HistoryQuery>> Cache = new();

    /// <summary>The questions a model type's code asks that the ledger counts (its reviewed gaps left out: HistoryQueryReader.GapKinds).</summary>
    internal static IReadOnlyList<HistoryQuery> QueriesOf(Type type) => Cache.GetOrAdd(type, owner =>
    {
        try
        {
            return ProgramReader.HistoryQueries(owner, RuntimeCode.Read)
                .SelectMany(found => HistoryQueryReader.Read((QueryValue)found.Query).Counted)
                .Where(query => !query.IsTurnPlayCount).Distinct().ToList();
        }
        catch
        {
            return Array.Empty<HistoryQuery>();
        }
    });

    /// <summary>
    /// The questions the fight's models ask: every player's cards (every pile), the powers their cards apply and the cards they make, every
    /// creature's powers, every player's relics.
    /// </summary>
    internal static IReadOnlyList<HistoryQuery> QueriesFor(ICombatState combat)
    {
        var types = new HashSet<Type>();
        foreach (var player in combat.Players)
        {
            foreach (var card in player.PlayerCombatState?.AllCards ?? Enumerable.Empty<CardModel>())
            {
                if (!types.Add(card.GetType())) continue;
                foreach (var step in CardPrograms.Of(card.GetType()).All())
                {
                    var made = step switch
                    {
                        CommandStep { Command: { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [var power] } } => "MegaCrit.Sts2.Core.Models.Powers." + power,
                        CreateStep create => "MegaCrit.Sts2.Core.Models.Cards." + create.Card,
                        _ => null,
                    };
                    if (made != null && typeof(CardModel).Assembly.GetType(made) is { } madeType) types.Add(madeType);
                }
            }
            foreach (var relic in player.Relics) types.Add(relic.GetType());
        }
        foreach (var creature in combat.Creatures)
            foreach (var power in creature.Powers)
                types.Add(power.GetType());
        var queries = new List<HistoryQuery>();
        foreach (var type in types)
            foreach (var query in QueriesOf(type))
                if (!queries.Contains(query)) queries.Add(query);
        return queries;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyDictionary<string, ProgramValue>> Multipliers = new();

    /// <summary>
    /// A card's calculated value whose multiplier is a count of the fight's log the ledger counts (Finisher's CalculatedHits: Attacks finished
    /// this turn; Murder's CalculatedDamage: cards drawn): its question, what each entry adds (its extra value, times the multiplier's own
    /// factor), and the count now, for its owner. Null for any other value.
    /// </summary>
    internal static LoggedAmount? LoggedOf(CardModel card, string name, ICombatState combat)
    {
        try
        {
            if (!card.DynamicVars.TryGetValue(name, out var dynamicVar) || dynamicVar is not MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar calculated || card.Owner is not { } owner) return null;
            var multipliers = Multipliers.GetOrAdd(card.GetType(), type => ProgramReader.CalculatedMultipliers(type, RuntimeCode.Read));
            if (!multipliers.TryGetValue(name, out var multiplier) || Linear(multiplier) is not var (questions, factor)) return null;
            var terms = new List<LoggedTerm>();
            foreach (var (question, any) in questions)
            {
                // A question asked with Any is read as one: whether it has any entry (Read's AsksAny); a count asked of an Any isn't read.
                if (HistoryQueryReader.Read(question) is not { Query: { } query } reading || reading.AsksAny != any) return null;
                terms.Add(new LoggedTerm(query, any));
            }
            if (ExtraOf(calculated) is not { } extra) return null;
            var turn = NamedCounts.Empty;
            var fight = Seed(terms.Select(term => term.Query).Distinct().ToList(), owner, combat, ref turn);
            var atStart = terms.Sum(term => (term.Query.Scope == HistoryScope.ThisTurn ? turn : fight)[term.Query.Key] is var count && term.Any ? Math.Min(count, 1) : count);
            return new LoggedAmount(terms[0].Query, extra * factor, atStart) { Any = terms[0].Any, Also = terms.Count > 1 ? terms.Skip(1).ToList() : null };
        }
        catch
        {
            return null;
        }
    }

    private static readonly System.Reflection.MethodInfo? GetExtraVar = typeof(MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar)
        .GetMethod("GetExtraVar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>
    /// What each one of a calculated value's multiplier adds, as the game's Calculate reads it (CalculatedVar.GetExtraVar's BaseValue: a damage
    /// value's ExtraDamage, a block or hit count's CalculationExtra); null where it can't be read.
    /// </summary>
    internal static decimal? ExtraOf(MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar calculated)
    {
        try { return GetExtraVar?.Invoke(calculated, null) is MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVar extra ? extra.BaseValue : null; }
        catch { return null; }
    }

    /// <summary>
    /// A multiplier that is a count of the log (Count(...)), plus a constant (1 + Count(...): Rattle, Tear Asunder): the count and its factor. Or a sum of
    /// such questions, each a count or whether one has any entry (Any(...) taken as 1 or 0: MelodyCmd.MelodiesThisTurn's PlayedWahThisTurn ? 1 : 0 for
    /// each melody, read through as Any(...) &gt; 0, decision #671), with a constant: the questions, each with whether it's asked with Any.
    /// </summary>
    private static (List<(QueryValue Code, bool Any)> Questions, decimal Factor)? Linear(ProgramValue value)
    {
        var questions = new List<(QueryValue Code, bool Any)>();
        return Terms(value, questions) && questions.Count > 0 ? (questions, 1m) : null;
    }

    /// <summary>A sum's terms: a count of the log, an Any of it compared above 0 (1 when it has any), or a constant; false for anything else.</summary>
    private static bool Terms(ProgramValue value, List<(QueryValue Code, bool Any)> questions)
    {
        switch (value)
        {
            case ConstantValue:
                return true;
            // A sum kept in a local as it adds up (MelodiesThisTurn's num += ...).
            case StoredValue stored:
                return Terms(stored.Value, questions);
            case QueryValue { Type: "Enumerable", Name: "Count" } count when ProgramReader.ReadsHistory(count):
                questions.Add((count, false));
                return true;
            // A sum of the entries' amounts (decision #673: Radiate's stars gained this turn), the ledger summing them (HistoryQuery.SumsAmount).
            case QueryValue { Type: "Enumerable", Name: "Sum" } sum when ProgramReader.ReadsHistory(sum):
                questions.Add((sum, false));
                return true;
            case CompareValue { Op: Comparison.Greater, Left: QueryValue { Type: "Enumerable", Name: "Any" } any, Right: ConstantValue { Value: 0 } } when ProgramReader.ReadsHistory(any):
                questions.Add((any, true));
                return true;
            case ArithmeticValue { Op: "add", Left: var left, Right: var right }:
                return Terms(left, questions) && Terms(right, questions);
            default:
                return false;
        }
    }

    /// <summary>A player's counts of the questions, from the game's log now: this turn's into <paramref name="turn"/>, the fight's returned.</summary>
    internal static NamedCounts Seed(IReadOnlyList<HistoryQuery> queries, Player player, ICombatState combat, ref NamedCounts turn)
    {
        var fight = NamedCounts.Empty;
        if (queries.Count == 0) return fight;
        CombatHistory history;
        try { history = CombatManager.Instance.History; }
        catch { return fight; }
        foreach (var query in queries)
        {
            var count = 0;
            // Counted once per card play (DistinctBy(e => e.CardPlay)); a question leaving the hook's play out leaves none out here, as no play of the
            // simulation's is under way when the board is read.
            HashSet<CardPlay>? plays = query.PerCardPlay ? new() : null;
            foreach (var entry in history.Entries)
                if (Counts(query, entry, player, combat) && (plays == null || PlayOf(entry) is { } play && plays.Add(play))) count += query.SumsAmount ? AmountOf(entry) ?? 0 : 1;
            if (query.Scope == HistoryScope.ThisTurn) turn = turn.With(query.Key, count);
            else fight = fight.With(query.Key, count);
            // A last-player-turn query also counts the player turn going on (the entries of the player's turn number now), which the simulator
            // counts forward and which becomes the query's count as their next turn starts (SimEngine.PlayerTurnCountsMoveOn).
            if (query.Scope == HistoryScope.LastPlayerTurn)
            {
                var soFar = 0;
                HashSet<CardPlay>? playsSoFar = query.PerCardPlay ? new() : null;
                var whole = query with { Scope = HistoryScope.ThisFight };
                foreach (var entry in history.Entries)
                    if (Counts(whole, entry, player, combat) && OfPlayerTurn(entry, player, player.PlayerCombatState?.TurnNumber) && (playsSoFar == null || PlayOf(entry) is { } play && playsSoFar.Add(play))) soFar += whole.SumsAmount ? AmountOf(entry) ?? 0 : 1;
                fight = fight.With(query.ThisPlayerTurnKey, soFar);
            }
        }
        return fight;
    }

    /// <summary>The player's turn number when the entry was logged (CombatHistoryEntry._playerTurnNumbers, which HappenedLastPlayerTurn reads) is this one.</summary>
    private static bool OfPlayerTurn(CombatHistoryEntry entry, Player player, int? turnNumber) =>
        turnNumber is { } number && PlayerTurnNumbers?.GetValue(entry) is Dictionary<ulong, int> numbers && numbers.TryGetValue(player.NetId, out var logged) && logged == number;

    private static readonly System.Reflection.FieldInfo? PlayerTurnNumbers =
        typeof(CombatHistoryEntry).GetField("_playerTurnNumbers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>
    /// Whether <paramref name="query"/> counts the entry for <paramref name="player"/>: the game's own test of each entry, written once per
    /// test kind (whose it is, when, its detail), held to the code's own question by the catalog's seed test (HistorySeedTests).
    /// </summary>
    internal static bool Counts(HistoryQuery query, CombatHistoryEntry entry, Player player, ICombatState combat)
    {
        if (KindOf(entry) != query.Kind) return false;
        if (query.Scope == HistoryScope.ThisTurn && !entry.HappenedThisTurn(combat)) return false;
        if (query.Scope == HistoryScope.LastPlayerTurn && !entry.HappenedLastPlayerTurn(player)) return false;
        switch (query.Whose)
        {
            case HistoryWhose.Owner when !OwnersEntry(entry, player):
            case HistoryWhose.OwnersOsty when player.Osty == null || entry.Actor != player.Osty:
            case HistoryWhose.OwnersPlay when PlayOf(entry)?.Player != player:
                return false;
        }
        var play = entry switch { CardPlayStartedEntry started => started.CardPlay, CardPlayFinishedEntry finished => finished.CardPlay, _ => null };
        var details = query.Details;
        if (details.HasFlag(HistoryDetail.CardOrMove) && !(entry is BlockGainedEntry block && block.Props.IsCardOrMonsterMove())) return false;
        if (details.HasFlag(HistoryDetail.FirstInSeries) && play?.IsFirstInSeries != true) return false;
        if (details.HasFlag(HistoryDetail.NotAutoPlay) && play?.IsAutoPlay != false) return false;
        if (details.HasFlag(HistoryDetail.ZeroEnergy) && play?.Resources.EnergyValue != 0) return false;
        if (details.HasFlag(HistoryDetail.Ethereal) && entry is not CardPlayFinishedEntry { WasEthereal: true }) return false;
        if (details.HasFlag(HistoryDetail.NotHandDraw) && entry is not CardDrawnEntry { FromHandDraw: false }) return false;
        if (details.HasFlag(HistoryDetail.Unblocked) && entry is not DamageReceivedEntry { Result.UnblockedDamage: > 0 }) return false;
        if (details.HasFlag(HistoryDetail.NotFullyBlocked) && entry is not DamageReceivedEntry { Result.WasFullyBlocked: false }) return false;
        if (details.HasFlag(HistoryDetail.PoweredAttack) && !(entry is DamageReceivedEntry damage && damage.Result.Props.IsPoweredAttack())) return false;
        if (details.HasFlag(HistoryDetail.AmountAboveZero) && !(AmountOf(entry) > 0)) return false;
        var card = play?.Card ?? entry switch
        {
            CardDrawnEntry drawn => drawn.Card,
            CardExhaustedEntry exhausted => exhausted.Card,
            CardDiscardedEntry discarded => discarded.Card,
            CardGeneratedEntry generated => generated.Card,
            _ => null,
        };
        if (query.CardType != SimCardType.None && (card == null || SimReaders.TypeOf(card) != query.CardType)) return false;
        if (query.CardTag is { } tag && (card == null || !SimReaders.TagsOf(card).Contains(tag))) return false;
        if (query.Card is { } cardClass && (card == null || !IsA(card.GetType(), cardClass.Name))) return false;
        if (query.Power is { } power && !(entry is PowerReceivedEntry received && IsA(received.Power.GetType(), power.Name))) return false;
        if (query.Orb is { } orb && !(entry is OrbChanneledEntry channeled && SimAdapter.KindOf(channeled.Orb) == orb)) return false;
        return true;
    }

    /// <summary>The entry is the player's, as its kind's own creature or player says (the play's player, who made the card, who applied it...).</summary>
    private static bool OwnersEntry(CombatHistoryEntry entry, Player player) => entry switch
    {
        CardPlayStartedEntry started => started.CardPlay.Player == player,
        CardPlayFinishedEntry finished => finished.CardPlay.Player == player,
        CardGeneratedEntry generated => generated.Creator == player,
        PowerReceivedEntry received => received.Applier == player.Creature,
        _ => entry.Actor == player.Creature,
    };

    /// <summary>An entry's amount, for a query that sums or tests it (decision #673: StarsModifiedEntry.Amount, the stars changed), or null.</summary>
    private static int? AmountOf(CombatHistoryEntry entry) => entry is StarsModifiedEntry stars ? stars.Amount : null;

    /// <summary>The card play an entry is of (a play's started and finished entries, a block gain's CardPlay), or null.</summary>
    private static CardPlay? PlayOf(CombatHistoryEntry entry) => entry switch
    {
        CardPlayStartedEntry started => started.CardPlay,
        CardPlayFinishedEntry finished => finished.CardPlay,
        BlockGainedEntry block => block.CardPlay,
        _ => null,
    };

    private static bool IsA(Type type, string className)
    {
        for (var current = type; current != null; current = current.BaseType)
            if (current.Name == className) return true;
        return false;
    }

    /// <summary>An entry's kind, by its class (CardExhaustedEntry: CardExhausted), worked out once per class.</summary>
    private static HistoryKind? KindOf(CombatHistoryEntry entry) => Kinds.GetOrAdd(entry.GetType(), type =>
        type.Name.EndsWith("Entry", StringComparison.Ordinal) && Enum.TryParse<HistoryKind>(type.Name[..^"Entry".Length], out var kind) ? kind : null);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, HistoryKind?> Kinds = new();
}
