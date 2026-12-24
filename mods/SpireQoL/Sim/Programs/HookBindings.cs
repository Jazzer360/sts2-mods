namespace SpireQoL.Sim;

/// <summary>
/// A read model's bindings (decision #777): a local the code stores on several ways is read wherever the code reads it, each read translated again
/// (Vulnerable's num, stored four times, each store reading the one before it: each later way holds the earlier ones whole). A spec is bound once read
/// (<see cref="Bound"/>): the ways the hook reader translated from one local (HookWays.Local), alike wherever they're read, are held once in their
/// program's table (HookProgram.Bound) and read by name (HookBound); what's read in one place only stays where it is. Nothing read changes: written
/// out again (<see cref="Inlined"/>) a bound spec is the spec it was.
/// </summary>
public static class HookBindings
{
    /// <summary>The values inside a value mapped (each of its own values, its ways' tests and values), the value itself kept where none changes.</summary>
    public static HookValue Inside(HookValue value, Func<HookValue, HookValue> map)
    {
        HookValue? Optional(HookValue? inner) => inner == null ? null : map(inner);
        switch (value)
        {
            // A read by name: what it reads is its program's binding, mapped where the table is (Mapped, Resolved), never through the read.
            case HookBound read:
                return read;
            case HookMath math:
            {
                var (left, right) = (map(math.Left), map(math.Right));
                return ReferenceEquals(left, math.Left) && ReferenceEquals(right, math.Right) ? value : math with { Left = left, Right = right };
            }
            case HookNot not:
            {
                var inner = map(not.Inner);
                return ReferenceEquals(inner, not.Inner) ? value : not with { Inner = inner };
            }
            case HookTest test:
            {
                var inner = map(test.Test);
                return ReferenceEquals(inner, test.Test) ? value : test with { Test = inner };
            }
            case HookWays ways:
            {
                List<HookWay>? changed = null;
                for (var i = 0; i < ways.Ways.Count; i++)
                {
                    var way = ways.Ways[i];
                    var (when, wayValue) = (map(way.When), map(way.Value));
                    if (changed == null && ReferenceEquals(when, way.When) && ReferenceEquals(wayValue, way.Value)) continue;
                    changed ??= ways.Ways.Take(i).ToList();
                    changed.Add(ReferenceEquals(when, way.When) && ReferenceEquals(wayValue, way.Value) ? way : new HookWay(when, wayValue));
                }
                return changed == null ? value : ways with { Ways = changed };
            }
            case HookOrbValue orbValue:
            {
                var inner = map(orbValue.Base);
                return ReferenceEquals(inner, orbValue.Base) ? value : orbValue with { Base = inner };
            }
            case HookCount count:
            {
                var where = Optional(count.Where);
                return ReferenceEquals(where, count.Where) ? value : count with { Where = where };
            }
            case HookFirst first:
            {
                var where = Optional(first.Where);
                return ReferenceEquals(where, first.Where) ? value : first with { Where = where };
            }
            case HookSum sum:
            {
                var (before, from, below, term) = (map(sum.Before), map(sum.From), map(sum.Below), map(sum.Term));
                return ReferenceEquals(before, sum.Before) && ReferenceEquals(from, sum.From) && ReferenceEquals(below, sum.Below) && ReferenceEquals(term, sum.Term)
                    ? value : sum with { Before = before, From = from, Below = below, Term = term };
            }
            case HookModifiedDamage damage:
            {
                var (amount, props) = (map(damage.Amount), map(damage.Props));
                return ReferenceEquals(amount, damage.Amount) && ReferenceEquals(props, damage.Props) ? value : damage with { Amount = amount, Props = props };
            }
            case HookPreviewedHpLoss previewed:
            {
                var (amount, props) = (map(previewed.Amount), map(previewed.Props));
                return ReferenceEquals(amount, previewed.Amount) && ReferenceEquals(props, previewed.Props) ? value : previewed with { Amount = amount, Props = props };
            }
            case HookKeptAdd kept:
            {
                var number = map(kept.Number);
                return ReferenceEquals(number, kept.Number) ? value : kept with { Number = number };
            }
            default:
                return value;
        }
    }

