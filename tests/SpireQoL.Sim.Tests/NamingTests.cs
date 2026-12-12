using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Names say what a thing is, in every scope (decision #138): a reader should know what a line does without tracing back up to where
/// each name came from. So no locals, parameters or lambda parameters of one or two letters (a state in a lambda is a branch, a damage
/// event a hit, a card a card), except a for loop's own counter (i, j) and the words id, me, ex. And none named field inside a property's
/// accessors, where C# 14 makes it a keyword (decision #804).
/// </summary>
public class NamingTests
{
    /// <summary>Short words that are the word itself: hp is the game's own name for the stat, id an id.</summary>
    private static readonly HashSet<string> Words = new() { "id", "hp", "me", "ex", "ok", "to", "at", "on", "_" };

    private static readonly Regex[] Declarations =
    {
        new(@"\b(?:var|out var|foreach \(var|is \{[^}]*\}|is not \{[^}]*\}) (?<name>[a-z_]\w?)\b(?! *\()"),
        new(@"(?:\(|, )(?<name>[a-z_]\w?)(?:, \w+)* *\) *=>"),
        new(@"(?<![\w.])(?<name>[a-z_]\w?) *=>"),
        new(@"\b(?:[A-Z]\w*(?:<[^>()]*>)?\??|int|string|bool|decimal|double|long|float|object) (?<name>[a-z_]\w?)(?= *(?:[,)\];]|=(?![=>])))"),
    };

    [Fact]
    public void NoOneOrTwoLetterNames()
    {
        var root = RepoFiles.Root();
        var found = new List<string>();
        foreach (var dir in new[] { "mods", "core", "tests" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj") || file.EndsWith(".g.cs", StringComparison.Ordinal)) continue;
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = Regex.Replace(lines[i], "\"(?:[^\"\\\\]|\\\\.)*\"", "\"\""); // not inside strings
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                    foreach (var pattern in Declarations)
                        foreach (Match match in pattern.Matches(line))
                        {
                            var name = match.Groups["name"].Value;
                            if (Words.Contains(name)) continue;
                            if (name is "i" or "j" && (line.Contains("for (var " + name + " = ") || line.Contains("for (int " + name + " = "))) continue;
                            found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: {name}");
                        }
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} short names (say what each is): " + string.Join("; ", found.Distinct().Take(60)));
    }

    /// <summary>
    /// Every local, parameter, lambda parameter, local function or pattern variable named <c>field</c> inside a property's accessors (a get, set or
    /// init body, or an expression-bodied property), in <paramref name="roots"/>, as "path:line: what". C# 14 makes <c>field</c> a keyword there (the
    /// property's backing field), so such a name stops a build on a newer compiler, or means something else.
    /// </summary>
    internal static List<string> FieldNamesInAccessors(IEnumerable<SyntaxNode> roots)
    {
        var found = new List<string>();
        foreach (var root in roots)
            foreach (var node in root.DescendantNodes())
            {
                var (identifier, what) = node switch
                {
                    ParameterSyntax parameter => (parameter.Identifier, "a parameter"),
                    VariableDeclaratorSyntax variable => (variable.Identifier, "a local"),
                    SingleVariableDesignationSyntax designation => (designation.Identifier, "a pattern's or out variable"),
                    ForEachStatementSyntax loop => (loop.Identifier, "a foreach variable"),
                    CatchDeclarationSyntax caught => (caught.Identifier, "a caught exception"),
                    LocalFunctionStatementSyntax function => (function.Identifier, "a local function"),
                    _ => (default(SyntaxToken), ""),
                };
                if (identifier.ValueText != "field" || !InPropertyAccessor(node)) continue;
                found.Add($"{node.SyntaxTree.FilePath}:{identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {what}");
            }
        return found;
    }

    /// <summary>The node is inside one of a property's accessors (not an indexer's or an event's: field is a keyword only in a property's).</summary>
    private static bool InPropertyAccessor(SyntaxNode node) =>
        node.Ancestors().Any(ancestor => ancestor is AccessorDeclarationSyntax { Parent.Parent: PropertyDeclarationSyntax } or ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax });

    [Fact]
    public void NoNameIsFieldInAPropertysAccessors()
    {
        var roots = new[] { "mods", "core", "tests", "tools" }.Where(folder => Directory.Exists(Path.Combine(RepoFiles.Root(), folder)))
            .SelectMany(RepoFiles.Sources).Where(source => !source.Path.Split('/').Any(part => part is "bin" or "obj"))
            .Select(source => CSharpSyntaxTree.ParseText(string.Join('\n', source.Lines), path: source.Path).GetRoot()).ToList();
        var found = FieldNamesInAccessors(roots);
        Assert.True(found.Count == 0, $"{found.Count} names that are field inside a property's accessors: C# 14 makes field a keyword there (the property's backing "
            + "field), so the build stops on a newer compiler (Stryker's did, on a lambda's field =>) or the name means the backing field. Name what it is "
            + "(fieldName, its FieldInfo, its store): " + string.Join("; ", found));
    }

    /// <summary>The rule finds each way a name can be field in a property's accessors, and leaves a method's alone.</summary>
    [Fact]
    public void AFieldNameIsFoundInEveryKindOfAccessor()
    {
        const string source = """
            class Sample
            {
                int Getter { get { var field = 1; return field; } }
                int Arrow => new[] { 1 }.Select(field => field).First();
                int Setter { set { foreach (var field in new[] { value }) { } } }
                int Pattern => this is { } field ? 1 : 0;
                int Function { get { int field() => 1; return field(); } }
                int Method(int field) => new[] { 1 }.Select(field => field).First();
                int this[int field] => field;
            }
            """;
        var found = FieldNamesInAccessors(new[] { CSharpSyntaxTree.ParseText(source, path: "sample.cs").GetRoot() });
        Assert.Equal(new[] { "sample.cs:3: a local", "sample.cs:4: a parameter", "sample.cs:5: a foreach variable", "sample.cs:6: a pattern's or out variable", "sample.cs:7: a local function" }, found);
    }
}
