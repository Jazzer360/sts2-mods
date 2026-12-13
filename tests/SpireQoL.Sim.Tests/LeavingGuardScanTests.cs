using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// No guard in the simulator declares its variable as it leaves (decisions #810, #811): an <c>if</c> whose condition declares a variable that is assigned
/// only when the condition goes one way (a pattern's variable, <c>x is not { } enemy</c>; an <c>out var</c> after <c>||</c>, <c>&amp;&amp;</c>,
/// <c>??</c>, <c>?:</c> or <c>?.</c>), used after the <c>if</c>, where the exit is what assigns it. Mutation testing (Stryker) can't change such a method:
/// a mutant that removes the exit, flips the <c>is not</c> or turns <c>||</c> into <c>&amp;&amp;</c> leaves the variable unassigned, Stryker traces that
/// build error to no mutant of its own, and rolls back every mutant of the method, which then goes untested while the run reports the tool's error.
/// Declare the variable first (<c>var enemy = x; if (enemy is not { Alive: true }) continue;</c>, an <c>as</c> for a type test, an <c>out var</c> in an
/// <c>if</c> of its own), the same code evaluated in the same order. The scans read every file mutation testing builds mutants of: the simulator's
/// assembly's (tests/SpireQoL.Simulator: Sim/ but its game-facing adapter, and the telemetry and diagnostics files it takes), read from its project.
/// </summary>
public class LeavingGuardScanTests
{
    /// <summary>
    /// The guards left declaring their variable as they leave (the file's path, the member and the variable), with why: a lookup that can't move ahead of
    /// the short-circuit before it (it reads through what the short-circuit tests, or costs what the short-circuit saves).
    /// </summary>
    private static readonly Dictionary<string, string> Left = new(StringComparer.Ordinal)
    {
    };