    /// <summary>A step with each value it works out mapped (its condition, its amounts; a loop's steps, a stunned move's), kept where none changes.</summary>
    public static HookStep Mapped(HookStep step, Func<HookValue, HookValue> map)
    {
        HookValue? Optional(HookValue? value) => value == null ? null : map(value);
        IReadOnlyList<HookStep> Steps(IReadOnlyList<HookStep> steps)
        {
            List<HookStep>? changed = null;
            for (var i = 0; i < steps.Count; i++)
            {
                var mapped = Mapped(steps[i], map);
                if (changed == null && ReferenceEquals(mapped, steps[i])) continue;
                changed ??= steps.Take(i).ToList();
                changed.Add(mapped);
            }
            return changed ?? steps;
        }
        bool Same(params (object? Before, object? After)[] pairs) => pairs.All(pair => ReferenceEquals(pair.Before, pair.After));
        HookStep result = step;
        switch (step)
        {
            case GainBlockStep gain:
            {
                var (amount, props) = (map(gain.Amount), map(gain.Props));
                if (!Same((gain.Amount, amount), (gain.Props, props))) result = gain with { Amount = amount, Props = props };
                break;
            }
            case DamageStep damage:
            {
                var (amount, props) = (map(damage.Amount), map(damage.Props));
                if (!Same((damage.Amount, amount), (damage.Props, props))) result = damage with { Amount = amount, Props = props };
                break;
            }
            case LoseBlockStep loss when map(loss.Amount) is var amount && !ReferenceEquals(amount, loss.Amount): result = loss with { Amount = amount }; break;
            case HealStep heal when map(heal.Amount) is var amount && !ReferenceEquals(amount, heal.Amount): result = heal with { Amount = amount }; break;
            case GainMaxHpStep maxHp when map(maxHp.Amount) is var amount && !ReferenceEquals(amount, maxHp.Amount): result = maxHp with { Amount = amount }; break;
            case DrawStep draw when map(draw.Count) is var count && !ReferenceEquals(count, draw.Count): result = draw with { Count = count }; break;
            case AutoPlayFromDrawStep autoPlay when map(autoPlay.Count) is var count && !ReferenceEquals(count, autoPlay.Count): result = autoPlay with { Count = count }; break;
            case PickToHandStep pick when map(pick.Count) is var count && !ReferenceEquals(count, pick.Count): result = pick with { Count = count }; break;
            case GainEnergyStep energy when map(energy.Amount) is var amount && !ReferenceEquals(amount, energy.Amount): result = energy with { Amount = amount }; break;
            case LoseEnergyStep loss when map(loss.Amount) is var amount && !ReferenceEquals(amount, loss.Amount): result = loss with { Amount = amount }; break;
            case GainStarsStep stars when map(stars.Amount) is var amount && !ReferenceEquals(amount, stars.Amount): result = stars with { Amount = amount }; break;
            case ApplyPowerStep apply when map(apply.Amount) is var amount && !ReferenceEquals(amount, apply.Amount): result = apply with { Amount = amount }; break;
            case StoreFieldStep store when map(store.Value) is var stored && !ReferenceEquals(stored, store.Value): result = store with { Value = stored }; break;
            case KeepNumberStep keep when map(keep.Add) is var added && !ReferenceEquals(added, keep.Add): result = keep with { Add = added }; break;
            case BindStep bind when map(bind.Value) is var bound && !ReferenceEquals(bound, bind.Value): result = bind with { Value = bound }; break;
            case BindAddStep bindAdd when map(bindAdd.Value) is var bound && !ReferenceEquals(bound, bindAdd.Value): result = bindAdd with { Value = bound }; break;
            case LetStep let when map(let.Value) is var kept && !ReferenceEquals(kept, let.Value): result = let with { Value = kept }; break;
            case MonsterStateStep monsterState when map(monsterState.Value) is var set && !ReferenceEquals(set, monsterState.Value): result = monsterState with { Value = set }; break;
            case SetHpStep setHp when map(setHp.Amount) is var amount && !ReferenceEquals(amount, setHp.Amount): result = setHp with { Amount = amount }; break;
            case LoseMaxHpStep maxHpLoss when map(maxHpLoss.Amount) is var amount && !ReferenceEquals(amount, maxHpLoss.Amount): result = maxHpLoss with { Amount = amount }; break;
            case SummonStep summon when map(summon.Amount) is var amount && !ReferenceEquals(amount, summon.Amount): result = summon with { Amount = amount }; break;
            case ChangeDrawnCostStep change when map(change.Amount) is var amount && !ReferenceEquals(amount, change.Amount): result = change with { Amount = amount }; break;
            case SetAmountStep setAmount when map(setAmount.Amount) is var amount && !ReferenceEquals(amount, setAmount.Amount): result = setAmount with { Amount = amount }; break;
            case MakeRandomInHandStep random when map(random.Count) is var count && !ReferenceEquals(count, random.Count): result = random with { Count = count }; break;
            case MakeIntoDrawStep make:
            {
                var (into, several) = (map(make.For), make.Count is { } count ? map(count) : null);
                if (!ReferenceEquals(into, make.For) || !ReferenceEquals(several, make.Count)) result = make with { For = into, Count = several };
                break;
            }
            case AddCardReplaysStep replays when map(replays.Amount) is var amount && !ReferenceEquals(amount, replays.Amount): result = replays with { Amount = amount }; break;
            case MakeIntoHandStep intoHand:
            {
                var (made, count) = (map(intoHand.For), map(intoHand.Count));
                if (!Same((intoHand.For, made), (intoHand.Count, count))) result = intoHand with { For = made, Count = count };
                break;
            }
            case RepeatStep repeat:
            {
                var (times, steps) = (map(repeat.Times), Steps(repeat.Steps));
                if (!Same((repeat.Times, times), (repeat.Steps, steps))) result = repeat with { Times = times, Steps = steps };
                break;
            }
            case ForEachStep each:
            {
                var (where, steps) = (Optional(each.Where), Steps(each.Steps));
                if (!Same((each.Where, where), (each.Steps, steps))) result = each with { Where = where, Steps = steps };
                break;
            }
            case KillEachStep kill when Optional(kill.Where) is var where && !ReferenceEquals(where, kill.Where): result = kill with { Where = where }; break;
            case StunStep { Move: { } move } stun when Steps(move) is var steps && !ReferenceEquals(steps, move): result = stun with { Move = steps }; break;
        }
        var when = Optional(step.When);
        return ReferenceEquals(when, step.When) ? result : result with { When = when };
    }

