using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using Sts2Mods.Core.Game;
using Applied = SpireQoL.Sim.MovePowers.Applied;

namespace SpireQoL.Sim;

/// <summary>
/// Moves whose powers depend on a branch the game takes from state a player can see (decision #109): each one's rule picks the powers
/// of the branch that will run, from the monster now. Every move whose code applies a power on only some branches (MovePowers:
/// Branches.OnEveryPath) has a rule here or a reviewed reason in <see cref="Reviewed"/>; the catalog scan (MoveBranchTests) checks
/// that against every monster in the installed game, and each rule's <see cref="Rule.Shape"/> against the move's code, so a game
/// update that changes a move fails the test instead of showing the wrong powers.
/// </summary>
internal static class MoveBranches
{
    /// <summary>
    /// A move's rule. <see cref="Shape"/>: the powers its code applies, in order (as MovePowers reads them), which the rule's indexes
    /// refer to. <see cref="Pick"/>: from the monster and every applied power (in that order, amounts read), the ones that land.
    /// </summary>
    internal sealed record Rule(string[] Shape, Func<MonsterModel, IReadOnlyList<MovePowers.Applied>, IEnumerable<MovePowers.Applied>> Pick);

    /// <summary>The Dread ascension (AscensionHelper.IsDread): beta only (decision #163); main has no Dread.</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool IsDreadRun() => MegaCrit.Sts2.Core.Helpers.AscensionHelper.IsDread();

    private static readonly Func<bool>? IsDread = BetaOnly.Gate<Func<bool>>(IsDreadRun);

    /// <summary>The run is on the Dread ascension (false on main, which has none).</summary>
    internal static bool DreadRun => IsDread?.Invoke() == true;

    /// <summary>Rules by the move's perform method: "Monster.Method". Each reads only what a player sees (decision #72).</summary>
    internal static readonly Dictionary<string, Rule> Rules = new()
    {
        // Dampen on a target that doesn't have it yet (one that does only adds the caster): yours decides what's shown.
        ["MagiKnight.DampenMove"] = new(new[] { nameof(DampenPower) }, (monster, all) => Sts2State.Me?.Creature.HasPower<DampenPower>() == true ? Array.Empty<Applied>() : all),
        // Strength to every ally but herself: 1, or 2 at the Dread ascension (a local, so the code's amount can't be read).
        ["Queen.BurnBrightForMeMove"] = new(new[] { nameof(StrengthPower) }, (monster, all) =>
            monster.Creature.CombatState is { } combat && combat.Enemies.Any(creature => creature != monster.Creature && creature.IsAlive)
                ? new[] { all[0] with { Amount = IsDread?.Invoke() == true ? 2 : 1 } }
                : Array.Empty<Applied>()),
        // A loop over the move's targets, which always include you: every one of them gets it (its Sandpit made first, its Target set).
        ["TheInsatiable.LiquifyMove"] = new(new[] { nameof(SandpitPower) }, (_, all) => all),
        // One Swipe for each card it steals: one from each target's draw and discard piles, which are never both empty in a fight.
        ["ThievingHopper.ThieveryMove"] = new(new[] { nameof(SwipePower) }, (_, all) => all),
    };

    /// <summary>Moves with branch powers left as Maybe on purpose, and why (the scan's reviewed list).</summary>
    internal static readonly Dictionary<string, string> Reviewed = new();

    internal static string Key(MethodInfo perform) => $"{perform.DeclaringType?.Name}.{perform.Name}";

    /// <summary>
    /// The powers that land: read from the move's code where it can be (FromCode), else by the move's rule when its shape still matches; null
    /// otherwise (the caller shows Maybe).
    /// </summary>
    public static IReadOnlyList<MovePowers.Applied>? Settle(MonsterModel monster, MethodInfo perform, IReadOnlyList<MovePowers.Applied> all)
    {
        if (FromCode(monster, perform, all) is { } read) return read;
        if (!Rules.TryGetValue(Key(perform), out var rule) || !rule.Shape.SequenceEqual(all.Select(applied => applied.Power.Name))) return null;
        try { return rule.Pick(monster, all).Select(applied => applied with { Maybe = false }).ToList(); }
        catch { return null; }
    }

