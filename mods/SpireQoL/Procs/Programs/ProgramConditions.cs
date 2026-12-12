namespace SpireQoL.Procs.Programs;

/// <summary>
/// A value a card's code works out, read from its instructions (decision #182): what a condition tests, an argument, a lambda's body.
/// Read from code only, never from the game's state.
/// </summary>
public abstract record ProgramValue
{
    /// <summary>The value's own query and every value inside it (receivers, arguments, lambda bodies, stored values).</summary>
    public virtual IEnumerable<ProgramValue> Parts() { yield return this; }

    /// <summary>
    /// The value with each part <paramref name="replace"/> gives a value for replaced (a helper's parameters by what its caller passed):
    /// a part it gives null for is kept, with its own parts mapped.
    /// </summary>
    public virtual ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this;
}

/// <summary>A constant in the code (a number, an enum's value, true as 1).</summary>
public sealed record ConstantValue(long Value) : ProgramValue
{
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A constant in the code that isn't a whole number (a float or double: a monster's move weight, 1f / 12f).</summary>
public sealed record RealValue(double Value) : ProgramValue
{
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>null.</summary>
public sealed record NullValue : ProgramValue
{
    public static readonly NullValue Instance = new();
    public override string ToString() => "null";
}

/// <summary>Something the code names directly: the card itself ("this"), a parameter of the play ("cardPlay"), a static type.</summary>
public sealed record NamedValue(string Name) : ProgramValue
{
    public static readonly NamedValue This = new("this");
    public override string ToString() => Name;
}

/// <summary>A lambda's parameter (Impatience's card c in your hand).</summary>
public sealed record ParameterValue(string Name) : ProgramValue
{
    public override string ToString() => Name;
}

/// <summary>A card value (DynamicVars.Cards: "Cards"; DynamicVars["PlayMax"]: "PlayMax").</summary>
public sealed record CardValue(string Key) : ProgramValue
{
    public override string ToString() => Key;
}

/// <summary>
/// A property or a method of the game's objects (CardModel.Type, ArrowCmd.CreatureIsImpaledByArrow(target), Enumerable.Any(cards,
/// predicate)): <paramref name="Of"/> is what it's asked of (null for a static method), <paramref name="ValueType"/> what it gives.
/// </summary>
public sealed record QueryValue(string Type, string Name, ProgramValue? Of, IReadOnlyList<ProgramValue> Arguments, string ValueType) : ProgramValue
{
    /// <summary>A property (read with no arguments), not a method.</summary>
    public bool IsProperty { get; init; }

    /// <summary>A generic method's type arguments (HasPower&lt;ArtifactPower&gt;: "ArtifactPower").</summary>
    public IReadOnlyList<string> GenericArguments { get; init; } = Array.Empty<string>();

    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        if (Of != null) foreach (var part in Of.Parts()) yield return part;
        foreach (var argument in Arguments) foreach (var part in argument.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) =>
        replace(this) ?? this with { Of = Of?.Map(replace), Arguments = Arguments.Select(argument => argument.Map(replace)).ToList() };

    public override string ToString()
    {
        if (Name == ".ctor") return "new " + Type + "(" + string.Join(", ", Arguments) + ")";
        if (Name == "is") return Of + " is " + Type;
        // A query's type arguments, except Enumerable's that only follow from what it's asked of (ToList, Where): OfType's and Cast's are a class it keeps.
        var name = (Of != null ? Of + "." + Name : Name) + (GenericArguments.Count > 0 && (Type != "Enumerable" || Name is "OfType" or "Cast") ? "<" + string.Join(",", GenericArguments) + ">" : "");
        return IsProperty ? name : name + "(" + string.Join(", ", Arguments) + ")";
    }
}

/// <summary>What a game command gave back (Pillage's CardPileCmd.Draw: the card it drew), awaited at <paramref name="Offset"/>.</summary>
public sealed record ResultValue(string Command, int Offset, IReadOnlyList<ProgramValue> Arguments) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var argument in Arguments) foreach (var part in argument.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) =>
        replace(this) ?? this with { Arguments = Arguments.Select(argument => argument.Map(replace)).ToList() };

    public override string ToString() => "result of " + Command;
}