    /// <summary>A program with each value it works out mapped (its returns, its answer, every step's), kept where none changes; its table as it was.</summary>
    public static HookProgram Mapped(HookProgram program, Func<HookValue, HookValue> map)
    {
        HookValue? Optional(HookValue? value) => value == null ? null : map(value);
        var (returns, modifies) = (Optional(program.Returns), Optional(program.Modifies));
        List<HookStep>? steps = null;
        for (var i = 0; i < program.Steps.Count; i++)
        {
            var mapped = Mapped(program.Steps[i], map);
            if (steps == null && ReferenceEquals(mapped, program.Steps[i])) continue;
            steps ??= program.Steps.Take(i).ToList();
            steps.Add(mapped);
        }
        if (steps == null && ReferenceEquals(returns, program.Returns) && ReferenceEquals(modifies, program.Modifies)) return program;
        return program with { Steps = (IReadOnlyList<HookStep>?)steps ?? program.Steps, Returns = returns, Modifies = modifies };
    }

    /// <summary>The JSON of a value, the key two alike are known by (every value written as the read models' file writes it; a read by its name).</summary>
    private static readonly System.Text.Json.JsonSerializerOptions KeyOptions = new(HookProgramJson.Options) { WriteIndented = false };

    /// <summary>
    /// What a value is as the read models' file holds it, each binding it reads written where it's read (decision #778): the same for a value read live and
    /// the same value loaded from the file, whatever objects either is made of.
    /// </summary>
    public static string Key(HookValue value) => System.Text.Json.JsonSerializer.Serialize(Written(value), KeyOptions);

