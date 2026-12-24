using SpireQoL.Sim;

namespace SpireQoL.Procs.Programs;

/// <summary>What a question to the game's log of the fight is, for the simulator (HistoryQueryReader.Read).</summary>
/// <param name="Code">The question as the code asks it (its last Enumerable call: Count, Any...).</param>
public sealed record HistoryReading(QueryValue Code)
{
    /// <summary>The query the history ledger counts (decision #191); null for a gap, or for a question that's a sum of several (<see cref="Sum"/>).</summary>
    public HistoryQuery? Query { get; init; }

    /// <summary>
    /// The queries whose counts sum to its answer, where its code tests a card's type among several (the compiler's (uint)(type - 1) &lt;= 1u:
    /// an Attack or a Skill, a query each: Nostalgia's); null for any other.
    /// </summary>
    public IReadOnlyList<HistoryQuery>? Sum { get; init; }

    /// <summary>Every query the ledger counts for it: its one, each part of its sum, or the plays it asks the last of (whether there's one: LastOf).</summary>
    public IEnumerable<HistoryQuery> Counted => (Query ?? LastOf) is { } query ? new[] { query } : Sum ?? (IEnumerable<HistoryQuery>)Array.Empty<HistoryQuery>();

    /// <summary>It asks whether there's any (Any): its count is above 0. Otherwise it's the count (Count).</summary>
    public bool AsksAny { get; init; }

    /// <summary>The kind of gap (HistoryQueryReader.GapKinds), when it isn't a query the ledger counts; null otherwise.</summary>
    public string? Gap { get; init; }

    /// <summary>
    /// The plays whose last one it asks for (LastOrDefault: History Course's of its owner's last turn's Attacks, decision #910), where every test of it is read;
    /// null for any other. Which play it is isn't a count (Gap): what replays its card asks it (AutoPlayLastPlayedStep); that there's one is.
    /// </summary>
    public HistoryQuery? LastOf { get; init; }

    /// <summary>What it tests that the ledger doesn't (a gap's detail).</summary>
    public string Why { get; init; } = "";
}

/// <summary>
/// The game's log of the fight as the code asks it (decision #191: the history ledger). Every question a card, relic or power asks of
/// CombatManager.Instance.History is an entry kind (CardPlaysStarted, OfType&lt;CardExhaustedEntry&gt;...), the code's own tests of each
/// entry (its lambda: HappenedThisTurn, whose it is, the card's type or tag, the power's class, the detail flags), then Count or Any.
/// Each is translated here, once, for every model that asks it (never per card): a HistoryQuery the ledger counts, or a gap of a reviewed
/// kind (GapKinds), each saying what reads it instead. A test of a shape this doesn't know is a gap of no reviewed kind, and the catalog
/// scan (HistoryScanTests) fails on it.
/// </summary>
public static class HistoryQueryReader
{
    /// <summary>The kinds of question the ledger doesn't count, and what reads them instead (reviewed).</summary>
    public static readonly IReadOnlyDictionary<string, string> GapKinds = new Dictionary<string, string>
    {
        ["this card's plays"] = "a test of the card itself (e.CardPlay.Card == this): Fetch's is SimCounted.CardPlaysFinished (this card's plays before the card play, then each play of a replay); Helix Drill's own play in progress (LastOrDefault of its plays started this turn) is read with the energy sum it lowers, as the play in progress's own energy (LoggedAmount.LessOwnPlay, decision #674); Bolas's, Bounce's and Thrumming Hatchet's plays last turn are asked as their owner's next turn starts, each hook reviewed in the CoverageLedger",
        ["one card play"] = "a test of one card play (e.CardPlay == cardPlay or !=) other than a block gain's leaving the hook's play out (Unmovable's, read: HistoryQuery.ExceptThisPlay): Helix Drill's test that its own play hasn't finished is read with the energy sum it lowers (LoggedAmount.LessOwnPlay, decision #674)",
        ["the target's"] = "the damage the card's target took (e.Receiver == target: Gang Up, Beat Into Shape): a calculated value on the target, worked out by the adapter for each target before the play",
        ["not a count"] = "a value that isn't a count of entries (a Sum of an amount the simulation doesn't log, a Count of energy spends, LastOrDefault: Helix Drill's own play, History Course's card; a sum of the stars changed is read, decision #673, and of the energy spent, decision #674): read before the play",
    };

    /// <summary>The kinds of entry, by their class name.</summary>
    private static readonly Dictionary<string, HistoryKind> EntryKinds = Enum.GetValues<HistoryKind>().ToDictionary(kind => kind + "Entry");

