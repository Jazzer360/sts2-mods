using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The model reader takes a state machine's resume (the switch on its state as MoveNext starts, the compiler's dispatch) as no way into a loop: a local
/// stored once later in a loop's round than a read is that round's value only from an earlier round, unless a way into the loop runs to the read
/// without the store, and the dispatch's jumps aren't counted among those ways (decision #800, FirstRoundMissesStore). That holds while every dispatch
/// jump into a loop lands where a round had suspended (an await's resume, or a try block's own dispatch on the way to one), which is how the compiler
/// builds them today. Held on every state machine of both branches' code: a compiler that builds them another way fails here, before a store is read
/// as reaching a round it can't.
/// </summary>
public class StateMachineResumeTests(ITestOutputHelper output)
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private static IEnumerable<Type> WithNested(Type type) => new[] { type }.Concat(type.GetNestedTypes(All).SelectMany(WithNested));

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryResumeIntoALoopLandsWhereARoundSuspended(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var machines = code.Assembly.GetTypes().Where(type => !type.IsNested).SelectMany(WithNested)
            .Where(type => type.GetFields(All).Any(field => field.Name == "<>1__state")).ToList();
        var atResumes = 0;
        var issues = new List<string>();
        foreach (var machine in machines)
        {
            if (machine.GetMethods(All).FirstOrDefault(method => method.Name == "MoveNext") is not { } moveNext) continue;
            (int AtResumes, IReadOnlyList<(int Jump, int Landing)> Elsewhere) found;
            try { found = ProgramReader.DispatchesIntoLoops(moveNext, code.Read); }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or BadImageFormatException) { continue; }
            atResumes += found.AtResumes;
            issues.AddRange(found.Elsewhere.Select(jump => $"{machine.DeclaringType?.Name}.{machine.Name}: the dispatch at IL_{jump.Jump:X4} lands in a loop at IL_{jump.Landing:X4}, not at an await's resume"));
        }
        output.WriteLine($"{branch}: {machines.Count} state machines, {atResumes} resumes into a loop");
        Assert.True(issues.Count == 0, $"{branch}: {issues.Count} resumes land in a loop where no round suspended (FirstRoundMissesStore takes none as a way in):\n" + string.Join("\n", issues.Take(20)));
        // Resumes into loops are many (every await in a loop): none found would mean the dispatch or the loops are no longer found, and this held nothing.
        Assert.True(atResumes > 0, $"{branch}: no resume into a loop found among {machines.Count} state machines");
    }
}
