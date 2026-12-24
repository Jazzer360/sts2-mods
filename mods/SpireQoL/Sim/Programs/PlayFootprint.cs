namespace SpireQoL.Sim;

/// <summary>
/// What a read model does across an auto-play's set of card plays, read from its code (decision #681): whether the order of the plays can change what it
/// does. Decision #679 let a set of plays through only where no listener overrode a hook a play runs; this reads each such hook's steps instead, each
/// asked of every play the set can hold (its owner, type and tags known there) and of every value the model's fields can take as the set is played:
/// <list type="bullet">
/// <item>a step that never runs on any of them (Mummified Hand's free card on a Power played, Pen Nib's doubling where no play of the set reaches its
/// tenth attack) is nothing to the set;</item>
/// <item>a counter (a field its code adds a constant to, perhaps kept under a remainder, on plays its code tells apart by their own facts: Nunchaku's,
/// Kusarigama's and Pen Nib's attacks played) ends at the same count in any order, and the values it takes on the way are the same values;</item>
/// <item>a step that does what commutes with the plays (a flash, energy, block for its owner, damage to a random or every enemy where no enemy has
/// block) may run at a counter's threshold, as long as it runs on the plays that move the counter, at the same counts whichever play it is, with the
/// same amount: it runs as many times in any order (Nunchaku's energy every tenth attack, Kusarigama's damage every third);</item>
/// <item>a damage or block term reading the fields is the same term at every value they can take in the set (Pen Nib's, where no play of it reaches
/// the tenth attack).</item>
/// </list>
/// Anything else that may run (a field stored that isn't a counter, a draw, a power applied, a fact the plays change, a hook a play asks for a value)
/// can tell the order, and the set is followed in every order as before.
/// </summary>
internal static class PlayFootprint
{
    /// <summary>One profile of the pile the set may hold: a play of its card (its owner, type and tags), and the most copies of it the set can hold.</summary>
    internal readonly record struct Candidate(SimCardPlay Play, int Most);

    /// <summary>The most combinations of field values asked of one step: past it the model counts as one that can tell the order.</summary>
    private const int MostAssignments = 256;