    /// <summary>
    /// Two values are alike: the same as the read models' file holds them (<see cref="Key"/>), bindings read through (decision #778). A test of two values
    /// being the same (a payout finding its command by its condition, the steps on one condition) answers so, never by which objects they are: a spec loaded
    /// from the file holds a separate object wherever the one read live may hold one object twice (a HookWays' list, a HookBound).
    /// </summary>
    public static bool Alike(HookValue? one, HookValue? other)
    {
        if (ReferenceEquals(one, other)) return true;
        if (one == null || other == null) return false;
        var first = HookBound.Through(one);
        var second = HookBound.Through(other);
        if (ReferenceEquals(first, second)) return true;
        if (first.GetType() != second.GetType() || first is HookTest test && second is HookTest otherTest && test.At != otherTest.At) return false;
        return Key(first) == Key(second);
    }

    /// <summary>The value with every read of a binding written where it's read.</summary>
    private static HookValue Written(HookValue value) => value is HookBound bound ? Written(bound.Value) : Inside(value, Written);

    /// <summary>
    /// The spec with its hook programs bound (decisions #777, #780): each value the hook reader translated from a local's merged stores (HookWays.Local)
    /// is a binding of its program, one for every value alike of that local (a different way to it, a mapped copy, is another), and so is every other
    /// value with values inside it (a test, a sum, a not...: <see cref="Bindable"/>) read in more than one place, one for every value alike in what it
    /// is (its JSON), however many objects the reader made of it (Unsettling Lamp's test, read three times; One For All's, fifteen). Each is read by name
    /// wherever it's read; one read in a single place stays where it is, and so does a value no longer, written out, than a fixed size
    /// (<see cref="BindsLongerThan"/>), a value that holds a test of a pool's cards (HookPoolHolds: the cards it keeps aren't in its JSON), and a constant,
    /// a fact or a field, which the checks that ask what a value is see where they're read. A value its payouts share (a payout's condition, its
    /// command's) stays as it is, so the payout still finds its command (ReadModel.PaidAmount). Each read is its own object (HookBound's equality is its own); two reads are alike by what they are
    /// (<see cref="Alike"/>), as the values themselves were.
    /// </summary>
    public static ModelSpec Bound(ModelSpec spec)
    {
        var shared = (spec.Payouts ?? Array.Empty<Payout>()).SelectMany(payout => new[] { payout.Condition, payout.AtTheTurnsEnd, payout.Amount })
            .OfType<HookValue>().ToList();
        var hooks = spec.Hooks.Select(program => program.Bound == null ? BoundProgram(program, shared) : program).ToList();
        return hooks.Where((program, at) => !ReferenceEquals(program, spec.Hooks[at])).Any() ? spec with { Hooks = hooks } : spec;
    }