/// <summary>
/// A local the code stores once and reads later (Ki Hop's wasImpaled, taken before its attack): what was stored, and where. A test
/// of it is a test of the board as it was there, not when it's read.
/// </summary>
public sealed record StoredValue(string Name, ProgramValue Value, int Offset) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Value.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Value = Value.Map(replace) };

    public override string ToString() => Name.Length == 0 ? Value.ToString()! : Name + "=" + Value;
}

/// <summary>
/// What a call gave back through its out parameter (Dictionary.Remove(cardPlay.Card, out var amount): the amount removed): the call (its
/// own value, with its receiver and arguments) and which of its parameters.
/// </summary>
public sealed record OutValue(ProgramValue Call, int Parameter) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Call.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Call = Call.Map(replace) };

    public override string ToString() => $"out {Parameter} of {Call}";
}

/// <summary>How two values compare.</summary>
public enum Comparison { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }

/// <summary>A comparison (x == 1, i &lt; Cards, x != null): true or false.</summary>
public sealed record CompareValue(Comparison Operator, ProgramValue Left, ProgramValue Right) : ProgramValue
{
    /// <summary>Compared as unsigned numbers (a negative one is above every positive one: (uint)(x - 3) &lt;= 3).</summary>
    public bool Unsigned { get; init; }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Left = Left.Map(replace), Right = Right.Map(replace) };

    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Left.Parts()) yield return part;
        foreach (var part in Right.Parts()) yield return part;
    }

    public override string ToString() => $"{Left} {Symbol(Operator)} {ProgramText.Constant(Left, Right)}";

    /// <summary>The comparison that holds when this one doesn't.</summary>
    public static Comparison Negated(Comparison comparison) => comparison switch
    {
        Comparison.Equal => Comparison.NotEqual,
        Comparison.NotEqual => Comparison.Equal,
        Comparison.Less => Comparison.GreaterOrEqual,
        Comparison.LessOrEqual => Comparison.Greater,
        Comparison.Greater => Comparison.LessOrEqual,
        _ => Comparison.Less,
    };

    private static string Symbol(Comparison comparison) => comparison switch
    {
        Comparison.Equal => "==",
        Comparison.NotEqual => "!=",
        Comparison.Less => "<",
        Comparison.LessOrEqual => "<=",
        Comparison.Greater => ">",
        _ => ">=",
    };
}

/// <summary>Arithmetic on two values (add, sub, mul, div, rem).</summary>
public sealed record ArithmeticValue(string Operator, ProgramValue Left, ProgramValue Right) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Left.Parts()) yield return part;
        foreach (var part in Right.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Left = Left.Map(replace), Right = Right.Map(replace) };

    public override string ToString() => $"({Left} {Operator} {Right})";
}

/// <summary>A lambda (a predicate given to Any, All, Where, Count...): its parameter and what it returns, as a condition.</summary>
public sealed record LambdaValue(string Parameter, ProgramCondition Body) : ProgramValue
{
    /// <summary>
    /// The method a delegate the code makes points to (its ldftn: a compiled lambda's, or one of the model's own methods passed as a method group:
    /// Bowlbug Rock's DizzyMove given to CreatureCmd.Stun, decision #647); null where it isn't read from a delegate's making.
    /// </summary>
    public string? Method { get; init; }

    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var literal in Body.Literals) foreach (var part in literal.Test.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Body = Body.Map(replace) };

    /// <summary>The name its item is read under where only what it does with its item is asked (Returned(Item)): no name the game's code can have.</summary>
    public const string ItemName = "<the lambda's item>";

    /// <summary>Its item, for a reading that asks only what it does with it (x =&gt; x.IsAlive: Returned(Item) is Item.IsAlive).</summary>
    public static readonly NamedValue Item = new(ItemName);

    /// <summary>
    /// Its body read where it's called (decision #423): its parameter the item it's asked of (<paramref name="item"/>: a loop's item, a filter's, a
    /// creature the code names); a lambda inside it with a parameter of the same name keeps its own. A loop's lambda (its parameter "each": the reader's
    /// Any of a foreach that returns, its count of a counter) reads its item as each, which is its parameter too.
    /// </summary>
    public ProgramCondition Applied(ProgramValue item) => Body.Map(part => part switch
    {
        LambdaValue inner when inner.Parameter == Parameter => inner,
        ParameterValue { Name: var name } when name == Parameter => item,
        NamedValue { Name: LoopItem } when Parameter == LoopItem => item,
        _ => null,
    });

    /// <summary>The name a loop's item is read under (enumerator.Current: each), the parameter of a lambda the reader makes of a loop.</summary>
    public const string LoopItem = "each";

    /// <summary>
    /// What a lambda that gives a value gives (x =&gt; x.Count + 1, x =&gt; x.Amount: its body's one test that holds), read where it's called with its
    /// parameter <paramref name="item"/> (Applied); null for a body of several tests.
    /// </summary>
    public ProgramValue? Returned(ProgramValue item) => Applied(item).Terms is [[{ Holds: true, Test: var value }]] ? value : null;

    public override string ToString() => Parameter + " => " + Body;
}