    /// <summary>
    /// The hooks that run only on a death or as the fight ends: a set whose plays kill is followed in every order again (SimEngine.AutoPlayInAnyOrder),
    /// so they never run inside one that's kept.
    /// </summary>
    private static readonly IReadOnlySet<string> DeathHooks = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(SimModel.AfterDeath), nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath), nameof(SimModel.ShouldStopCombatFromEnding),
        nameof(SimModel.AfterRemoved),
    };

    /// <summary>The hooks whose arguments carry the card play: its owner, type and tags are known there for each play of the set.</summary>
    private static bool CarriesPlay(HookName hook) => hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed or HookName.AfterCardPlayedLate;

    /// <summary>
    /// The hooks a hit runs on its target: every hit of such a set lands on an enemy (the cards' attacks, the damage steps let through), so a player's
    /// model there is never the target.
    /// </summary>
    private static bool OnTheHitsTarget(HookName hook) => hook is HookName.BeforeDamageReceived or HookName.AfterDamageReceived
        or HookName.AfterModifyingHpLostBeforeOsty or HookName.AfterModifyingHpLostAfterOsty or HookName.ModifyDamageAdditive or HookName.ModifyDamageMultiplicative or HookName.ModifyDamageMultiplicativeLate
        or HookName.ModifyDamageCap or HookName.ModifyHpLostBeforeOsty or HookName.ModifyHpLostBeforeOstyLate or HookName.ModifyHpLostAfterOsty
        or HookName.ModifyHpLostAfterOstyLate;

    /// <summary>A counter: the field its code adds <paramref name="Add"/> to (then a remainder by <paramref name="Modulo"/>, 0 for none), where.</summary>
    private sealed record Counter(int Program, int Step, decimal Add, decimal Modulo, bool[] Moves);

    /// <summary>
    /// The model on <paramref name="owner"/> can't tell the order of a set of the <paramref name="candidates"/>' plays of at most
    /// <paramref name="cards"/> cards: every step of its hooks a play runs is nothing to the set, a counter, or an effect that commutes run at the same
    /// counts, and its terms are the same terms all through.
    /// </summary>
    internal static bool BlindToOrder(ReadModel model, SimState state, int owner, IReadOnlyList<Candidate> candidates, int cards, bool enemiesHaveBlock)
    {
        var spec = model.Spec;
        if (spec.Unread != null || model.HasCopies || model.ListensAsACard) return false;
        var plays = new List<HookProgram>();
        var terms = new List<HookProgram>();
        foreach (var program in spec.Hooks)
        {
            var hook = ReadModel.SimHookOf(program.Hook);
            if (SimEngine.TermHooks.Contains(hook))
            {
                terms.Add(program);
                continue;
            }
            if (!SimEngine.HooksInAPlay.Contains(hook) || DeathHooks.Contains(hook)) continue;
            // No block breaks in such a set where no enemy has any: you take no damage.
            if (hook == nameof(SimModel.AfterBlockBroken) && !enemiesHaveBlock) continue;
            // A hook the play asks for a value (its play count, where it goes, whether it plays): not read here.
            if (program.Returns != null || program.Modifies != null) return false;
            plays.Add(program);
        }
        var reader = new Reader(model, state, owner);
        var counters = new Dictionary<string, Counter>(StringComparer.Ordinal);
        for (var at = 0; at < plays.Count; at++)
        {
            var steps = plays[at].Steps;
            for (var index = 0; index < steps.Count; index++)
            {
                var store = steps[index] as StoreFieldStep;
                if (store == null) continue;
                var counter = CounterOf(store, reader);
                if (counter == null || ReadsField(store.When)) continue;
                var (add, modulo) = counter.Value;
                var moves = new bool[candidates.Count];
                for (var i = 0; i < candidates.Count; i++)
                {
                    reader.Begin(plays[at].Hook, candidates[i].Play);
                    var residual = reader.Residual(store.When ?? One) as HookConstant;
                    if (residual == null) return false;
                    moves[i] = residual.Value != 0m;
                }
                if (!counters.TryAdd(store.Field, new Counter(at, index, add, modulo, moves))) return false;
            }
        }
        // The values each counter takes as the set is played: from where it is, one step for each play that moves it, as many as the set can hold.
        foreach (var (field, counter) in counters)
        {
            var moving = 0;
            for (var i = 0; i < candidates.Count; i++)
                if (counter.Moves[i]) moving += candidates[i].Most;
            var value = reader.Field(field);
            var values = new decimal[Math.Min(cards, moving) + 1];
            values[0] = value;
            for (var step = 1; step < values.Length; step++)
            {
                value += counter.Add;
                if (counter.Modulo != 0m) value %= counter.Modulo;
                values[step] = value;
            }
            reader.Reach[field] = values;
        }
        for (var at = 0; at < plays.Count; at++)
            for (var index = 0; index < plays[at].Steps.Count; index++)
            {
                if (counters.Values.Any(counter => counter.Program == at && counter.Step == index)) continue;
                if (!StepBlind(reader, plays[at], at, index, candidates, counters, enemiesHaveBlock)) return false;
            }
        if (terms.Count == 0 || model.TermsReadOnlyWhatPlaysKeep) return true;
        foreach (var term in terms)
        {
            if (term.Steps.Count > 0 || term.Returns == null) return false;
            reader.Begin(term.Hook, play: null);
            if (!SameAtEveryValue(reader, term.Returns, counters, moved: null)) return false;
        }
        return true;
    }

    private static readonly HookValue One = new HookConstant(1m);

    /// <summary>A store that adds a constant to its own field, perhaps kept under a remainder by a constant: its add and remainder (0 for none).</summary>
    private static (decimal Add, decimal Modulo)? CounterOf(StoreFieldStep store, Reader reader)
    {
        // A bound value (decisions #777, #780): its binding's.
        var stored = HookBound.Through(store.Value);
        var (sum, modulo) = stored is HookMath { Operation: HookOperation.Remainder, Left: var left, Right: var divisor } && HookBound.Through(left) is HookMath inner
            ? (inner, reader.Residual(divisor) is HookConstant { Value: not 0m and var remainder } ? remainder : -1m)
            : (stored as HookMath, 0m);
        if (modulo < 0m || sum is not { Operation: HookOperation.Add, Left: HookField { Field: var field } } || field != store.Field) return null;
        return reader.Residual(sum.Right) is HookConstant { Value: var add } ? (add, modulo) : null;
    }

    /// <summary>
    /// A step other than a counter is nothing to the set (its condition false on every play at every value), or an effect that commutes run at the same
    /// counts with the same amount in any order.
    /// </summary>
    private static bool StepBlind(Reader reader, HookProgram program, int at, int index, IReadOnlyList<Candidate> candidates, Dictionary<string, Counter> counters,
        bool enemiesHaveBlock)
    {
        var step = program.Steps[index];
        var when = step.When ?? One;
        var fields = FieldsRead(when);
        var conditions = new List<HookValue>[candidates.Count];
        var runs = false;
        for (var i = 0; i < candidates.Count; i++)
        {
            reader.Begin(program.Hook, candidates[i].Play);
            var moved = MovedEarlier(counters, at, index, i);
            conditions[i] = new List<HookValue>();
            if (!EachAssignment(reader, fields, moved, () =>
                {
                    var condition = reader.Residual(when);
                    conditions[i].Add(condition);
                    runs |= condition is not HookConstant { Value: 0m };
                }))
                return false;
        }
        if (!runs) return true;
        var amounts = step switch
        {
            FlashStep { Unknown: null } => Array.Empty<HookValue>(),
            GainEnergyStep { To: null } energy => new[] { energy.Amount },
            GainBlockStep { To: null } block => new[] { block.Amount, block.Props },
            DamageStep { Target: HookTarget.RandomEnemy or HookTarget.AllEnemies, NoDealer: false, FromThisCard: false, InScreenOrder: false } damage when !enemiesHaveBlock
                => new[] { damage.Amount, damage.Props },
            _ => null,
        };
        // A player's own: an enemy's block would change which hits get through, and its other effects aim the other way.
        if (amounts == null || !Who.IsPlayer(reader.Owner)) return false;
        // Its condition known on every play at every value; at most one counter read (any other field stays as it is in the set).
        if (conditions.Any(list => list.Any(condition => condition is not HookConstant))) return false;
        var countersRead = fields.Where(counters.ContainsKey).ToList();
        if (countersRead.Count > 1) return false;
        Counter? counter = countersRead.Count == 1 ? counters[countersRead[0]] : null;
        string? movingRuns = null, movingAmounts = null;
        for (var i = 0; i < candidates.Count; i++)
        {
            reader.Begin(program.Hook, candidates[i].Play);
            var amountText = new List<string>();
            foreach (var amount in amounts)
            {
                if (!SameAtEveryValue(reader, amount, counters, MovedEarlier(counters, at, index, i), out var text)) return false;
                amountText.Add(text);
            }
            if (counter == null) continue;
            var ranText = string.Join(",", conditions[i].Select(condition => ((HookConstant)condition).Value != 0m ? "1" : "0"));
            if (!counter.Moves[i])
            {
                // On a play that doesn't move its counter it never runs: which value it would see there depends on the order.
                if (ranText.Contains('1')) return false;
                continue;
            }
            var amountsJoined = string.Join("|", amountText);
            if ((movingRuns ??= ranText) != ranText || (movingAmounts ??= amountsJoined) != amountsJoined) return false;
        }
        return true;
    }

    /// <summary>The counters stored earlier in the same hook as the step, on a play that moves them: the step sees each one moved already.</summary>
    private static HashSet<string>? MovedEarlier(Dictionary<string, Counter> counters, int at, int index, int candidate)
    {
        HashSet<string>? moved = null;
        foreach (var (field, counter) in counters)
            if (counter.Program == at && counter.Step < index && counter.Moves[candidate]) (moved ??= new HashSet<string>(StringComparer.Ordinal)).Add(field);
        return moved;
    }

    private static bool SameAtEveryValue(Reader reader, HookValue value, Dictionary<string, Counter> counters, HashSet<string>? moved) =>
        SameAtEveryValue(reader, value, counters, moved, out _);

    /// <summary>
    /// The value is the same at every value its fields can take in the set (a constant, or the same reading of facts the plays keep), with nothing in it
    /// the plays change: its text then.
    /// </summary>
    private static bool SameAtEveryValue(Reader reader, HookValue value, Dictionary<string, Counter> counters, HashSet<string>? moved, out string text)
    {
        string? first = null;
        var same = true;
        var assigned = EachAssignment(reader, FieldsRead(value), moved, () =>
        {
            var residual = reader.Residual(value);
            var written = Kept(residual) ? Text(residual) : null;
            if (written == null || (first ??= written) != written) same = false;
        });
        text = first ?? "";
        return assigned && same && first != null;
    }

    /// <summary>
    /// Runs <paramref name="each"/> at every combination of the values the fields can take in the set (a counter's reach, from its first move where
    /// <paramref name="moved"/> names it; any other field where it is): false where there are too many.
    /// </summary>
    private static bool EachAssignment(Reader reader, IReadOnlyList<string> fields, HashSet<string>? moved, Action each)
    {
        var values = fields.Select(field => reader.Reach.TryGetValue(field, out var reach)
            ? moved != null && moved.Contains(field) ? reach[1..] : reach
            : new[] { reader.Field(field) }).ToArray();
        var combinations = 1L;
        foreach (var list in values) combinations *= list.Length;
        if (combinations > MostAssignments) return false;
        if (combinations == 0) return true;
        var indexes = new int[fields.Count];
        while (true)
        {
            reader.Assigned.Clear();
            for (var i = 0; i < fields.Count; i++) reader.Assigned[fields[i]] = values[i][indexes[i]];
            each();
            var next = 0;
            while (next < fields.Count && ++indexes[next] == values[next].Length) indexes[next++] = 0;
            if (next == fields.Count) return true;
        }
    }

    /// <summary>The model's own fields a value reads.</summary>
    private static List<string> FieldsRead(HookValue? value)
    {
        var fields = new List<string>();
        void Walk(HookValue? item)
        {
            switch (item)
            {
                case HookField field:
                    if (!fields.Contains(field.Field)) fields.Add(field.Field);
                    break;
                case HookMath math: Walk(math.Left); Walk(math.Right); break;
                case HookNot not: Walk(not.Inner); break;
                case HookTest test: Walk(test.Test); break;
                case HookBound bound: Walk(bound.Value); break;
                case HookWays ways:
                    foreach (var way in ways.Ways) { Walk(way.When); Walk(way.Value); }
                    break;
            }
        }
        Walk(value);
        return fields;
    }

    private static bool ReadsField(HookValue? value) => FieldsRead(value).Count > 0;

    /// <summary>What's left of a value once what's known is put in reads only facts the plays keep (ReadModel.KeptFacts): no other fact, no log, no list.</summary>
    private static bool Kept(HookValue value) => value switch
    {
        HookConstant => true,
        HookFactValue fact => ReadModel.KeptFacts.Contains(fact.Fact),
        HookMath math => Kept(math.Left) && Kept(math.Right),
        HookNot not => Kept(not.Inner),
        HookWays ways => ways.Ways.All(way => Kept(way.When) && Kept(way.Value)),
        HookBound bound => Kept(bound.Value),
        _ => false,
    };

    /// <summary>A residual's text: two the same say the same of the same facts.</summary>
    private static string Text(HookValue value) => value switch
    {
        HookConstant constant => constant.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        HookFactValue fact => $"{fact.Fact}[{fact.Of}|{fact.Creature}|{fact.Other}]",
        HookMath math => $"({Text(math.Left)} {math.Operation} {Text(math.Right)})",
        HookNot not => $"!{Text(not.Inner)}",
        HookWays ways => "ways{" + string.Join("; ", ways.Ways.Select(way => $"{Text(way.When)} => {Text(way.Value)}")) + "}",
        HookBound bound => Text(bound.Value),
        _ => value.GetType().Name,
    };

    /// <summary>
    /// A model's values asked with what's known put in: its numbers, its fields at the values assigned, and the facts of the play the hook carries (its
    /// owner, type and tags); every other fact left as it is.
    /// </summary>
    private sealed class Reader
    {
        private readonly ReadModel _model;
        private readonly SimState _state;
        private readonly int _owner;
        private HookName _hook;

        /// <summary>Whose model it is.</summary>
        public int Owner => _owner;
        private SimCardPlay? _play;

        public Reader(ReadModel model, SimState state, int owner)
        {
            _model = model;
            _state = state;
            _owner = owner;
        }

        /// <summary>The values each counter can take in the set (the first where it is now).</summary>
        public readonly Dictionary<string, decimal[]> Reach = new(StringComparer.Ordinal);

        /// <summary>The fields' values the values are asked at.</summary>
        public readonly Dictionary<string, decimal> Assigned = new(StringComparer.Ordinal);

        public void Begin(HookName hook, SimCardPlay? play)
        {
            _hook = hook;
            _play = CarriesPlay(hook) ? play : null;
            Assigned.Clear();
        }

        /// <summary>A field where it is now (one never stored at its start value), as ReadModel reads it.</summary>
        public decimal Field(string field)
        {
            var fields = SimEngine.FieldsOf(_state, _owner);
            var key = _model.FieldKey(field);
            return fields.Has(key) ? fields[key] : StartOf(field);
        }

        private decimal StartOf(string field)
        {
            foreach (var value in _model.Spec.Values())
                if (value is HookField read && read.Field == field) return read.Canonical;
            return 0m;
        }

        public HookValue Residual(HookValue value)
        {
            switch (value)
            {
                case HookConstant:
                    return value;
                case HookVar variable:
                    return new HookConstant(SimEngine.VarValue(_state, _owner, _model.Name, variable.Key, variable.Canonical));
                case HookField field:
                    return Assigned.TryGetValue(field.Field, out var assigned) ? new HookConstant(assigned) : value;
                case HookFactValue fact:
                    return Known(fact) is { } known ? new HookConstant(known) : value;
                case HookTest test:
                    return Residual(test.Test);
                // A binding read (decision #777): what's left of its value.
                case HookBound bound:
                    return Residual(bound.Value);
                case HookNot not:
                    return Residual(not.Inner) is HookConstant { Value: var inner } ? new HookConstant(inner == 0m ? 1m : 0m) : new HookNot(Residual(not.Inner));
                case HookMath math:
                    return Math(math);
                case HookWays ways:
                {
                    var kept = new List<HookWay>();
                    foreach (var way in ways.Ways)
                    {
                        var when = Residual(way.When);
                        if (when is HookConstant { Value: 0m }) continue;
                        kept.Add(new HookWay(when, Residual(way.Value)));
                        if (when is HookConstant) break;
                    }
                    if (kept.Count == 0) return new HookConstant(0m);
                    return kept[0].When is HookConstant ? kept[0].Value : new HookWays(kept);
                }
                default:
                    return value; // a log, a list, a local: not a fact the plays keep (Kept)
            }
        }

        private HookValue Math(HookMath math)
        {
            var left = Residual(math.Left);
            switch (math.Operation)
            {
                case HookOperation.And when left is HookConstant { Value: 0m }:
                    return new HookConstant(0m);
                case HookOperation.Or when left is HookConstant { Value: not 0m }:
                    return new HookConstant(1m);
            }
            var right = Residual(math.Right);
            if (left is HookConstant { Value: var leftValue } && right is HookConstant { Value: var rightValue })
                return new HookConstant(Compute(math.Operation, leftValue, rightValue));
            return math.Operation switch
            {
                HookOperation.And when right is HookConstant { Value: 0m } => new HookConstant(0m),
                HookOperation.Or when right is HookConstant { Value: not 0m } => new HookConstant(1m),
                _ => new HookMath(math.Operation, left, right),
            };
        }

        /// <summary>As ReadModel computes it (CompileMath).</summary>
        private static decimal Compute(HookOperation operation, decimal left, decimal right) => operation switch
        {
            HookOperation.Add => left + right,
            HookOperation.Subtract => left - right,
            HookOperation.Multiply => left * right,
            HookOperation.Divide => right != 0m ? left / right : 0m,
            HookOperation.Remainder => right != 0m ? left % right : 0m,
            HookOperation.Equal => left == right ? 1m : 0m,
            HookOperation.NotEqual => left != right ? 1m : 0m,
            HookOperation.Less => left < right ? 1m : 0m,
            HookOperation.LessOrEqual => left <= right ? 1m : 0m,
            HookOperation.Greater => left > right ? 1m : 0m,
            HookOperation.GreaterOrEqual => left >= right ? 1m : 0m,
            HookOperation.And => left != 0m && right != 0m ? 1m : 0m,
            HookOperation.Min => System.Math.Min(left, right),
            HookOperation.Max => System.Math.Max(left, right),
            HookOperation.Power => (decimal)System.Math.Pow((double)left, (double)right),
            _ => left != 0m || right != 0m ? 1m : 0m,
        };

        /// <summary>
        /// A fact known for every play of the set: the play's owner, type and tags where the hook carries the play (an auto-play spends nothing), and
        /// that a player's model is never a hit's target in it; and how many enemies can be hit, the same all through.
        /// </summary>
        private decimal? Known(HookFactValue fact)
        {
            if (_play is { } play)
                switch (fact.Fact)
                {
                    case HookFact.PlayIsOwners: return play.Owner == _owner ? 1m : 0m;
                    case HookFact.CardType: return (int)play.Card.Type;
                    case HookFact.CardTag when EnumNames.TryParse<SimCardTag>(fact.Of, out var tag): return play.Card.Is(tag) ? 1m : 0m;
                    case HookFact.PlayIsAutoPlay: return 1m;
                    case HookFact.PlayEnergySpent or HookFact.PlayStars: return 0m;
                }
            // Only a kill changes how many enemies can be hit in such a set (it applies no power), and one whose plays kill is followed in every order again.
            if (fact.Fact == HookFact.HittableEnemyCount && !_state.AnyEnemyLossNotFollowed()) return _state.Targetable.Count();
            if (fact.Fact == HookFact.TargetIsOwner && Who.IsPlayer(_owner) && OnTheHitsTarget(_hook)) return 0m;
            return null;
        }
    }
}
