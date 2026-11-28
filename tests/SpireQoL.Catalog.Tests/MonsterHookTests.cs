using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A monster's hook bodies read as programs (decision #195) hold its coverage ledger entry to its code: a hook whose program changes nothing a
/// prediction reads (no command; stores only to state no move, no conditional branch reads) must be an ignore, and a hook that does
/// change something (a command such as SetMoveImmediate, a store a move or a branch reads) must name it in the entry, so a reviewed reason
/// written by eye can't drift from what the code does.
/// </summary>
public class MonsterHookTests
{
    private static readonly MethodInfo Generate = typeof(MonsterModel).GetMethod("GenerateMoveStateMachine", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>What a monster's moves and conditional branches read of its own state (each property or field named on "this").</summary>
    private static HashSet<string> ReadByItsMoves(Type type)
    {
        var read = new HashSet<string>(StringComparer.Ordinal);
        void Add(IEnumerable<ProgramValue> values)
        {
            foreach (var part in values.SelectMany(value => value.Parts()))
                if (part is QueryValue { Of: NamedValue { Name: "this" } } own) read.Add(own.Name);
        }
        foreach (var move in MonsterCode.Moves(type))
            foreach (var step in ModelPrograms.Of(type, move.Name).All())
                if (step.Condition != null) Add(step.Condition.Literals.Select(literal => literal.Test));
        var canon = ModelDb.All.OfType<MonsterModel>().FirstOrDefault(monster => monster.GetType() == type);
        if (canon == null) return read;
        if (Generate.Invoke(canon.ToMutable(), null) is not MonsterMoveStateMachine machine) return read;
        foreach (var branchState in machine.States.Values.OfType<ConditionalBranchState>())
            foreach (var (_, lambda) in MoveConditions.BranchesOf(branchState))
                if (lambda != null) Add(ProgramReader.ReadReturned(type, lambda.Method, RuntimeCode.Read).Literals.Select(literal => literal.Test));
        return read;
    }

    [Fact]
    public void EveryMonsterHooksLedgerEntryMatchesWhatItsCodeDoes()
    {
        GameModels.EnsureLoaded();
        var wrong = new List<string>();
        var monsters = CoverageLedger.ByType.Where(entry => typeof(MonsterModel).IsAssignableFrom(entry.Key)).ToList();
        Assert.True(monsters.Count >= 10, $"only {monsters.Count} monsters in the ledger");
        foreach (var (type, entry) in monsters)
        {
            var read = ReadByItsMoves(type);
            var effects = new List<string>();
            foreach (var hook in entry.Hooks.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var program = ModelPrograms.Of(type, hook);
                Assert.Empty(program.Unknowns);
                effects.AddRange(program.Commands.Select(command => command.Command.Name));
                effects.AddRange(program.All().OfType<StoreStep>().Where(store => read.Contains(store.Field)).Select(store => store.Field));
            }
            if (effects.Count == 0 && entry.Status != CoverageLedger.Status.Ignored)
                wrong.Add($"{type.Name}: its hooks change nothing a prediction reads, but its entry is {entry.Status}");
            foreach (var effect in effects.Distinct().Where(effect => !entry.Note.Contains(effect, StringComparison.Ordinal)))
                wrong.Add($"{type.Name}: its hooks' {effect} isn't named in its entry ({entry.Note})");
        }
        Assert.True(wrong.Count == 0, "Monster ledger entries that don't match their hooks' code:\n" + string.Join("\n", wrong));
    }

    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>
    /// A monster's own state only its looks read is left out of its hooks (decision #430): Lagavulin Matriarch's IsShellAwake, which its
    /// AfterDamageReceived sets as its HP falls to half and asks only to open its eyes once, so it's no listener at all; the Queen's HasAmalgamDied, which
    /// her move rules ask, stays. No other class of the game's reads a state left out (the reader looks only in the monster's own class).
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void AStateOnlyItsLooksReadIsLeftOut(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var types = code.Assembly.GetTypes();
        var lagavulin = HookReader.Read(types.Single(type => type.Name == nameof(MegaCrit.Sts2.Core.Models.Monsters.LagavulinMatriarch)), code.Read);
        Assert.Equal(new[] { "Monster.LagavulinMatriarch.IsShellAwake" }, lagavulin.LooksOnlyState);
        Assert.True(lagavulin.Whole);
        Assert.Empty(lagavulin.Spec.Hooks);
        var queen = HookReader.Read(types.Single(type => type.Name == nameof(MegaCrit.Sts2.Core.Models.Monsters.Queen)), code.Read);
        Assert.Empty(queen.LooksOnlyState);
        Assert.Contains(queen.Spec.Steps(), step => step is MonsterStateStep { Field: "Monster.Queen.HasAmalgamDied" });
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var readers = new List<string>();
        foreach (var monster in MonsterCode.Monsters(types))
        {
            var leftOut = HookReader.Read(monster, code.Read).LooksOnlyState;
            if (leftOut.Count == 0) continue;
            var getters = leftOut.Select(field => "get_" + field[(field.LastIndexOf('.') + 1)..]).ToHashSet(StringComparer.Ordinal);
            var own = new[] { monster }.Concat(SpireQoL.Procs.CardCode.NestedTypes(monster)).ToHashSet();
            foreach (var type in types.Where(type => !own.Contains(type)))
                foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
                {
                    List<CodeOp> ops;
                    try { ops = code.Read(method); }
                    catch { continue; }
                    if (ops.Any(instruction => instruction.IsCall && instruction.Member is { } called && called.DeclaringType == monster.Name && getters.Contains(called.Name)))
                        readers.Add($"{monster.Name}'s {string.Join(", ", leftOut)} read in {type.Name}.{method.Name}");
                }
        }
        Assert.True(readers.Count == 0, branch + ": a monster's state the reader leaves out as only its looks' read by another class:\n" + string.Join("\n", readers));
    }
}