/// <summary>
/// A true-or-false the code works out on several ways (bool flag = a ? true : false; a local set in each branch): when it's true, as a
/// condition.
/// </summary>
public sealed record ConditionValue(ProgramCondition Condition) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var literal in Condition.Literals) foreach (var part in literal.Test.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Condition = Condition.Map(replace) };

    public override string ToString() => "(" + Condition + ")";
}

/// <summary>
/// A value two or more ways through the code leave in one place (x = a ? 3 : 2; target?.GetPowerAmount()): each way's condition and value,
/// in the code's order. It's the value of the first way whose condition holds.
/// </summary>
public record WaysValue(IReadOnlyList<(ProgramCondition When, ProgramValue Value)> Ways) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var (when, value) in Ways)
        {
            foreach (var literal in when.Literals) foreach (var part in literal.Test.Parts()) yield return part;
            foreach (var part in value.Parts()) yield return part;
        }
    }

    /// <summary>
    /// Its ways as <paramref name="replace"/> binds them. A way of x ?? y never taken once x is bound (OnlyOnNullNotNull: x the null a call passes, or
    /// the model's owner, which is always there: Shiv.CreateInHand's creator ?? owner with its creator left out, or given as the potion's owner, decision
    /// #648) is left out: where one way is left, the value is that way's.
    /// </summary>
    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace)
    {
        if (replace(this) is { } replaced) return replaced;
        var ways = Ways.Select(way => (When: way.When.Map(replace), Value: way.Value.Map(replace))).ToList();
        var taken = ways.Where(way => !OnlyOnNullNotNull(way.When)).ToList();
        return taken.Count == 1 && taken.Count < ways.Count ? taken[0].Value : this with { Ways = ways };
    }

    /// <summary>
    /// Every term of the condition asks the null constant not to be null, or the model's owner to be null (a potion's or a card's Owner, the player
    /// it belongs to, is always there: CunningPotion's Shiv.CreateInHand(target, ..., Owner), its creator ?? owner the owner): it never holds.
    /// </summary>
    private static bool OnlyOnNullNotNull(ProgramCondition when) =>
        when.Terms.Count > 0 && when.Terms.All(term => term.Any(literal => literal.Test is NullValue && literal.Holds
            || literal.Test is QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } } && !literal.Holds));

    public sealed override string ToString() => "{" + string.Join("; ", Ways.Select(way => (way.When.IsAlways ? "" : way.When + ": ") + way.Value)) + "}";
}

/// <summary>
/// A local the code stores on several ways, read where its stores merge (decision #776: Vulnerable's num, stored four times): each way's store as a
/// <see cref="WaysValue"/>, and which local it is, <paramref name="Name"/> (the method, the local's slot or field, and its last store's offset before the
/// read). The reader makes one per local and stores merged in a reading, so the same local read again where the same stores reach it is the same object:
/// what the hook reader binds once (HookBound). Everything that reads a WaysValue reads it as one.
/// </summary>
public sealed record LocalWaysValue(string Name, IReadOnlyList<(ProgramCondition When, ProgramValue Value)> Ways) : WaysValue(Ways);

