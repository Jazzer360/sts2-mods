using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SpireQoL.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every value key the simulator names (a model's Var(..., "Key"), VarTotal, PropsOf, its relic helpers' "Block" and "Damage",
/// SimEngine.Var with a literal model, a read model's keys) is one of its game class's DynamicVars keys (ModelValueKeyCheck), on the installed
/// game and on main's code: a key the class doesn't have reads nothing, and the model runs on its fallback (Kunai read "Dexterity", the key is
/// "DexterityPower"). A key that's deliberately not the game's gets a reviewed entry there. The adapter's own keys are a table (AdapterKeys, decision
/// #805) held the same way on both branches, and no file of the adapter names a key outside it.
/// </summary>
[Collection(GameFightCollection.Name)]
public class ModelValueKeyTests(ITestOutputHelper output)
{
    private static string Describe(ModelValueKeyCheck.Report report) =>
        $"{report.Compared} keys compared.\n{report.Wrong.Count} aren't their game class's DynamicVars keys:\n" + string.Join("\n", report.Wrong.Select(key => "  " + key))
        + $"\n{report.Unread.Count} couldn't be read:\n" + string.Join("\n", report.Unread.Select(entry => "  " + entry))
        + $"\n{report.StaleReviews.Count} reviewed entries nothing names any more (remove them):\n" + string.Join("\n", report.StaleReviews.Select(entry => "  " + entry));

    [Fact]
    public void EveryValueKeyTheSimulatorNamesIsItsGameClasss()
    {
        GameModels.EnsureLoaded();
        var report = ModelValueKeyCheck.Run();
        Assert.True(report.Compared > 40, $"only {report.Compared} keys compared: the check stopped reading the models");
        Assert.True(report.Wrong.Count + report.Unread.Count + report.StaleReviews.Count == 0, Describe(report));
    }

    /// <summary>
    /// The same on main (decision #805): the hand-written models' keys and main's own read models' keys, against each class's keys read from main's code
    /// (its CanonicalVars). A model whose class main doesn't have doesn't run there.
    /// </summary>
    [Fact]
    public void EveryValueKeyTheSimulatorNamesIsItsGameClasssOnMain()
    {
        if (!File.Exists(BranchCode.MainPath)) return; // no decompile of main here (docs/DEVELOPMENT.md "Decompiled game source")
        GameModels.EnsureLoaded();
        var code = BranchCode.Of(BranchCode.MainPath);
        var report = ModelValueKeyCheck.Run(code.Models(), code.Specs(), code.Read);
        output.WriteLine($"main: {report.Compared} keys compared");
        Assert.True(report.Compared > 40, $"only {report.Compared} keys compared on main: the check stopped reading the models");
        Assert.True(report.Wrong.Count + report.Unread.Count == 0, "main: " + Describe(report));
    }

    /// <summary>
    /// The keys read from a class's code are the keys its canonical model holds, for every model class of the installed game: what the check reads on
    /// main is what the game makes.
    /// </summary>
    [Fact]
    public void TheKeysReadFromAClasssCodeAreTheKeysItsModelHolds()
    {
        GameModels.EnsureLoaded();
        var compared = 0;
        var differ = new List<string>();
        foreach (var type in CoverageLedger.ModelTypes())
        {
            List<string> held;
            try { held = ModelValueKeyCheck.GameKeys(type).Order(StringComparer.Ordinal).ToList(); }
            catch { continue; } // a canonical model whose values can't be made outside a run (Pael's Claw's text)
            var read = ModelValueKeyCheck.KeysFromCode(type, Procs.Programs.RuntimeCode.Read)?.Order(StringComparer.Ordinal).ToList();
            compared++;
            if (read == null || !read.SequenceEqual(held)) differ.Add($"{type.Name}: read [{(read == null ? "not read" : string.Join(", ", read))}], held [{string.Join(", ", held)}]");
        }
        Assert.True(compared > 1000, $"only {compared} classes compared");
        Assert.True(differ.Count == 0, $"{differ.Count} of {compared} classes' keys read from their code aren't their model's:\n" + string.Join("\n", differ.Take(30)));
    }

    [Fact]
    public void TheAdaptersOwnKeysAreTheGamesOnBothBranches()
    {
        GameModels.EnsureLoaded();
        var beta = ModelValueKeyCheck.AdapterKeyIssues(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, CoverageLedger.ModelTypes(), Procs.Programs.RuntimeCode.Read);
        Assert.True(beta.Count == 0, "the adapter's own keys (AdapterKeys) the installed game doesn't give:\n" + string.Join("\n", beta));
        if (!File.Exists(BranchCode.MainPath)) return;
        var code = BranchCode.Of(BranchCode.MainPath);
        var main = ModelValueKeyCheck.AdapterKeyIssues(code.Assembly, code.Models(), code.Read);
        Assert.True(main.Count == 0, "the adapter's own keys (AdapterKeys) main doesn't give:\n" + string.Join("\n", main));
    }

    /// <summary>
    /// Every place a file of the adapter (mods/SpireQoL/Sim/Adapter) names a value key by a literal, as "path:line: the code": a key read by
    /// Sts2State.Var, looked up in DynamicVars (TryGetValue, an index), a history ledger's key, a CardValue's Key in a pattern, or a key's default
    /// (key ?? "Damage"). Each must be one of AdapterKeys, which the game's code holds.
    /// </summary>
    internal static List<string> LiteralKeys(IEnumerable<SyntaxNode> roots)
    {
        var found = new List<string>();
        static bool IsText(ExpressionSyntax? expression) => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression);
        static string Called(InvocationExpressionSyntax call) => call.Expression is MemberAccessExpressionSyntax access ? access.ToString() : "";
        foreach (var root in roots)
            foreach (var node in root.DescendantNodes())
            {
                var literal = node switch
                {
                    InvocationExpressionSyntax call when Called(call).EndsWith("Sts2State.Var", StringComparison.Ordinal) || Called(call) == "HistoryLedger.LoggedOf" =>
                        call.ArgumentList.Arguments.Count > 1 && IsText(call.ArgumentList.Arguments[1].Expression),
                    InvocationExpressionSyntax call when Called(call).EndsWith("DynamicVars.TryGetValue", StringComparison.Ordinal) =>
                        call.ArgumentList.Arguments.Count > 0 && IsText(call.ArgumentList.Arguments[0].Expression),
                    ElementAccessExpressionSyntax index when index.Expression.ToString().EndsWith("DynamicVars", StringComparison.Ordinal) =>
                        index.ArgumentList.Arguments.Count > 0 && IsText(index.ArgumentList.Arguments[0].Expression),
                    RecursivePatternSyntax { Type: var type, PropertyPatternClause: { } properties } when type?.ToString() == "CardValue" =>
                        properties.Subpatterns.Any(sub => sub.NameColon?.Name.Identifier.ValueText == "Key" && sub.Pattern is ConstantPatternSyntax { Expression: var constant } && IsText(constant)),
                    BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) && coalesce.Left is IdentifierNameSyntax left
                        && left.Identifier.ValueText.EndsWith("key", StringComparison.OrdinalIgnoreCase) => IsText(coalesce.Right),
                    _ => false,
                };
                if (literal) found.Add($"{node.SyntaxTree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {node}");
            }
        return found;
    }

    [Fact]
    public void TheAdapterNamesNoValueKeyByALiteral()
    {
        var folder = Path.Combine(HookProgramTests.RepoRoot(), "mods", "SpireQoL", "Sim", "Adapter");
        var roots = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: Path.GetRelativePath(HookProgramTests.RepoRoot(), file)).GetRoot()).ToList();
        Assert.True(roots.Count > 10, $"only {roots.Count} files of the adapter read");
        var found = LiteralKeys(roots);
        Assert.True(found.Count == 0, $"{found.Count} value keys the adapter names by a literal: name each from AdapterKeys (with the game class that gives it), "
            + "so the key's check against the game's code on both branches holds it:\n" + string.Join("\n", found));
    }

    /// <summary>The scan finds each shape of a key named by a literal, and passes one named from the table or read from code.</summary>
    [Fact]
    public void TheScanFindsEachWayOfNamingAKeyByALiteral()
    {
        const string source = """
            class Sample
            {
                void Shapes(Card card, string key, string read)
                {
                    Sts2State.Var(card, "Cards");
                    card.DynamicVars.TryGetValue("Block", out var block);
                    _ = card.DynamicVars["Damage"];
                    HistoryLedger.LoggedOf(card, "CalculatedHits", null);
                    _ = value is CardValue { Key: "CalculatedHits" };
                    _ = key ?? "CalculatedDamage";
                    Sts2State.Var(card, AdapterKeys.Cards);
                    Sts2State.Var(card, read);
                    card.DynamicVars.TryGetValue(AdapterKeys.Block, out var named);
                }
            }
            """;
        var found = LiteralKeys(new[] { CSharpSyntaxTree.ParseText(source, path: "sample.cs").GetRoot() });
        Assert.Equal(new[] { 5, 6, 7, 8, 9, 10 }, found.Select(entry => int.Parse(entry.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }

    [Fact]
    public void TheCheckReadsAModelsKeysAndTheGamesKeys()
    {
        // Kunai's model reads "DexterityPower" (KunaiRelic: PowerVar<DexterityPower>) and counts its "Cards" (CounterRelic).
        GameModels.EnsureLoaded();
        var named = ModelValueKeyCheck.Named(new List<string>(), specs: null);
        Assert.Contains(named, key => key.Model == "Kunai" && key.Key == "DexterityPower");
        Assert.Contains(named, key => key.Model == "Kunai" && key.Key == "Cards");
        Assert.Contains(named, key => key.Model == "CentennialPuzzle" && key.Key == "Cards");
        Assert.Contains("DexterityPower", ModelValueKeyCheck.GameKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai)));
        Assert.DoesNotContain("Dexterity", ModelValueKeyCheck.GameKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai)));
        Assert.Contains("DexterityPower", ModelValueKeyCheck.KeysFromCode(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai), Procs.Programs.RuntimeCode.Read)!);
    }
}