    /// <summary>
    /// Every file mutation testing builds: the simulator's assembly's (tests/SpireQoL.Simulator's Compile items, each Include less its Exclude). Stryker
    /// makes and builds the mutants of every file of the assembly whatever its run names (decision #810), so a guard in any of them (the telemetry's trace
    /// recorder, the diagnostics' pure rules) rolls its method back in every run and costs it another build. As (its path from the root, its lines).
    /// </summary>
    internal static IEnumerable<(string Path, string[] Lines)> MutatedFiles()
    {
        var root = RepoFiles.Root();
        var project = Path.Combine(root, "tests", "SpireQoL.Simulator", "SpireQoL.Simulator.csproj");
        var folder = Path.GetDirectoryName(project)!;
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in System.Xml.Linq.XDocument.Load(project).Descendants("Compile"))
        {
            var included = Expand(folder, (string?)item.Attribute("Include")).ToList();
            Assert.True(included.Count > 0, $"the simulator's project includes {(string?)item.Attribute("Include")}, which names no file");
            var excluded = ((string?)item.Attribute("Exclude") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).SelectMany(pattern => Expand(folder, pattern)).ToHashSet(StringComparer.Ordinal);
            foreach (var file in included.Where(file => !excluded.Contains(file))) files.Add(file);
        }
        return files.Select(file => (Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllLines(file)));
    }

    /// <summary>The files an MSBuild item pattern names, relative to the project's folder: a folder's <c>**\*.cs</c>, or one file.</summary>
    private static IEnumerable<string> Expand(string folder, string? pattern)
    {
        if (string.IsNullOrEmpty(pattern)) return Array.Empty<string>();
        var full = Path.GetFullPath(Path.Combine(folder, pattern.Replace('\\', Path.DirectorySeparatorChar)));
        var wildcard = full.IndexOf("**", StringComparison.Ordinal);
        if (wildcard < 0) return File.Exists(full) ? new[] { full } : Array.Empty<string>();
        var under = full[..wildcard];
        Assert.EndsWith("**" + Path.DirectorySeparatorChar + "*.cs", full, StringComparison.Ordinal);
        return Directory.Exists(under) ? Directory.EnumerateFiles(under, "*.cs", SearchOption.AllDirectories).Select(Path.GetFullPath) : Array.Empty<string>();
    }

    [Fact]
    public void TheScansReadEveryFileOfTheSimulatorsAssembly()
    {
        // The simulator's files but its game-facing adapter, and the pure files it takes from the telemetry and the diagnostics.
        var paths = MutatedFiles().Select(file => file.Path).ToList();
        Assert.Contains("mods/SpireQoL/Sim/SimEngine.cs", paths);
        Assert.Contains("mods/SpireQoL/Telemetry/TraceRecorder.cs", paths);
        Assert.Contains("mods/SpireQoL/Diagnostics/HandCheck.cs", paths);
        Assert.DoesNotContain(paths, path => path.StartsWith("mods/SpireQoL/Sim/Adapter/", StringComparison.Ordinal));
        Assert.DoesNotContain("mods/SpireQoL/Telemetry/DevDashboard.cs", paths);
    }

    [Fact]
    public void NoGuardInTheSimulatorDeclaresItsVariableAsItLeaves()
    {
        var found = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, lines) in MutatedFiles())
        {
            var root = CSharpSyntaxTree.ParseText(string.Join('\n', lines), path: path).GetRoot();
            foreach (var (key, line) in Guards(root))
            {
                if (Left.ContainsKey(key))
                {
                    used.Add(key);
                    continue;
                }
                found.Add($"{path}:{line}: {key[(path.Length + 1)..]}");
            }
        }
        Assert.True(found.Count == 0, $"guards that declare their variable as they leave ({found.Count}): mutation testing rolls back every mutant of their method as a build "
            + "error (decisions #810, #811). Declare the variable first, then test it (var enemy = x; if (enemy is not { Alive: true }) continue;), or put the out var "
            + "in an if of its own; where the lookup can't move ahead of the test before it, add it to Left with why. " + string.Join("; ", found));
        var stale = Left.Keys.Where(key => !used.Contains(key)).ToList();
        Assert.True(stale.Count == 0, "guards left on purpose the scan no longer finds (take them off): " + string.Join("; ", stale));
    }

    [Fact]
    public void AGuardDeclaringItsVariableAsItLeavesIsFound()
    {
        const string Source = """
            class Sample
            {
                int Pattern(State state)
                {
                    if (state.Enemy(1) is not { Alive: true } enemy) return 0;
                    return enemy.Hp;
                }
                void AfterOr(State state, Dictionary<int, int> rules)
                {
                    foreach (var id in state.Ids)
                    {
                        if (!state.Alive || !rules.TryGetValue(id, out var rule)) continue;
                        Use(rule);
                    }
                }
                int Typed(object model)
                {
                    if (!Ready || model is not ReadModel read) return 0;
                    return read.Count;
                }
                int Switched(State state)
                {
                    switch (state.Kind)
                    {
                        case 1:
                            if (state.Last is not { } last) break;
                            return last.Hp;
                    }
                    return 0;
                }
                int Declared(State state)
                {
                    var enemy = state.Enemy(1);
                    if (enemy is not { Alive: true }) return 0;
                    return enemy.Hp;
                }
                void OwnIf(State state, Dictionary<int, int> rules)
                {
                    if (!state.Alive) return;
                    if (!rules.TryGetValue(1, out var rule)) return;
                    Use(rule);
                }
                int Inside(State state)
                {
                    if (state.Enemy(1) is { Alive: true } enemy) return enemy.Hp;
                    return 0;
                }
            }
            """;
        var found = Guards(CSharpSyntaxTree.ParseText(Source, path: "sample.cs").GetRoot()).Select(guard => guard.Key).ToList();
        Assert.Equal(new[] { "sample.cs:Pattern:enemy", "sample.cs:AfterOr:rule", "sample.cs:Typed:read", "sample.cs:Switched:last" }, found);
    }

    /// <summary>
    /// The same leave in another shape (decision #811): a local declared without a value and assigned inside a <c>try</c>, whose <c>catch</c> leaves
    /// (<c>JsonTypeInfo info; try { info = ...; } catch (...) { continue; }</c>, BranchSet.Each's children). A mutant that empties a block or removes the exit
    /// leaves it unassigned, and Stryker rolls back the whole method (the branch step every search runs went untested). Declare it with a value.
    /// </summary>
    [Fact]
    public void NoLocalInTheSimulatorIsAssignedOnlyInsideATry()
    {
        var found = new List<string>();
        foreach (var (path, lines) in MutatedFiles())
        {
            found.AddRange(TryAssigned(CSharpSyntaxTree.ParseText(string.Join('\n', lines), path: path).GetRoot()).Select(local => $"{path}:{local.Line}: {local.Key}"));
        }
        Assert.True(found.Count == 0, $"locals declared without a value and assigned inside a try ({found.Count}): mutation testing rolls back every mutant of their "
            + "method as a build error (decision #811). Declare each with a value. " + string.Join("; ", found));
    }

    [Fact]
    public void ALocalAssignedOnlyInsideATryIsFound()
    {
        const string Source = """
            class Sample
            {
                void Caught(List<Type> types)
                {
                    foreach (var type in types)
                    {
                        Info info;
                        try { info = Read(type); }
                        catch (ArgumentException) { continue; }
                        Use(info);
                    }
                }
                void Valued(Type type)
                {
                    Info? info = null;
                    try { info = Read(type); }
                    catch (ArgumentException) { return; }
                    Use(info);
                }
                void Branches(bool flag)
                {
                    int count;
                    if (flag) count = 1;
                    else count = 2;
                    Use(count);
                }
            }
            """;
        Assert.Equal(new[] { "Caught:info" }, TryAssigned(CSharpSyntaxTree.ParseText(Source, path: "sample.cs").GetRoot()).Select(local => local.Key));
    }

    /// <summary>
    /// A collection's <c>Count</c> where its mutant fails outside itself (decision #821): mutation testing changes a <c>Count</c> to a <c>Sum</c> (its Linq
    /// mutator), which never builds, wrapped as <c>(active ? list.Sum : list.Count)</c>. Most places the build fails at that wrap, the mutant's own, and only
    /// it goes; but where the <c>Count</c> is a branch of a <c>?:</c> passed as an argument (<c>Insert(at &lt; 0 ? list.Count : at, ...)</c>: the argument
    /// fails as a whole), or an argument of a <c>HashCode.Combine</c> whose type arguments are inferred (the call fails), Stryker traces the error to no mutant
    /// and rolls back every mutant of the method. Set the value apart (<c>if (at &lt; 0) at = list.Count;</c>) or name the type arguments.
    /// </summary>
    [Fact]
    public void NoCountInTheSimulatorFailsItsMutantOutsideItself()
    {
        var found = new List<string>();
        foreach (var (path, lines) in MutatedFiles())
        {
            found.AddRange(CountsFailingOutside(CSharpSyntaxTree.ParseText(string.Join('\n', lines), path: path).GetRoot()).Select(count => $"{path}:{count.Line}: {count.Key}"));
        }
        Assert.True(found.Count == 0, $"Counts whose mutant fails outside itself ({found.Count}): mutation testing rolls back every mutant of their method as a build error "
            + "(decision #821). Set the value apart before the call, or name the type arguments. " + string.Join("; ", found));
    }

    [Fact]
    public void ACountWhoseMutantFailsOutsideItselfIsFound()
    {
        const string Source = """
            class Sample
            {
                void Argument(List<int> list, int at) => list.Insert(at < 0 ? list.Count : at, 1);
                void SetApart(List<int> list, int at) { if (at < 0) at = list.Count; list.Insert(at, 1); }
                void Declared(List<int> list, int at) { var index = at < 0 ? list.Count : at; list.Insert(index, 1); }
                void Summed(List<int> list, int at) => list.Insert(at < 0 ? list.Count + 1 : at, 1);
                void Counted(List<int> list, int at) => list.Insert(at < 0 ? list.Count(item => item > 0) : at, 1);
                int Inferred(List<int> list) => HashCode.Combine(list, list.Count);
                int Named(List<int> list) => HashCode.Combine<List<int>, int>(list, list.Count);
                int NoCount(List<int> list, int at) => HashCode.Combine(list, at);
            }
            """;
        Assert.Equal(new[] { "Argument:list.Count", "Inferred:list.Count" },
            CountsFailingOutside(CSharpSyntaxTree.ParseText(Source, path: "sample.cs").GetRoot()).Select(count => count.Key));
    }

    /// <summary>
    /// Every <c>Count</c> property a file reads where its mutant's build error falls outside it: a branch of a <c>?:</c> that is itself an argument, or an
    /// argument of a <c>HashCode.Combine</c> without type arguments. Keyed by the member and the expression, with its line.
    /// </summary>
    internal static IEnumerable<(string Key, int Line)> CountsFailingOutside(SyntaxNode root)
    {
        foreach (var count in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(access => access.Name.Identifier.Text == "Count"))
        {
            if (count.Parent is InvocationExpressionSyntax) continue;
            var outside = Unparenthesized(count) switch
            {
                (ConditionalExpressionSyntax conditional, var branch) when conditional.Condition != branch => Unparenthesized(conditional).Parent is ArgumentSyntax,
                (ArgumentSyntax argument, _) => argument.Parent?.Parent is InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.Text: "Combine" }, Expression: IdentifierNameSyntax { Identifier.Text: "HashCode" } },
                },
                _ => false,
            };
            if (outside) yield return ($"{MemberOf(count)}:{count}", count.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
        }
    }

    /// <summary>What holds an expression past its parentheses, and the outermost of them (the node that parent holds).</summary>
    private static (SyntaxNode? Parent, SyntaxNode Held) Unparenthesized(SyntaxNode node)
    {
        while (node.Parent is ParenthesizedExpressionSyntax parenthesized) node = parenthesized;
        return (node.Parent, node);
    }

    /// <summary>Every local a file declares without a value and assigns inside a <c>try</c> after it: keyed by the member and the variable, with its line.</summary>
    internal static IEnumerable<(string Key, int Line)> TryAssigned(SyntaxNode root)
    {
        foreach (var declaration in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
        {
            if (declaration.Parent is not BlockSyntax block) continue;
            var after = block.Statements.SkipWhile(statement => statement != declaration).Skip(1).ToList();
            foreach (var variable in declaration.Declaration.Variables.Where(variable => variable.Initializer == null))
            {
                var name = variable.Identifier.Text;
                var inTry = after.SelectMany(statement => statement.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>())
                    .Any(assignment => assignment.Left is IdentifierNameSyntax assigned && assigned.Identifier.Text == name
                        && assignment.Ancestors().Any(ancestor => ancestor is BlockSyntax { Parent: TryStatementSyntax }));
                if (inTry) yield return ($"{MemberOf(declaration)}:{name}", declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            }
        }
    }

    /// <summary>
    /// Every guard in a file that declares its variable as it leaves: an <c>if</c> in a list of statements whose condition declares a variable assigned only
    /// one way through the condition, named in a statement after it. Keyed by the file's path, the member and the variable, with the guard's line.
    /// </summary>
    internal static IEnumerable<(string Key, int Line)> Guards(SyntaxNode root)
    {
        foreach (var guard in root.DescendantNodes().OfType<IfStatementSyntax>())
        {
            var after = guard.Parent switch
            {
                BlockSyntax block => block.Statements.SkipWhile(statement => statement != guard).Skip(1).ToList(),
                SwitchSectionSyntax section => section.Statements.SkipWhile(statement => statement != guard).Skip(1).ToList(),
                _ => new List<StatementSyntax>(),
            };
            if (after.Count == 0) continue;
            foreach (var designation in guard.Condition.DescendantNodes(node => node is not AnonymousFunctionExpressionSyntax).OfType<SingleVariableDesignationSyntax>())
            {
                if (!AssignedOneWay(designation, guard.Condition)) continue;
                var name = designation.Identifier.Text;
                if (!after.Any(statement => Names(statement, name))) continue;
                yield return ($"{root.SyntaxTree.FilePath}:{MemberOf(guard)}:{name}", guard.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            }
        }
    }

    /// <summary>
    /// A variable the condition assigns only when it goes one way: a pattern's (other than a bare <c>var</c> pattern), or one evaluated only on one side of
    /// a short-circuit (the right of <c>&amp;&amp;</c>, <c>||</c> or <c>??</c>, a branch of <c>?:</c>, what follows a <c>?.</c>).
    /// </summary>
    private static bool AssignedOneWay(SingleVariableDesignationSyntax designation, ExpressionSyntax condition)
    {
        if (designation.Parent is DeclarationPatternSyntax or RecursivePatternSyntax) return true;
        if (designation.Parent is VarPatternSyntax { Parent: not IsPatternExpressionSyntax }) return true;
        SyntaxNode node = designation;
        while (node != condition && node.Parent is { } parent)
        {
            switch (parent)
            {
                case BinaryExpressionSyntax binary when binary.Right == node
                    && binary.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression:
                case ConditionalExpressionSyntax conditional when conditional.Condition != node:
                case ConditionalAccessExpressionSyntax access when access.WhenNotNull == node:
                    return true;
            }
            node = parent;
        }
        return false;
    }

    /// <summary>Whether a statement names a variable (a simple name, never a member's name after a dot).</summary>
    private static bool Names(StatementSyntax statement, string name) =>
        statement.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.Text == name
            && !(identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier)
            && identifier.Parent is not NameColonSyntax and not NameEqualsSyntax);

    /// <summary>The member a node is in, by name (a local function's own, else its method's, property's or constructor's).</summary>
    private static string MemberOf(SyntaxNode node)
    {
        if (node.Ancestors().OfType<LocalFunctionStatementSyntax>().FirstOrDefault() is { } local)
            return $"{MemberOf(local)}.{local.Identifier.Text}";
        return node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
        {
            MethodDeclarationSyntax method => method.Identifier.Text,
            PropertyDeclarationSyntax property => property.Identifier.Text,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.Text,
            OperatorDeclarationSyntax operation => operation.OperatorToken.Text,
            IndexerDeclarationSyntax => "this[]",
            _ => "",
        };
    }
}