/// <summary>An array the code builds (new[] { a, b }: a pile list given to a query).</summary>
public sealed record ArrayValue(IReadOnlyList<ProgramValue> Items) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var item in Items) foreach (var part in item.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) => replace(this) ?? this with { Items = Items.Select(item => item.Map(replace)).ToList() };

    public override string ToString() => "[" + string.Join(", ", Items) + "]";
}

/// <summary>
/// A value with fields the code set on it (a struct parameter returned after stores through its address: Rebound's location with its pileType
/// and position set), each field's value the last one stored.
/// </summary>
public sealed record FieldsSetValue(ProgramValue Of, IReadOnlyList<(string Field, ProgramValue Value)> Fields) : ProgramValue
{
    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Of.Parts()) yield return part;
        foreach (var (_, value) in Fields) foreach (var part in value.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) =>
        replace(this) ?? this with { Of = Of.Map(replace), Fields = Fields.Select(set => (set.Field, set.Value.Map(replace))).ToList() };

    public override string ToString() => $"{Of} with {string.Join(", ", Fields.Select(set => $"{set.Field} = {set.Value}"))}";
}

/// <summary>
/// A sum a counter loop works out (decision #562: decimal num = 0; for (int i = 0; i &lt; n; i++) num += X(i): PoisonPower.CalculateTotalDamageNextTurn):
/// what the local held before the loop (<paramref name="Before"/>) plus <paramref name="Term"/> for each round, the counter going from
/// <paramref name="From"/> up by one while it's below <paramref name="Below"/> (no round where it starts there or above), read in the term as
/// <see cref="Round"/>.
/// </summary>
public sealed record LoopSumValue(ProgramValue Before, ProgramValue From, ProgramValue Below, ProgramValue Term) : ProgramValue
{
    /// <summary>The name the round's counter is read under in the term: no name the game's code can have.</summary>
    public const string RoundName = "<the round's counter>";

    /// <summary>The round's counter, as the term reads it.</summary>
    public static readonly ParameterValue Round = new(RoundName);

    public override IEnumerable<ProgramValue> Parts()
    {
        yield return this;
        foreach (var part in Before.Parts()) yield return part;
        foreach (var part in From.Parts()) yield return part;
        foreach (var part in Below.Parts()) yield return part;
        foreach (var part in Term.Parts()) yield return part;
    }

    public override ProgramValue Map(Func<ProgramValue, ProgramValue?> replace) =>
        replace(this) ?? this with { Before = Before.Map(replace), From = From.Map(replace), Below = Below.Map(replace), Term = Term.Map(replace) };

    public override string ToString() => $"{Before} + Sum(round from {From} below {Below}: {Term})";
}

/// <summary>Something the reader couldn't follow, named by what it saw.</summary>
public sealed record UnknownValue(string Text) : ProgramValue
{
    public override string ToString() => "?" + Text;
}

/// <summary>
/// One test a branch makes, and which way: <paramref name="Test"/> holds (or doesn't) at the branch <paramref name="At"/> (its method and
/// offset: two tests of the same thing at two places are two literals).
/// </summary>
public readonly record struct ConditionLiteral(string At, ProgramValue Test, bool Holds)
{
    public ConditionLiteral Negate() => this with { Holds = !Holds };

    /// <summary>The same branch and way (the test is the branch's own).</summary>
    public bool Equals(ConditionLiteral other) => At == other.At && Holds == other.Holds;

    public override int GetHashCode() => HashCode.Combine(At, Holds);

    public override string ToString() => Holds ? Test.ToString() : Test is CompareValue compare
        ? (compare with { Operator = CompareValue.Negated(compare.Operator) }).ToString()
        : "not " + Test;
}

/// <summary>
/// When a step runs: an or of ands of tests (each term the tests along one way through the code to it), simplified so that both ways
/// round an if that rejoin say nothing (a visual's null check, an if with an else). <see cref="Always"/> is no condition.
/// </summary>
public sealed class ProgramCondition
{
    private readonly IReadOnlyList<IReadOnlyList<ConditionLiteral>> _terms;

    private ProgramCondition(IReadOnlyList<IReadOnlyList<ConditionLiteral>> terms) => _terms = terms;