    /// <summary>
    /// The question <paramref name="code"/> asks (an Enumerable query over the log), translated. <paramref name="enumName"/>: an enum's
    /// member name by its type and value, from the code's own branch (CardType, CardTag); null: the loaded game's.
    /// </summary>
    public static HistoryReading Read(QueryValue code, Func<string, long, string?>? enumName = null) => Read(code, enumName ?? LoadedEnumName, summed: false);

    /// <summary>Read; <paramref name="summed"/>: the entries a Sum adds up, read as their count (their amounts are what it asks, not how many).</summary>
    private static HistoryReading Read(QueryValue code, Func<string, long, string?> enumName, bool summed)
    {
        HistoryReading Gap(string kind, string why) => new(code) { Gap = kind, Why = why };
        // The entries' amounts summed (decision #673: Radiate's Sum(Where(OfType<StarsModifiedEntry>(...), its tests), e => e.Amount)): the entries the
        // Where counts, each adding its amount (HistoryQuery.SumsAmount), for an entry kind whose amount the simulation logs.
        if (code.Name == "Sum")
        {
            if (code.Arguments is not [var summedEntries, LambdaValue { Body.Terms: [[{ Holds: true, Test: var selected }]] } selector]
                || Unstored(selected) is not QueryValue amountOf || PathOf(amountOf, selector.Parameter) is not ["Amount"])
                return Gap("not a count", "a sum of " + code);
            var counted = summedEntries is QueryValue { Name: "Where", Arguments: [var entries, LambdaValue entryTest] }
                ? Read(code with { Name = "Count", Arguments = new ProgramValue[] { entries, entryTest } }, enumName, summed: true)
                : Read(code with { Name = "Count", Arguments = new ProgramValue[] { summedEntries } }, enumName, summed: true);
            if (counted.Query is not { } countedQuery) return counted.Gap != null ? counted with { Code = code } : Gap("not a count", "a sum of several: " + code);
            return countedQuery.Kind is not (HistoryKind.StarsModified or HistoryKind.EnergySpent) ? Gap("not a count", $"a sum of an amount the simulation doesn't log ({countedQuery.Kind}): {code}")
                : new HistoryReading(code) { Query = countedQuery with { SumsAmount = true } };
        }
        // The last entry (decision #910): the entries it's the last of, as their count is read.
        if (code.Name == "LastOrDefault")
            return Read(code with { Name = "Count" }, enumName, summed) is { Query: { Kind: HistoryKind.CardPlayFinished } plays }
                ? new HistoryReading(code) { Gap = "not a count", Why = code.Name, LastOf = plays } : Gap("not a count", code.Name);
        if (code.Name is not ("Count" or "Any")) return Gap("not a count", code.Name);
        // The energy spends counted (not summed): the simulation spends energy one event at a time (decision #674), so it has no count of the game's entries,
        // one per card's spend. Whether there's any is the same either way.
        if (code.Name == "Count" && !summed && Source(code.Arguments.Count > 0 ? code.Arguments[0] : NullValue.Instance) == HistoryKind.EnergySpent)
            return Gap("not a count", "a count of energy spends, which the simulation logs one energy at a time: " + code);
        if (code.Arguments.Count == 0) return Gap("unknown", "no source");
        // Entries counted once per card play (Unmovable on beta: DistinctBy(Where(the entries, its tests), e => e.CardPlay)): the Where's question, each
        // card play's first entry counted (HistoryQuery.PerCardPlay), where every entry it counts is of its owner's card play (HistoryWhose.OwnersPlay).
        if (code.Arguments[0] is QueryValue { Name: "DistinctBy", Arguments: [QueryValue { Name: "Where", Arguments: [var source, LambdaValue test] } kept, LambdaValue distinctBy] }
            && Source(kept.Arguments[0]) != null && distinctBy.Body.Literals.Any(literal => literal.Test.Parts().Any(part => part is QueryValue { Name: "CardPlay" })))
        {
            var inner = Read(code with { Arguments = new ProgramValue[] { source, test } }, enumName, summed);
            var keys = distinctBy.Body.Literals.ToList();
            if (keys is not [{ Holds: true, Test: QueryValue keyed }] || PathOf(keyed, distinctBy.Parameter) is not ["CardPlay"] || inner.Query is not { Whose: HistoryWhose.OwnersPlay } byPlays)
                return Gap("unknown", "entries counted once per card play, not of its owner's card plays: " + code);
            return inner with { Query = byPlays with { PerCardPlay = true } };
        }
        if (Source(code.Arguments[0]) is not { } kind) return Gap("unknown", "source " + code.Arguments[0]);
        var lambda = code.Arguments.Count > 1 ? code.Arguments[1] as LambdaValue : null;
        if (code.Arguments.Count > 1 && lambda == null) return Gap("unknown", "a predicate that isn't a lambda");
        var query = new HistoryQuery(kind, HistoryScope.ThisFight, HistoryWhose.Anyone);
        List<SimCardType>? types = null;
        if (lambda != null)
        {
            if (lambda.Body.Terms.Count != 1) return Gap("more than one way", lambda.ToString()); // no question asks this today (GapKinds: the scan fails a new one)
            // Every test read; a reviewed kind of gap is named before an unknown test (Bolas: this card's plays, whatever else it tests).
            string? unknown = null;
            foreach (var literal in Flattened(lambda.Body.Terms[0]))
            {
                // The card's type among several (the compiler's range test): a query of each, summed.
                if (TypeRange(literal, lambda.Parameter, enumName) is var (range, rangeGap))
                {
                    if (rangeGap != null) unknown ??= rangeGap;
                    else if (types != null || query.CardType != SimCardType.None) unknown ??= "a card's type tested twice: " + literal;
                    else types = range;
                    continue;
                }
                var (next, gap, why) = Test(query, literal, lambda.Parameter, enumName);
                if (gap == "unknown") unknown ??= why;
                else if (gap != null) return Gap(gap, why);
                else query = next;
            }
            if (unknown != null) return Gap("unknown", unknown);
        }
        // A block gain is counted of its owner's card play only: the simulation logs a card play's block steps (SimEngine.BlockOnce), none other.
        if (query.Kind == HistoryKind.BlockGained && query.Whose != HistoryWhose.OwnersPlay) return Gap("unknown", "a block gain not asked of its owner's card play: " + code);
        if (types != null)
        {
            if (query.CardType != SimCardType.None) return Gap("unknown", "a card's type tested twice");
            return types.Count == 1 ? new HistoryReading(code) { Query = query with { CardType = types[0] }, AsksAny = code.Name == "Any" }
                : new HistoryReading(code) { Sum = types.Select(type => query with { CardType = type }).ToList(), AsksAny = code.Name == "Any" };
        }
        return new HistoryReading(code) { Query = query, AsksAny = code.Name == "Any" };
    }

