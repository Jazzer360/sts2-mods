using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Names say what a thing is, in every scope (decision #138): a reader should know what a line does without tracing back up to where
/// each name came from. So no locals, parameters or lambda parameters of one or two letters (a state in a lambda is a branch, a damage
/// event a hit, a card a card), except a for loop's own counter (i, j) and the words id, me, ex; and no abbreviated members (SimState.You,
/// not P). Read from the syntax (decision #808), so every kind of declaration is held however it's written. And none named field inside a
/// property's accessors, where C# 14 makes it a keyword (decision #804).
/// </summary>
public class NamingTests
{
    /// <summary>Short words that are the word itself: hp is the game's own name for the stat, id an id.</summary>
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal) { "id", "hp", "me", "ex", "ok", "to", "at", "on" };

    /// <summary>
    /// A member's two-letter names that are a word (NamedSet.Of, a condition's Or, a tuple's By), or a unit its number is in (a timing's Ms, a size's Kb
    /// and Mb), besides <see cref="Words"/> capitalized; and the one-letter coordinates (a point's X and Y, Godot's own names).
    /// </summary>
    private static readonly HashSet<string> MemberWords = new(StringComparer.Ordinal) { "Of", "In", "Is", "Or", "Do", "By", "Up", "As", "If", "No", "Ms", "Kb", "Mb", "X", "Y" };

    /// <summary>
    /// Every short name declared in <paramref name="roots"/>, as "path:line: what name", read from the syntax, so no spacing or line break hides one.
    /// A local (a using's and a fixed one's too), a parameter (a method's, a lambda's, a local function's, an indexer's), a pattern's, an out or a
    /// deconstruction's variable, a foreach's, a caught exception or a query's range variable (from, let, join, into) of one or two letters, but the
    /// words that are the word itself (<see cref="Words"/>), a discard (_, and __ and the like, where a lambda takes several), and a for loop's own
    /// counter (i, j). A member (a type's field, property, method or event, a record's positional parameter, a local function, a tuple's element) of
    /// one or two letters, but those words capitalized and <see cref="MemberWords"/>. An anonymous object's members are left alone: they're the keys
    /// of what it's written as (the dev dashboard's state).
    /// </summary>
    internal static List<string> ShortNames(IEnumerable<SyntaxNode> roots)
    {
        var found = new List<string>();
        foreach (var root in roots)
            foreach (var node in root.DescendantNodes())
            {
                var (identifier, what, member) = node switch
                {
                    ParameterSyntax { Parent.Parent: RecordDeclarationSyntax } parameter => (parameter.Identifier, "a record's positional parameter", true),
                    ParameterSyntax parameter => (parameter.Identifier, "a parameter", false),
                    VariableDeclaratorSyntax variable when variable.Parent?.Parent is FieldDeclarationSyntax or EventFieldDeclarationSyntax => (variable.Identifier, "a field", true),
                    VariableDeclaratorSyntax variable => (variable.Identifier, "a local", false),
                    SingleVariableDesignationSyntax designation => (designation.Identifier, "a pattern's, out or deconstruction's variable", false),
                    ForEachStatementSyntax loop => (loop.Identifier, "a foreach variable", false),
                    CatchDeclarationSyntax caught => (caught.Identifier, "a caught exception", false),
                    FromClauseSyntax from => (from.Identifier, "a query's range variable", false),
                    LetClauseSyntax let => (let.Identifier, "a query's range variable", false),
                    JoinClauseSyntax join => (join.Identifier, "a query's range variable", false),
                    JoinIntoClauseSyntax into => (into.Identifier, "a query's range variable", false),
                    QueryContinuationSyntax continuation => (continuation.Identifier, "a query's range variable", false),
                    LocalFunctionStatementSyntax function => (function.Identifier, "a local function", true),
                    TupleElementSyntax element => (element.Identifier, "a tuple's element", true),
                    PropertyDeclarationSyntax property => (property.Identifier, "a property", true),
                    MethodDeclarationSyntax method => (method.Identifier, "a method", true),
                    EventDeclarationSyntax declared => (declared.Identifier, "an event", true),
                    _ => (default(SyntaxToken), "", false),
                };
                var name = identifier.ValueText;
                if (name.Length is 0 or > 2 || name.All(letter => letter == '_')) continue;
                if (member ? Words.Contains(name.ToLowerInvariant()) && char.IsUpper(name[0]) || MemberWords.Contains(name) : Words.Contains(name)) continue;
                if (name is "i" or "j" && node is VariableDeclaratorSyntax { Parent.Parent: ForStatementSyntax }) continue;
                found.Add($"{node.SyntaxTree.FilePath}:{identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {what} {name}");
            }
        return found;
    }

    /// <summary>Every C# source of the mods, core, the tests and the tools, parsed (not the build's output).</summary>
    private static List<SyntaxNode> RepoRoots() =>
        new[] { "mods", "core", "tests", "tools" }.Where(folder => Directory.Exists(Path.Combine(RepoFiles.Root(), folder)))
            .SelectMany(RepoFiles.Sources).Where(source => !source.Path.Split('/').Any(part => part is "bin" or "obj"))
            .Select(source => CSharpSyntaxTree.ParseText(string.Join('\n', source.Lines), path: source.Path).GetRoot()).ToList();

    [Fact]
    public void NoOneOrTwoLetterNames()
    {
        // A generated file's names are the game's (GameNames.g.cs) or the generator's.
        var found = ShortNames(RepoRoots().Where(root => !root.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal)));
        Assert.True(found.Count == 0, $"{found.Count} short names (say what each is): " + string.Join("\n", found.Take(100)));
    }

    /// <summary>The rule finds a short name in each kind of declaration, however it's spaced, and leaves the allowed ones alone.</summary>
    [Fact]
    public void AShortNameIsFoundInEveryKindOfDeclaration()
    {
        const string source = """
            class Sample
            {
                int xy;
                int Ab { get; }
                void Cd() { }
                void Method(int pa, Card card, (int Te, int count) pair)
                {
                    var lo = 1;
                    int ty=2;
                    _ = new[] { 1 }.Select(la => la);
                    _ = new[] { 1 }.Select((lb, index) => lb);
                    if (card is { } pv) { }
                    int.TryParse("1", out var ov);
                    var (da, db) = (1, 2);
                    foreach (var fe in new[] { 1 }) { }
                    try { } catch (Exception ce) { }
                    _ = from qa in new[] { 1 } let ql = qa join qj in new[] { 1 } on qa equals qj into qi select qi into qc select qc;
                    int Lf() => 1;
                    _ = new { v = 1 };
                    for (var i = 0; i < 1; i++) for (int j = 0; j < 1; j++) { }
                    var id = 1; var hp = 2; var me = 3;
                    _ = new[] { 1 }.Select(_ => 1);
                    _ = new[] { (1, 2) }.Select((_, __) => 1);
                    var k = 0;
                    if (value is QueryValue { Of: { } of }) { }
                    int By() => 1;
                }
                void Timed(double Ms, int Of) { }
                int Of(int Hp) => Hp;
                (float X, float Y, int Id) Point => (0, 0, 1);
                int Z => 0;
            }
            record Measure(double Ms, string Of, int F, int Id);
            """;
        var found = ShortNames(new[] { CSharpSyntaxTree.ParseText(source, path: "sample.cs").GetRoot() }).Select(entry => entry["sample.cs:".Length..]).ToList();
        Assert.Equal(new[]
        {
            "3: a field xy", "4: a property Ab", "5: a method Cd", "6: a parameter pa", "6: a tuple's element Te", "8: a local lo", "9: a local ty",
            "10: a parameter la", "11: a parameter lb", "12: a pattern's, out or deconstruction's variable pv", "13: a pattern's, out or deconstruction's variable ov",
            "14: a pattern's, out or deconstruction's variable da", "14: a pattern's, out or deconstruction's variable db", "15: a foreach variable fe",
            "16: a caught exception ce", "17: a query's range variable qa", "17: a query's range variable ql", "17: a query's range variable qj",
            "17: a query's range variable qi", "17: a query's range variable qc", "18: a local function Lf", "24: a local k",
            "25: a pattern's, out or deconstruction's variable of", "28: a parameter Ms", "28: a parameter Of", "29: a parameter Hp", "31: a property Z",
            "33: a record's positional parameter F",
        }, found);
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
        var found = FieldNamesInAccessors(RepoRoots());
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