    /// <summary>Holds on every way: no condition.</summary>
    public static readonly ProgramCondition Always = new(new[] { (IReadOnlyList<ConditionLiteral>)Array.Empty<ConditionLiteral>() });

    /// <summary>Holds on none.</summary>
    public static readonly ProgramCondition Never = new(Array.Empty<IReadOnlyList<ConditionLiteral>>());

    public static ProgramCondition Of(ConditionLiteral literal) => new(new[] { (IReadOnlyList<ConditionLiteral>)new[] { literal } });

    /// <summary>The ways it holds: each a list of tests that all hold.</summary>
    public IReadOnlyList<IReadOnlyList<ConditionLiteral>> Terms => _terms;

    public bool IsAlways => _terms.Count == 1 && _terms[0].Count == 0;

    /// <summary>The same condition with each test's values mapped (Map on each).</summary>
    public ProgramCondition Map(Func<ProgramValue, ProgramValue?> replace) =>
        new(_terms.Select(term => (IReadOnlyList<ConditionLiteral>)term.Select(literal => literal with { Test = literal.Test.Map(replace) }).ToList()).ToList());
    public bool IsNever => _terms.Count == 0;

    /// <summary>Every test in it.</summary>
    public IEnumerable<ConditionLiteral> Literals => _terms.SelectMany(term => term);

    public ProgramCondition And(ProgramCondition other)
    {
        if (IsAlways) return other;
        if (other.IsAlways) return this;
        var terms = new List<IReadOnlyList<ConditionLiteral>>();
        foreach (var left in _terms)
            foreach (var right in other._terms)
                terms.Add(left.Concat(right).Distinct().ToList());
        return Simplified(terms);
    }

    public ProgramCondition And(ConditionLiteral literal) => And(Of(literal));

    /// <summary>When this doesn't hold: not any of its ways (each way fails on one of its tests).</summary>
    public ProgramCondition Not()
    {
        if (IsAlways) return Never;
        if (IsNever) return Always;
        var not = Always;
        foreach (var term in _terms)
            not = not.And(term.Aggregate(Never, (either, literal) => either.Or(Of(literal.Negate()))));
        return not;
    }

    public ProgramCondition Or(ProgramCondition other)
    {
        if (IsNever) return other;
        if (other.IsNever) return this;
        return Simplified(_terms.Concat(other._terms).ToList());
    }

    /// <summary>
    /// This condition inside <paramref name="outer"/> (a loop's body inside the loop's own condition): the tests the outer one makes on
    /// every way left out, as the loop step already carries them.
    /// </summary>
    public ProgramCondition Without(ProgramCondition? outer)
    {
        if (outer == null || outer.IsAlways || outer._terms.Count != 1) return this;
        var known = outer._terms[0];
        return Simplified(_terms.Select(term => (IReadOnlyList<ConditionLiteral>)term.Where(literal => !known.Contains(literal)).ToList()).ToList());
    }

    /// <summary>
    /// This condition where some tests have a known answer (<paramref name="answer"/>: true or false, null where it isn't known): a test that holds
    /// as its literal wants it is left out of its way, and a way with one that doesn't is dropped.
    /// </summary>
    public ProgramCondition Answered(Func<ProgramValue, bool?> answer)
    {
        var terms = new List<IReadOnlyList<ConditionLiteral>>();
        foreach (var term in _terms)
        {
            if (term.Any(literal => answer(literal.Test) is { } known && known != literal.Holds)) continue;
            terms.Add(term.Where(literal => answer(literal.Test) == null).ToList());
        }
        return Simplified(terms);
    }