    /// <summary>
    /// A term's tests with each true-or-false the code worked out on several ways (a flag set on an if: Nostalgia's `flag2 = flag; if (flag2) flag2 =
    /// (uint)(type - 1) &lt;= 1u`) that holds on one way only, once the ways that can't hold are left out (a test and its own negation, by its branch or as it reads: `flag and
    /// not flag`), read as that way's tests. Any other stays as it is (a gap of more than one way).
    /// </summary>
    private static IEnumerable<ConditionLiteral> Flattened(IReadOnlyList<ConditionLiteral> term)
    {
        foreach (var literal in term)
        {
            if (literal is { Holds: true, Test: ConditionValue flag }
                && flag.Condition.Terms.Where(way => !way.Any(test => way.Any(other => other.Holds != test.Holds && (other.At == test.At || other.Test.ToString() == test.Test.ToString())))).ToList() is [var only])
            {
                // Each test as the flag kept it (a local it was stored in: `bool flag = e.HappenedThisTurn(...)`), read as the test itself.
                foreach (var inner in Flattened(only)) yield return inner with { Test = Unstored(inner.Test) };
            }
            else yield return literal;
        }
    }

    /// <summary>A value with the locals it was kept in left out (a flag stored, then stored again as it's tested).</summary>
    private static ProgramValue Unstored(ProgramValue value) => value is StoredValue stored ? Unstored(stored.Value) : value;