    private static HookProgram BoundProgram(HookProgram program, IReadOnlyList<HookValue> shared)
    {
        // Each value read once, inside out: a value with values inside it, with what's inside it read already, is a binding by what it is (decision #780).
        var read = new Dictionary<HookValue, HookValue>(ReferenceEqualityComparer.Instance);
        foreach (var value in shared) read[value] = value;
        var pools = new Dictionary<HookValue, bool>(ReferenceEqualityComparer.Instance);
        var table = new List<(string Name, string Kind, HookValue Value)>();
        var byKey = new Dictionary<string, string?>(StringComparer.Ordinal);
        var ofKind = new Dictionary<string, int>(StringComparer.Ordinal);
        var tabled = new Dictionary<string, HookValue>(StringComparer.Ordinal);
        // A value with every read of a binding of the table so far written where it's read.
        HookValue WrittenOut(HookValue value) => value is HookBound bound ? WrittenOut(tabled[bound.Name]) : Inside(value, WrittenOut);
        HookValue Read(HookValue value)
        {
            if (read.TryGetValue(value, out var known)) return known;
            var inside = Inside(value, Read);
            // What the binder reads is a program not bound yet (Bound passes a bound one by), so a value here is never a read by name: seen through all the same.
            var seen = HookBound.Through(inside);
            if (Bindable(seen) && !HoldsAPool(value))
            {
                var (local, plain) = seen is HookWays { Local: { } merged } ways ? (merged, ways with { Local = null }) : ("", inside);
                var key = local + "\n" + System.Text.Json.JsonSerializer.Serialize<HookValue>(plain, KeyOptions);
                if (!byKey.TryGetValue(key, out var name))
                {
                    // Named for now by its kind and its number among the values of its kind tabled so far: its name once the table is final, numbered
                    // again without the values read in one place (decision #783), is never longer.
                    var kind = KindOf(seen);
                    var number = ofKind.GetValueOrDefault(kind) + 1;
                    name = Named(kind, number);
                    // A value no longer, written out, than BindsLongerThan stays written where it's read (a local's merge is bound whatever its length, as
                    // decision #777 binds it). Its own length with what's inside it written out, never with any name: a long test whose inside is bound
                    // already is bound itself, not only its inside, and a rename moves nothing (decision #786).
                    if (seen is HookWays { Local: not null } || WrittenLength(WrittenOut(plain)) > BindsLongerThan)
                    {
                        ofKind[kind] = number;
                        table.Add((name, kind, plain));
                        tabled[name] = plain;
                    }
                    else name = null;
                    byKey[key] = name;
                }
                if (name != null) inside = new HookBound(name);
            }
            read[value] = inside;
            return inside;
        }
        // A value that holds a test of a pool's cards (HookPoolHolds) keeps its pool's cards as the reader read them (no JSON holds them): written where it's read.
        bool HoldsAPool(HookValue value)
        {
            if (pools.TryGetValue(value, out var holds)) return holds;
            holds = value is HookPoolHolds;
            if (!holds) Inside(value, inner => { holds |= HoldsAPool(inner); return inner; });
            pools[value] = holds;
            return holds;
        }
        var readProgram = Mapped(program, Read);
        if (table.Count == 0) return program;
        // How many places read each binding (a place inside a binding counted once, as the binding is written once).
        var reads = new Dictionary<string, int>(StringComparer.Ordinal);
        void Count(HookValue value)
        {
            if (value is HookBound bound) reads[bound.Name] = reads.GetValueOrDefault(bound.Name) + 1;
            else Inside(value, inner => { Count(inner); return inner; });
        }
        Mapped(readProgram, value => { Count(value); return value; });
        foreach (var (_, _, value) in table) Count(value);
        // A binding read in one place is written there; the others are kept, each read its own object pointing at it, each named by its kind and its
        // number among the kept values of its kind, in the table's order (decision #783: nothing of the code's offsets, no number skipped).
        var bindings = new Dictionary<string, HookBinding>(StringComparer.Ordinal);
        var values = table.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal);
        var final = new Dictionary<string, string>(StringComparer.Ordinal);
        var keptOfKind = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, kind, _) in table)
        {
            if (reads[name] <= 1) continue;
            keptOfKind[kind] = keptOfKind.GetValueOrDefault(kind) + 1;
            final[name] = Named(kind, keptOfKind[kind]);
        }
        var finished = new Dictionary<HookValue, HookValue>(ReferenceEqualityComparer.Instance);
        HookValue Finish(HookValue value)
        {
            if (finished.TryGetValue(value, out var known)) return known;
            var result = value is HookBound bound
                ? reads[bound.Name] > 1 ? new HookBound(final[bound.Name]) { Binding = bindings[bound.Name] } : Finish(values[bound.Name])
                : Inside(value, Finish);
            finished[value] = result;
            return result;
        }
        var kept = new List<HookBinding>();
        foreach (var (name, _, value) in table)
        {
            if (reads[name] <= 1) continue;
            var binding = new HookBinding(final[name], Finish(value));
            bindings[name] = binding;
            kept.Add(binding);
        }
        return Mapped(readProgram, Finish) with { Bound = kept.Count > 0 ? kept : null };
    }

    /// <summary>
    /// A value with values inside it, the kind a binding holds (decision #780): a sum, a test, a not, ways, a count or a first with a filter, a loop's sum, a
    /// damage or an HP loss through a pipeline, a number added to a kept set, an orb's value. Not a constant, a fact, a field, one of its own values, a local,
    /// a question to the fight's log or an orb's shown value: those stay where they're read (the checks that ask whether a value is a constant need them so).
    /// </summary>
    private static bool Bindable(HookValue value) => Kinds.Contains(value.GetType()) && HookBound.Through(value) is not (HookCount { Where: null } or HookFirst { Where: null });

    /// <summary>
    /// The kinds of value a binding can hold (<see cref="Bindable"/>; a count or a first only with a filter): a read model's value of one of these kinds can
    /// be a read by name (HookBound) wherever it stands, so every match on one sees through a read first (HookBound.Through, or a HookBound arm: decision
    /// #781, held by a scan of the source, HookBoundScanTests).
    /// </summary>
    public static readonly IReadOnlySet<Type> Kinds = new HashSet<Type>
    {
        typeof(HookMath), typeof(HookNot), typeof(HookTest), typeof(HookWays), typeof(HookOrbValue), typeof(HookCount), typeof(HookFirst), typeof(HookSum),
        typeof(HookModifiedDamage), typeof(HookPreviewedHpLoss), typeof(HookKeptAdd),
    };

    /// <summary>
    /// The kind a binding is named by (decision #783): a local's merge "Local", any other value its kind ("Test", "Math", "Not", "Ways"...). Never anything
    /// of where the code is (an offset, a local's slot), which a game update moves though the code read is the same.
    /// </summary>
    private static string KindOf(HookValue value) => HookBound.Through(value) switch
    {
        HookWays { Local: not null } => "Local",
        _ => value.GetType().Name.StartsWith("Hook", StringComparison.Ordinal) ? value.GetType().Name[4..] : value.GetType().Name,
    };

    /// <summary>The name of a program's <paramref name="number"/>th binding of a kind: the first its kind ("Test"), the next numbered ("Test#2").</summary>
    private static string Named(string kind, int number) => number == 1 ? kind : $"{kind}#{number}";

    /// <summary>
    /// How long a value, written out, must be to be worth binding (decision #786): more than this many bytes of its JSON as the read models' file writes it
    /// minified, every binding inside it written where it's read. A fixed size of the value's own form, so which values are bound moves only where the
    /// values do, never with a binding's name. About two reads by name (a read is 35 to 50 bytes): a shorter value would only grow, bound.
    /// </summary>
    internal const int BindsLongerThan = 72;

    /// <summary>How long a value is as the read models' file writes it, minified.</summary>
    internal static int WrittenLength(HookValue value) => System.Text.Json.JsonSerializer.Serialize<HookValue>(value, KeyOptions).Length;

    /// <summary>The spec with every read of a binding written where it's read, and no tables: what it was before it was bound (the tests' check).</summary>
    public static ModelSpec Inlined(ModelSpec spec)
    {
        return spec with { Hooks = spec.Hooks.Select(program => Mapped(program, Written) with { Bound = null }).ToList() };
    }

    /// <summary>
    /// The spec with each read of a binding pointed at its program's binding of that name (as the read models' file loads: the table, then the reads). A
    /// read of a name its table doesn't hold before it, or a table with no reads, is a mistake in the file.
    /// </summary>
    public static ModelSpec Resolved(ModelSpec spec)
    {
        if (spec.Hooks.All(program => program.Bound == null)) return spec;
        return spec with { Hooks = spec.Hooks.Select(Resolved).ToList() };
    }

    private static HookProgram Resolved(HookProgram program)
    {
        var table = program.Bound;
        if (table == null) return program;
        var bindings = new Dictionary<string, HookBinding>(StringComparer.Ordinal);
        HookValue Resolve(HookValue value) => value is HookBound bound
            ? new HookBound(bound.Name) { Binding = bindings.TryGetValue(bound.Name, out var binding) ? binding : throw new InvalidOperationException($"{program.Hook} reads the binding {bound.Name} before its table holds it") }
            : Inside(value, Resolve);
        var resolved = new List<HookBinding>();
        foreach (var binding in table)
        {
            var one = new HookBinding(binding.Name, Resolve(binding.Value));
            if (!bindings.TryAdd(binding.Name, one)) throw new InvalidOperationException($"{program.Hook} has two bindings named {binding.Name}");
            resolved.Add(one);
        }
        return Mapped(program, Resolve) with { Bound = resolved };
    }
}
