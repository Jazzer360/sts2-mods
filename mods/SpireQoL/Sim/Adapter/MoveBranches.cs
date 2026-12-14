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
    /// <paramref name="later"/> (a later move, Intent Forecast: decision #841): nothing is asked of the monster now, which may change before it moves.
    /// A test is answered only where it holds the same whenever the move is made (AsTheMoveIsMade: the fight live, the monster alive before any step of
    /// its move can hurt it); a power on the creature the move adds, on the add's own test (SimAdapter.LandsWithItsCreature: Ovicopter's Minion on each
    /// egg), lands where the projection of the move's turn has it add one (<paramref name="creaturesAdded"/>, decision #846; null: not known). A condition
    /// with any other test left, a count of its own the move stores, a loop's bound that isn't a constant, or an amount the IL reading didn't give (or that
    /// a move before it changes, nulled by the caller), and the move isn't settled here.
    /// </summary>
    internal static IReadOnlyList<MovePowers.Applied>? FromCode(MonsterModel monster, MethodInfo perform, IReadOnlyList<MovePowers.Applied> all, bool later = false,
        int? creaturesAdded = null)
    {
        try
        {
            if (ReadableSteps(perform, all.Select(applied => applied.Power.Name).ToList()) is not { } read) return null;
            var (program, applies, stores, counted) = read;
            if (later) return Later(program, applies, stores, counted, all, creaturesAdded);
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
    /// FromCode for a later move (decision #841): each application's condition answered as the move is made (AsTheMoveIsMade), with nothing asked of
    /// the monster now. A test left that only the board then can answer is answered for a power on the creature the move adds, on the add's own test
    /// (Ovicopter's Minion on each egg it lays on a free slot): it lands where the projection has the move add a creature (<paramref name="creaturesAdded"/>,
    /// decision #846). Null where any other test is left, where that number isn't known, where the move stores a count of its own it tests, where a
    /// counter loop's bound isn't a constant, or where an amount isn't the IL reading's.
    /// </summary>
    private static IReadOnlyList<MovePowers.Applied>? Later(Procs.Programs.ModelProgram program, List<Procs.Programs.CommandStep> applies,
        List<Procs.Programs.StoreStep> stores, IReadOnlyDictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue> counted, IReadOnlyList<MovePowers.Applied> all,
        int? creaturesAdded)
    {
        bool? WithItsCreature(Procs.Programs.CommandStep apply) => creaturesAdded is { } added && SimAdapter.LandsWithItsCreature(apply, program) ? added > 0 : null;
        if (LandingLater(program, applies, stores, counted, WithItsCreature) is not { } landing || landing.Any(index => all[index].Amount == null)) return null;
        return landing.Select(index => all[index] with { Maybe = false }).ToList();
    }

    /// <summary>
    /// Which of a move's power applications land whenever it's made (decision #841), by their place among <paramref name="powers"/> (the powers it
    /// applies, in order, as MovePowers reads them), for a move's program read from either branch's code; null where that isn't settled (Later).
    /// </summary>
    internal static IReadOnlyList<int>? LandingLater(Procs.Programs.ModelProgram program, string? targets, IReadOnlyList<string> powers) =>
        ReadableSteps(program, targets, powers) is var (read, applies, stores, counted) ? LandingLater(read, applies, stores, counted, left: _ => null) : null;

    /// <summary>
    /// LandingLater on a move's read steps: each application's condition answered as the move is made (AsTheMoveIsMade); one with a test left after that
    /// is asked of <paramref name="left"/> (decision #846: a power on the creature the move adds, answered by the projection), null where it can't answer,
    /// and only where no step before it can hurt the monster (CantHurt: the projection follows no enemy's HP past the enemy turn ending yours).
    /// </summary>
    private static IReadOnlyList<int>? LandingLater(Procs.Programs.ModelProgram program, List<Procs.Programs.CommandStep> applies,
        List<Procs.Programs.StoreStep> stores, IReadOnlyDictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue> counted,
        Func<Procs.Programs.CommandStep, bool?> left)
    {
        if (stores.Count > 0) return null;
        var steps = program.All().ToList();
        var landing = new List<int>();
        for (var index = 0; index < applies.Count; index++)
        {
            var apply = applies[index];
            if (counted.TryGetValue(apply, out var bound))
            {
                if (bound.Right is not Procs.Programs.ConstantValue { Value: var most }) return null;
                if ((int)most + (bound.Operator == Procs.Programs.Comparison.LessOrEqual ? 1 : 0) <= 0) continue;
            }
            if (apply.Condition is { } asked)
            {
                var unhurt = steps.TakeWhile(step => !ReferenceEquals(step, apply)).All(CantHurt);
                var answered = asked.Answered(test => AsTheMoveIsMade(test, unhurt));
                if (answered.IsNever) continue;
                if (!answered.IsAlways)
                {
                    // Only where nothing before it can hurt the monster (Fabricating Strike's attack, which Thorns may answer with a kill, stays unsettled).
                    if (!unhurt || left(apply) is not { } holds) return null;
                    if (!holds) continue;
                }
            }
            landing.Add(index);
        }
        return landing;
    }

    /// <summary>
    /// A test a move's code makes, answered as it holds whenever the move is made (decision #841): the fight is live (a test fixed for the fight,
    /// SimAdapter.FixedForTheFightHolds: CombatState.IsLiveCombat, as a move is only made in the live fight), and the monster is alive (its own
    /// Creature.IsDead false, IsAlive true: a dead monster makes no move) where <paramref name="unhurt"/>, no step of its move before the test can hurt it
    /// (its attack, which Thorns may answer: Fabricating Strike's SpawnBot is asked after it, decision #760). Null for any other test.
    /// </summary>
    internal static bool? AsTheMoveIsMade(Procs.Programs.ProgramValue test, bool unhurt)
    {
        if (SimAdapter.FixedForTheFightHolds(test) is { } fixedHolds) return fixedHolds;
        if (!unhurt) return null;
        if (MoveConditions.IsItsOwnDeathTest(test)) return false;
        return MoveConditions.IsItsOwnLifeTest(test) ? true : null;
    }

    /// <summary>
    /// The game's commands that change a creature's HP (damage, a kill, a heal, HP or max HP set, gained or lost), read from CreatureCmd's code in the running
    /// game and the helpers it calls, once a launch (HpCommands, decisions #845, #847): a move's step that may hurt its monster, besides an attack (DamageCmd's,
    /// which a power may answer with damage: Thorns'). Read at load (SimAdapter.ReadFightCode); empty where it can't be read, so nothing is taken for one that
    /// can't hurt.
    /// </summary>
    internal static IReadOnlySet<string> HpChanging => HpChangingRead.Value;

    private static readonly Lazy<IReadOnlySet<string>> HpChangingRead = new(() =>
    {
        try
        {
            return HpCommands.Of(typeof(MegaCrit.Sts2.Core.Commands.CreatureCmd), typeof(MegaCrit.Sts2.Core.Entities.Creatures.Creature),
                new[] { nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature.CurrentHp), nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature.MaxHp) }, Procs.Programs.RuntimeCode.Read);
        }
        catch (Exception exception)
        {
            ModEntry.Log.Warn($"[sim] the game's HP commands couldn't be read: {exception.GetType().Name}: {exception.Message}");
            return new HashSet<string>(StringComparer.Ordinal);
        }
    });

    /// <summary>
    /// A step of a move that can't hurt its monster: a store, a loop (its body's steps are asked each), a card made, a flash, or a game command that isn't
    /// an attack nor changes a creature's HP. A call the reader doesn't follow, or a card's action, may: so may an unread step.
    /// </summary>
    private static bool CantHurt(Procs.Programs.ProgramStep step) => step switch
    {
        Procs.Programs.CommandStep command => !command.Command.FullName.StartsWith("DamageCmd.", StringComparison.Ordinal) && HpChanging.Count > 0 && !HpChanging.Contains(command.Command.FullName),
        Procs.Programs.StoreStep or Procs.Programs.LoopStep or Procs.Programs.DataStep or Procs.Programs.ParameterListStep or Procs.Programs.CreateStep or Procs.Programs.FlashCall => true,
        _ => false,
    };

    /// <summary>
    /// A move whose branch powers FromCode reads (decision #377), known from its code alone (the scan's: MoveBranchTests): its program read whole, each
    /// PowerCmd.Apply&lt;T&gt; outside a loop, or in a counter loop at its top level (decision #595: SimAdapter.CountedBound, its condition reading no counter),
    /// one for each of <paramref name="powers"/> in order, a condition reading a field of its own the move stores only where that store is the move's one
    /// store to it, made first on every way through (decision #568: Test Subject's Respawns).
    /// </summary>
    internal static bool Readable(MethodInfo perform, IReadOnlyList<string> powers) => ReadableSteps(perform, powers) != null;

    private static (Procs.Programs.ModelProgram Program, List<Procs.Programs.CommandStep> Applies, List<Procs.Programs.StoreStep> Stores,
        IReadOnlyDictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue> Counted)? ReadableSteps(MethodInfo perform, IReadOnlyList<string> powers) =>
        perform.DeclaringType is { } owner
            ? ReadableSteps(Procs.Programs.ModelPrograms.Of(owner, perform.Name), perform.GetParameters() is [{ Name: { } targetsName }] ? targetsName : null, powers)
            : null;

    /// <summary>ReadableSteps of a move's program, read from either branch's code (decision #841: the catalog's branch tests), its targets parameter named.</summary>
    private static (Procs.Programs.ModelProgram Program, List<Procs.Programs.CommandStep> Applies, List<Procs.Programs.StoreStep> Stores,
        IReadOnlyDictionary<Procs.Programs.CommandStep, Procs.Programs.CompareValue> Counted)? ReadableSteps(Procs.Programs.ModelProgram program, string? targets,
        IReadOnlyList<string> powers)
    {
        if (program.Unknowns.Any()) return null;
        static bool IsApply(Procs.Programs.ProgramStep step) => step is Procs.Programs.CommandStep { Command.FullName: "PowerCmd.Apply" };
        // Each outside a loop: one in a loop (Queen's Strength for each ally) runs as many times as its loop does, which this can't tell. But one in a loop
        // over the move's targets, on each of them, with no condition (Spectral Knight's Hex: decision #481): the targets are every player's creature
        // (MonsterModel.PerformMove: combatState.PlayerCreatures), so it lands on you once.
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