    /// <summary>
    /// The compiler's range test of the entry's card's type ((uint)(e.CardPlay.Card.Type - 1) &lt;= 1u: an Attack or a Skill): the types it holds for,
    /// each a game value from the one subtracted to it plus the bound, by name on the code's branch; a gap where one isn't a type the simulator
    /// knows. Null for any other test.
    /// </summary>
    private static (List<SimCardType> Types, string? Gap)? TypeRange(ConditionLiteral literal, string entry, Func<string, long, string?> enumName)
    {
        if (literal.Test is not CompareValue { Unsigned: true, Operator: var comparison, Left: ArithmeticValue { Operator: "sub", Left: var typeValue, Right: ConstantValue low }, Right: ConstantValue span }
            || Unstored(typeValue) is not QueryValue typeOf
            || PathOf(typeOf, entry) is not (["CardPlay", "Card", "Type"] or ["Card", "Type"]))
            return null;
        // Held, <= is the range; not held, > is (the other way round, the types outside it: a gap).
        if ((comparison == Comparison.LessOrEqual) != literal.Holds || comparison is not (Comparison.LessOrEqual or Comparison.Greater) || span.Value is < 0 or > 7) return (new List<SimCardType>(), "a card's type outside a range: " + literal);
        var types = new List<SimCardType>();
        for (var value = low.Value; value <= low.Value + span.Value; value++)
        {
            if (enumName("CardType", value) is not { } name || !EnumNames.TryParse<SimCardType>(name, out var type)) return (types, "a card type " + value);
            types.Add(type);
        }
        return (types, null);
    }

    /// <summary>The entries the source names: CardPlaysStarted, CardPlaysFinished, or Entries.OfType&lt;XEntry&gt;.</summary>
    private static HistoryKind? Source(ProgramValue source) => source switch
    {
        QueryValue { Name: "CardPlaysStarted" } plays when ProgramReader.ReadsHistory(plays) => HistoryKind.CardPlayStarted,
        QueryValue { Name: "CardPlaysFinished" } plays when ProgramReader.ReadsHistory(plays) => HistoryKind.CardPlayFinished,
        QueryValue { Name: "OfType", GenericArguments: [var entry], Arguments: [QueryValue { Name: "Entries" } entries] } when ProgramReader.ReadsHistory(entries)
            => EntryKinds.TryGetValue(entry, out var kind) ? kind : null,
        _ => null,
    };