    /// <summary>
    /// The terms simplified: ways that test both ways of one branch dropped, then two rules applied pair by pair (absorption, and a test the other way
    /// round dropped), always at the first pair in order where one does, from the start again after each change, until neither does. Each term's tests
    /// are a bit set beside its list (decision #795: a bit per test, the test the other way round the next bit), so a pair's rules are a few bit
    /// operations, never a search of one term's list for each of the other's tests; the lists are what's kept and given back, changed as before.
    /// </summary>
    private static ProgramCondition Simplified(List<IReadOnlyList<ConditionLiteral>> terms)
    {
        var sets = terms.Select(term => new List<ConditionLiteral>(term.Distinct())).ToList();
        // A way that tests both ways of one branch is no way.
        sets.RemoveAll(term => term.Any(literal => term.Contains(literal.Negate())));
        // Two bits for each branch tested: the n-th branch holds at bit 2n, fails at 2n + 1.
        var branches = new Dictionary<string, int>(StringComparer.Ordinal);
        int BitOf(ConditionLiteral literal)
        {
            if (!branches.TryGetValue(literal.At, out var branch)) branches[literal.At] = branch = branches.Count;
            return 2 * branch + (literal.Holds ? 0 : 1);
        }
        foreach (var literal in sets.SelectMany(term => term)) BitOf(literal);
        var words = (2 * branches.Count + 63) / 64;
        var masks = sets.Select(term =>
        {
            var mask = new ulong[words];
            foreach (var literal in term) mask[BitOf(literal) >> 6] |= 1UL << (BitOf(literal) & 63);
            return mask;
        }).ToList();
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var i = 0; i < sets.Count && !changed; i++)
                for (var j = 0; j < sets.Count && !changed; j++)
                {
                    if (i == j) continue;
                    var first = masks[i];
                    var second = masks[j];
                    // The first's tests the second doesn't make: none, or the one the second makes the other way round.
                    var missing = -1;
                    var more = false;
                    for (var word = 0; word < words && !more; word++)
                    {
                        var outside = first[word] & ~second[word];
                        if (outside == 0) continue;
                        if (missing >= 0 || (outside & (outside - 1)) != 0) more = true;
                        else missing = word * 64 + System.Numerics.BitOperations.TrailingZeroCount(outside);
                    }
                    if (more) continue;
                    // Absorption: a way whose tests include all of another's adds nothing (a or a and b: a).
                    if (missing < 0)
                    {
                        if (sets[i].Count < sets[j].Count || i < j)
                        {
                            sets.RemoveAt(j);
                            masks.RemoveAt(j);
                            changed = true;
                        }
                        continue;
                    }
                    // a and l, or b and not l, where a's tests are in b's: b needn't test l (a or (not a and b): a or b).
                    var negated = missing ^ 1;
                    if ((second[negated >> 6] & (1UL << (negated & 63))) == 0) continue;
                    var negatedLiteral = sets[i].First(literal => BitOf(literal) == missing).Negate();
                    sets[j] = sets[j].Where(other => !other.Equals(negatedLiteral)).ToList();
                    var kept = (ulong[])second.Clone();
                    kept[negated >> 6] &= ~(1UL << (negated & 63));
                    masks[j] = kept;
                    changed = true;
                }
        }
        return new ProgramCondition(sets.Select(term => (IReadOnlyList<ConditionLiteral>)term.OrderBy(literal => literal.At, StringComparer.Ordinal).ToList()).ToList());
    }

    public override string ToString() => IsNever ? "never" : IsAlways ? "always"
        : string.Join(" or ", _terms.Select(term => term.Count == 1 || _terms.Count == 1 ? string.Join(" and ", term) : "(" + string.Join(" and ", term) + ")"));
}

/// <summary>How the reader writes a value.</summary>
internal static class ProgramText
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type?> Enums = new();

    /// <summary>
    /// <paramref name="value"/> as the constant it's compared with: an enum's member name when the other side is that enum (Type ==
    /// Attack), else the value itself.
    /// </summary>
    public static string Constant(ProgramValue other, ProgramValue value)
    {
        if (value is not ConstantValue constant || other is not QueryValue { ValueType: { Length: > 0 } valueType }) return value.ToString()!;
        var type = Enums.GetOrAdd(valueType, name =>
        {
            try
            {
                return typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly.GetTypes()
                    .FirstOrDefault(candidate => candidate.IsEnum && candidate.Name == name && candidate.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true);
            }
            catch { return null; }
        });
        if (type == null) return value.ToString()!;
        try { return Enum.ToObject(type, constant.Value).ToString() ?? value.ToString()!; }
        catch { return value.ToString()!; }
    }
}