    /// <summary>
    /// The powers that land, read from the move's code (decision #377): its program's PowerCmd.Apply&lt;T&gt; steps, one for each power applied in the
    /// same order, each on its condition asked of the monster now (ProgramEvaluator.Holds: its own powers, its side, the run's ascension), as the
    /// rules picked them; an amount the IL reading couldn't give (a local) is its argument worked out now; a field of its own the move stores before
    /// it tests it (Test Subject's Respawns++) tested as the store leaves it (decision #568). Null where a condition can't be told now, or the steps
    /// don't match: the rule, or Maybe, then.
    /// </summary>
    internal static IReadOnlyList<MovePowers.Applied>? FromCode(MonsterModel monster, MethodInfo perform, IReadOnlyList<MovePowers.Applied> all)
    {
        try
        {
            if (ReadableSteps(perform, all.Select(applied => applied.Power.Name).ToList()) is not { } read) return null;
            var (program, applies, stores, counted) = read;
            var board = Procs.Programs.ProgramBoard.Of(monster);
            // A count of its own the move stores before it tests it (Test Subject's Respawns++, then its switch): the test reads what the store
            // leaves, its value worked out from the monster now.
            var counts = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var store in stores)
            {
                if (Procs.Programs.ProgramEvaluator.Value(store.Value, board, program) is not { } stored) return null;
                counts[store.Field] = Convert.ToInt64(stored, System.Globalization.CultureInfo.InvariantCulture);
            }
            var landing = new List<MovePowers.Applied>();
            for (var index = 0; index < applies.Count; index++)
            {
                var apply = applies[index];
                // One in a counter loop (decision #595: Ovicopter's Minion on each egg it lays): it lands where the loop runs a round, its bound worked out
                // now, and its condition holds for the first round, asked now as it is below (a round's condition reads no counter: ReadableSteps).
                if (counted.TryGetValue(apply, out var bound))
                {
                    if (Procs.Programs.ProgramEvaluator.Number(bound.Right, board, program) is not { } most) return null;
                    if ((int)most + (bound.Operator == Procs.Programs.Comparison.LessOrEqual ? 1 : 0) <= 0) continue;
                }
                if (apply.Condition is { } asked)
                {
                    var condition = counts.Count == 0 ? asked : asked.Map(value => value is Procs.Programs.QueryValue { Of: Procs.Programs.NamedValue { Name: "this" } } own
                        && counts.TryGetValue(own.Name, out var count) ? new Procs.Programs.ConstantValue(count) : null);
                    if (Procs.Programs.ProgramEvaluator.Holds(condition, board, program) is not { } holds) return null;
                    if (!holds) continue;
                }
                var amount = all[index].Amount;
                if (amount == null && apply.Values.Count > 2)
                    amount = Procs.Programs.ProgramEvaluator.Value(apply.Values[2], board, program) switch { decimal number => number, int number => number, _ => null };
                if (amount == null) return null; // an amount neither reading gives: not read here
                landing.Add(all[index] with { Amount = amount, Maybe = false });
            }
            return landing;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// A move whose branch powers FromCode reads (decision #377), known from its code alone (the scan's: MoveBranchTests): its program read whole, each
    /// PowerCmd.Apply&lt;T&gt; outside a loop, or in a counter loop at its top level (decision #595: SimAdapter.CountedBound, its condition reading no counter),
    /// one for each of <paramref name="powers"/> in order, a condition reading a field of its own the move stores only where that store is the move's one
    /// store to it, made first on every way through (decision #568: Test Subject's Respawns).
    /// </summary>
    internal static bool Readable(MethodInfo perform, IReadOnlyList<string> powers) => ReadableSteps(perform, powers) != null;

    private static (Procs.Programs.ModelProgram Program, List<Procs.Programs.CommandStep> Applies, List<Procs.Programs.StoreStep> Stores,
        IReadOnlyDictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue> Counted)? ReadableSteps(MethodInfo perform, IReadOnlyList<string> powers)
    {
        if (perform.DeclaringType is not { } owner) return null;
        var program = Procs.Programs.ModelPrograms.Of(owner, perform.Name);
        if (program.Unknowns.Any()) return null;
        static bool IsApply(Procs.Programs.ProgramStep step) => step is Procs.Programs.CommandStep { Command.FullName: "PowerCmd.Apply" };
        // Each outside a loop: one in a loop (Queen's Strength for each ally) runs as many times as its loop does, which this can't tell. But one in a loop
        // over the move's targets, on each of them, with no condition (Spectral Knight's Hex: decision #481): the targets are every player's creature
        // (MonsterModel.PerformMove: combatState.PlayerCreatures), so it lands on you once.
        var targets = perform.GetParameters() is [{ Name: { } targetsName }] ? targetsName : null;
        bool IsTargets(Procs.Programs.ProgramValue? items) => targets != null
            && (items is Procs.Programs.ParameterValue parameter && parameter.Name == targets || items is Procs.Programs.NamedValue named && named.Name == targets);
        bool OnEachTarget(Procs.Programs.ProgramStep step) => step is Procs.Programs.LoopStep { Condition: null } loop && IsTargets(loop.Items)
            && loop.Body.All(inner => IsApply(inner) && inner is Procs.Programs.CommandStep { Condition: null, Values: [_, Procs.Programs.NamedValue { Name: "each" }, ..] });
        // One in a counter loop at the move's top level (decision #595: for (i = 0; i < 3; i++), Ovicopter's Lay Eggs), no loop inside it: it lands where
        // the loop runs a round and its condition holds for the first (FromCode), so long as that condition reads no counter.
        var counted = new Dictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue>(ReferenceEqualityComparer.Instance);
        foreach (var step in program.Steps)
            if (step is Procs.Programs.LoopStep { Condition: null } countedLoop && SimAdapter.CountedBound(countedLoop) is { } bound
                && countedLoop.Body.All(inner => inner is not Procs.Programs.LoopStep))
                foreach (var inner in countedLoop.Body.Where(IsApply).Cast<Procs.Programs.CommandStep>())
                {
                    if (inner.Condition?.Literals.Any(literal => literal.Test.Parts().Any(part => part.Equals(bound.Left))) == true) return null;
                    counted[inner] = bound;
                }
        var applies = program.Steps.SelectMany(step => OnEachTarget(step) || step is Procs.Programs.LoopStep && counted.Count > 0 && ((Procs.Programs.LoopStep)step).Body.Any(inner => inner is Procs.Programs.CommandStep command && counted.ContainsKey(command))
                ? ((Procs.Programs.LoopStep)step).Body : new[] { step })
            .Where(IsApply).Cast<Procs.Programs.CommandStep>().ToList();
        if (program.All().Count(IsApply) != applies.Count) return null;
        if (applies.Count != powers.Count || applies.Where((apply, index) => apply.Command.GenericArguments is not [var power] || power != powers[index]).Any()) return null;
        // A test of a field of its own the move stores (Test Subject's Respawns, counted up before its switch): asked now, it would read the count before,
        // so it reads what the store leaves (FromCode), where that store is the move's only one to the field, made on every way through (no condition,
        // outside any loop) before any of its applications. Any other: not read here.
        var stores = program.All().OfType<Procs.Programs.StoreStep>().ToList();
        var tested = applies.SelectMany(apply => apply.Condition?.Literals ?? Enumerable.Empty<Procs.Programs.ConditionLiteral>())
            .SelectMany(literal => literal.Test.Parts()).OfType<Procs.Programs.QueryValue>()
            .Where(own => own.Of is Procs.Programs.NamedValue { Name: "this" } && stores.Any(store => store.Field == own.Name)).Select(own => own.Name)
            .ToHashSet(StringComparer.Ordinal);
        var firstApply = applies.Count == 0 ? int.MaxValue : applies.Min(apply => apply.Offset);
        var kept = new List<Procs.Programs.StoreStep>();
        foreach (var field in tested)
        {
            var toField = stores.Where(store => store.Field == field).ToList();
            if (toField is not [var only] || only.Condition != null || !program.Steps.Contains(only) || only.Offset > firstApply) return null;
            kept.Add(only);
        }
        return (program, applies, kept, counted);
    }
}