    /// <summary>One test of the lambda's, on the query so far: the query with it, or the gap it makes.</summary>
    private static (HistoryQuery Query, string? Gap, string Why) Test(HistoryQuery query, ConditionLiteral literal, string entry, Func<string, long, string?> enumName)
    {
        (HistoryQuery, string?, string) Unknown() => (query, "unknown", literal.ToString());
        (HistoryQuery, string?, string) With(HistoryQuery changed) => (changed, null, "");
        var test = literal.Test;
        // A true-or-false the code worked out on several ways that holds on more than one (Flattened reads one that holds on one way: Nostalgia's):
        // more than one way, a kind no question asks today (GapKinds: the scan fails a new one, to review).
        if (test is ConditionValue) return (query, "more than one way", literal.ToString());
        // A true-or-false compared with 0 (e.CardPlay.IsAutoPlay == 0): the test, the other way.
        if (test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Right: ConstantValue { Value: 0 }, Left: QueryValue { ValueType: "Boolean" } flag })
            return Test(query, literal with { Test = flag, Holds = literal.Holds != (((CompareValue)test).Operator == Comparison.Equal) }, entry, enumName);
        // A class test as a true-or-false (e.Power is DoomPower): the same as is T != null.
        if (test is QueryValue { Name: "is" } isTest && literal.Holds) test = new CompareValue(Comparison.NotEqual, isTest, NullValue.Instance);
        // A comparison that doesn't hold is the opposite one that does (the compiler's !(a == b)).
        if (!literal.Holds && test is CompareValue negated) return Test(query, literal with { Test = negated with { Operator = CompareValue.Negated(negated.Operator) }, Holds = true }, entry, enumName);
        var path = test is QueryValue tested ? PathOf(tested, entry) : null;
        // When it happened.
        if (path is ["HappenedThisTurn"] && literal.Holds) return With(query with { Scope = HistoryScope.ThisTurn });
        // Its owner's last player turn (e.HappenedLastPlayerTurn(base.Owner): Emotion Chip's), the turn before the one they're on (decision #590).
        if (path is ["HappenedLastPlayerTurn"] && literal.Holds && test is QueryValue { Arguments: [var turnOf] } && OwnerOf(turnOf) == HistoryWhose.Owner && query.Scope == HistoryScope.ThisFight)
            return With(query with { Scope = HistoryScope.LastPlayerTurn });
        // A test that part of the entry is there (e.CardPlay, e.Dealer: not null): it holds when a later test of it does.
        if (path is { Count: > 0 } && literal.Holds && test is QueryValue { ValueType: not ("Boolean" or "Int32" or "Int64" or "Decimal" or "Single" or "Double") }) return With(query);
        // A true-or-false of the entry: the detail flags.
        if (path is ["CardPlay", "IsFirstInSeries"] && literal.Holds) return With(query with { Details = query.Details | HistoryDetail.FirstInSeries });
        if (path is ["WasEthereal"] && literal.Holds) return With(query with { Details = query.Details | HistoryDetail.Ethereal });
        if (path is ["CardPlay", "IsAutoPlay"] && !literal.Holds) return With(query with { Details = query.Details | HistoryDetail.NotAutoPlay });
        if (path is ["CardPlay", "Card", "IsDupe"] && !literal.Holds) return With(query with { Details = query.Details | HistoryDetail.NotACopy });
        if (path is ["FromHandDraw"] && !literal.Holds) return With(query with { Details = query.Details | HistoryDetail.NotHandDraw });
        if (path is ["Result", "WasFullyBlocked"] && !literal.Holds) return With(query with { Details = query.Details | HistoryDetail.NotFullyBlocked });
        if (path is ["CardPlay", "Resources", "EnergyValue"] && !literal.Holds) return With(query with { Details = query.Details | HistoryDetail.ZeroEnergy });
        if (test is QueryValue { Name: "IsPoweredAttack", Arguments: [QueryValue props] } && PathOf(props, entry) is ["Result", "Props"] && literal.Holds)
            return With(query with { Details = query.Details | HistoryDetail.PoweredAttack });
        if (test is QueryValue { Name: "IsCardOrMonsterMove", Arguments: [QueryValue blockProps] } && PathOf(blockProps, entry) is ["Props"] && query.Kind == HistoryKind.BlockGained && literal.Holds)
            return With(query with { Details = query.Details | HistoryDetail.CardOrMove });
        // A card's tag (e.CardPlay.Card.Tags.Contains(CardTag.Shiv)).
        if (test is QueryValue { Name: "Contains", Arguments: [QueryValue tags, ConstantValue tag] } && PathOf(tags, entry) is ["CardPlay", "Card", "Tags"] or ["Card", "Tags"] && literal.Holds)
            return enumName("CardTag", tag.Value) is { } tagName && EnumNames.TryParse<SimCardTag>(tagName, out var simTag) && query.CardTag == null
                ? With(query with { CardTag = simTag }) : Unknown();
        if (test is not CompareValue compare || !literal.Holds) return Unknown();
        var left = compare.Left is QueryValue leftQuery ? PathOf(leftQuery, entry) : null;
        // x is T != null: the class of the entry's power, card or orb.
        if (compare is { Operator: Comparison.NotEqual, Right: NullValue, Left: QueryValue { Name: "is", Of: QueryValue isOf } classTest } && PathOf(isOf, entry) is { } classOf)
        {
            switch (classOf)
            {
                case ["Power"]: return With(query with { Power = PowerId.Of(classTest.Type) });
                case ["Card"]: return With(query with { Card = CardId.Of(classTest.Type) });
                case ["Orb"]: return EnumNames.TryParse<OrbKind>(classTest.Type.Replace("Orb", "", StringComparison.Ordinal), out var orb) ? With(query with { Orb = orb }) : Unknown();
                case ["Affliction"]: return EnumNames.TryParse<SimAffliction>(classTest.Type, out var affliction) && affliction is not (SimAffliction.None or SimAffliction.Other)
                    ? With(query with { Affliction = affliction }) : Unknown();
            }
            return Unknown();
        }
        // A null test of part of the entry that a later test reads (e.CardPlay != null before e.CardPlay.Player): it holds when that does.
        if (compare is { Operator: Comparison.NotEqual, Right: NullValue } && left != null && left.Count > 0) return With(query);
        if (left is null) return Unknown();
        switch (compare.Operator, left)
        {
            case (Comparison.Equal, ["CardPlay", "Card", "Type"] or ["Card", "Type"]):
                return compare.Right is ConstantValue type && enumName("CardType", type.Value) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var simType)
                    ? With(query with { CardType = simType }) : Unknown();
            case (Comparison.Greater, ["Result", "UnblockedDamage"]) when compare.Right is ConstantValue { Value: 0 }:
                return With(query with { Details = query.Details | HistoryDetail.Unblocked });
            // A stars change that's a gain (StarsModifiedEntry: e.Amount > 0, Radiate's; decision #673), the simulation logging each one's amount.
            case (Comparison.Greater, ["Amount"]) when compare.Right is ConstantValue { Value: 0 } && query.Kind == HistoryKind.StarsModified:
                return With(query with { Details = query.Details | HistoryDetail.AmountAboveZero });
            case (Comparison.Equal or Comparison.NotEqual, ["CardPlay", "Card"]):
                return (query, "this card's plays", literal.ToString());
            // The hook's own card play left out of a block gain's (e.CardPlay != cardPlay: Unmovable's), its whose its owner's play (Read holds it to that).
            case (Comparison.NotEqual, ["CardPlay"]) when query.Kind == HistoryKind.BlockGained && compare.Right is ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" }:
                return With(query with { ExceptThisPlay = true });
            case (Comparison.Equal or Comparison.NotEqual, ["CardPlay"]):
                return (query, "one card play", literal.ToString());
            case (Comparison.Equal, ["Receiver"]) when compare.Right is ParameterValue { Name: "target" } or NamedValue { Name: "target" }:
                return (query, "the target's", literal.ToString());
            case (Comparison.Equal, _) when Whose(left, query.Kind) && OwnerOf(compare.Right) is { } whose:
                // A block gain's card play's player (e.CardPlay.Player.Creature == base.Owner): the owner's play, not the creature that gained it.
                if (query.Kind == HistoryKind.BlockGained && whose == HistoryWhose.Owner) whose = HistoryWhose.OwnersPlay;
                return query.Whose == HistoryWhose.Anyone || query.Whose == whose ? With(query with { Whose = whose }) : Unknown();
        }
        return Unknown();
    }

    /// <summary>
    /// The path of properties from the entry (e.CardPlay.Card.Type: CardPlay, Card, Type), a method of it last (e.HappenedThisTurn(x):
    /// HappenedThisTurn); null when the value isn't asked of the entry.
    /// </summary>
    private static List<string>? PathOf(QueryValue value, string entry)
    {
        var path = new List<string>();
        ProgramValue? current = value;
        while (current is QueryValue or StoredValue)
        {
            if (current is StoredValue stored)
            {
                current = stored.Value; // a struct kept in a local to call its getter (e.CardPlay.Resources)
                continue;
            }
            var query = (QueryValue)current;
            if (query.Name == "is") return null;
            path.Insert(0, query.Name);
            current = query.Of;
        }
        return current is ParameterValue parameter && parameter.Name == entry ? path : null;
    }

    /// <summary>The entry's own creature or player, as the code tests it for each kind (whose it is).</summary>
    private static bool Whose(List<string> path, HistoryKind kind) => path switch
    {
        ["Actor"] or ["Actor", "Player"] => kind != HistoryKind.CardGenerated,
        ["CardPlay", "Player"] or ["CardPlay", "Player", "Creature"] => kind is HistoryKind.CardPlayStarted or HistoryKind.CardPlayFinished or HistoryKind.BlockGained,
        ["Creator"] => kind == HistoryKind.CardGenerated,
        ["Applier"] => kind == HistoryKind.PowerReceived,
        // A block gain's receiver isn't asked: the simulation logs a card play's block steps only (SimEngine.BlockOnce), so a question of the creature
        // that gained block, whatever gave it, would miss the rest.
        ["Receiver"] => kind == HistoryKind.DamageReceived,
        _ => false,
    };

    /// <summary>
    /// Whose a value is: the owner (the card's, relic's or power's Owner, its Creature or Player; a calculated value's card's), or the owner's
    /// Osty; null for anything else.
    /// </summary>
    private static HistoryWhose? OwnerOf(ProgramValue value)
    {
        if (value is QueryValue { Name: "Osty", Of: { } ostyOwner } && IsOwner(ostyOwner)) return HistoryWhose.OwnersOsty;
        if (IsOwner(value)) return HistoryWhose.Owner;
        if (value is QueryValue { Name: "Creature" or "Player", Of: { } receiver } && IsOwner(receiver)) return HistoryWhose.Owner;
        return null;
    }

    /// <summary>The Owner of the model asking: its own (this), or a calculated value's card (its lambda's parameter, or that captured).</summary>
    private static bool IsOwner(ProgramValue value) => value is QueryValue { Name: "Owner", Of: NamedValue { Name: not "closure" } or ParameterValue };

    /// <summary>An enum member's name in the loaded game (CardType 1: Attack).</summary>
    public static string? LoadedEnumName(string enumType, long value)
    {
        var type = LoadedEnums.GetOrAdd(enumType, name => GameClasses.Named(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, name).FirstOrDefault(candidate => candidate.IsEnum && candidate.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true));
        return type == null ? null : Enum.GetName(type, Enum.ToObject(type, value));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type?> LoadedEnums = new();
}
