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
/// "DexterityPower"). A key that's deliberately not the game's gets a reviewed entry there. The keys the mod names itself (the adapter's, the proc
/// rules', the audits', the out-of-fight features') are a table (ValueKeys, decisions #805, #806) held the same way on both branches, and no file of
/// the mod names a key outside it.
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
    /// The keys read from a class's code are the keys its canonical model holds, for every model class of the installed game whose values can be made
    /// outside a run: what the check reads on main is what the game makes. Those whose values can't be (a localized title in a var: Pael's Claw's
    /// Goopy) have their keys read from their code on the installed game too (decision #807), so every class's keys are known on both branches.
    /// </summary>
    [Fact]
    public void TheKeysReadFromAClasssCodeAreTheKeysItsModelHolds()
    {
        GameModels.EnsureLoaded();
        var compared = 0;
        var differ = new List<string>();
        var madeInARun = new List<string>();
        foreach (var type in CoverageLedger.ModelTypes())
        {
            if (ModelValueKeyCheck.HeldKeys(type)?.Order(StringComparer.Ordinal).ToList() is not { } held)
            {
                var fromCode = ModelValueKeyCheck.GameKeys(type);
                madeInARun.Add($"{type.Name} [{(fromCode == null ? "not read" : string.Join(", ", fromCode))}]");
                if (fromCode == null) differ.Add($"{type.Name}: its values can't be made outside a run, and its keys aren't read from its code");
                continue;
            }
            var read = ModelValueKeyCheck.KeysFromCode(type, Procs.Programs.RuntimeCode.Read)?.Order(StringComparer.Ordinal).ToList();
            compared++;
            if (read == null || !read.SequenceEqual(held)) differ.Add($"{type.Name}: read [{(read == null ? "not read" : string.Join(", ", read))}], held [{string.Join(", ", held)}]");
        }
        output.WriteLine($"{compared} classes compared; {madeInARun.Count} whose values are made only in a run, their keys read from code: {string.Join("; ", madeInARun)}");
        Assert.True(compared > 1000, $"only {compared} classes compared");
        Assert.True(madeInARun.Count < 20, $"{madeInARun.Count} classes whose values can't be made outside a run: the tests' game stopped making the models");
        Assert.True(differ.Count == 0, $"{differ.Count} of {compared} classes' keys read from their code aren't their model's:\n" + string.Join("\n", differ.Take(30)));
    }

    [Fact]
    public void TheModsOwnKeysAreTheGamesOnBothBranches()
    {
        GameModels.EnsureLoaded();
        var keys = ModelValueKeyCheck.OwnKeys().ToList();
        var beta = ModelValueKeyCheck.OwnKeyIssues(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, CoverageLedger.ModelTypes(), Procs.Programs.RuntimeCode.Read, keys);
        Assert.True(beta.Count == 0, "the keys the mod names itself (ValueKeys, RelicSpecs) the installed game doesn't give:\n" + string.Join("\n", beta));
        if (!File.Exists(BranchCode.MainPath)) return;
        var code = BranchCode.Of(BranchCode.MainPath);
        var main = ModelValueKeyCheck.OwnKeyIssues(code.Assembly, code.Models(), code.Read, keys);
        Assert.True(main.Count == 0, "the keys the mod names itself (ValueKeys, RelicSpecs) main doesn't give:\n" + string.Join("\n", main));
    }

    /// <summary>
    /// Every key of the table is held against a game class (its GivenBy, or a relic counter's relic), every key GivenBy names is the table's, and every
    /// class it names is a DynamicVar class or a model of the installed game (one that's neither would pass unchecked on every branch).
    /// </summary>
    [Fact]
    public void EveryKeyOfTheTableIsHeldByAGameClass()
    {
        GameModels.EnsureLoaded();
        var game = typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly;
        var models = CoverageLedger.ModelTypes().Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        var neither = ModelValueKeyCheck.OwnKeys().Select(pair => pair.GivenBy).Distinct()
            .Where(givenBy => game.GetType("MegaCrit.Sts2.Core.Localization.DynamicVars." + givenBy) == null && !models.Contains(givenBy)).ToList();
        Assert.True(neither.Count == 0, "classes the table names that are neither a DynamicVar class nor a model of the game: " + string.Join(", ", neither));
        var constants = typeof(ValueKeys).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToHashSet(StringComparer.Ordinal);
        var held = ModelValueKeyCheck.OwnKeys().Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        Assert.True(constants.Count > 20, $"only {constants.Count} keys in the table");
        Assert.Empty(constants.Except(held).Order(StringComparer.Ordinal));
        Assert.Empty(held.Except(constants).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A key the game renamed fails on both branches: a var class's own key (CardsVar's "Cards" named "Card"), a model's own var (Lucky Fysh's
    /// "Gold" named "Coins"), a relic counter's threshold its relic doesn't hold (Kunai's "Turns"), and a model that holds another var (Stone
    /// Humidifier's max HP named as a heal).
    /// </summary>
    [Fact]
    public void ARenamedKeyFailsOnBothBranches()
    {
        GameModels.EnsureLoaded();
        var renamed = new[] { ("Card", nameof(MegaCrit.Sts2.Core.Localization.DynamicVars.CardsVar)), ("Coins", nameof(MegaCrit.Sts2.Core.Models.Relics.LuckyFysh)),
            ("Turns", nameof(MegaCrit.Sts2.Core.Models.Relics.Kunai)), ("Heal", nameof(MegaCrit.Sts2.Core.Models.Relics.StoneHumidifier)) };
        var beta = ModelValueKeyCheck.OwnKeyIssues(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, CoverageLedger.ModelTypes(), Procs.Programs.RuntimeCode.Read, renamed);
        Assert.Equal(renamed.Length, beta.Count);
        if (!File.Exists(BranchCode.MainPath)) return;
        var code = BranchCode.Of(BranchCode.MainPath);
        Assert.Equal(renamed.Length, ModelValueKeyCheck.OwnKeyIssues(code.Assembly, code.Models(), code.Read, renamed).Count);
    }

    /// <summary>
    /// Every place a file of the mod or core names a value key by a literal, as "path:line: the code": a key read by Sts2State.Var, looked up in a
    /// model's vars (DynamicVars or a board's Vars: TryGetValue, ContainsKey, an index), a history ledger's key, a CardValue's Key in a pattern, a key's
    /// default (key ?? "Damage"), a vars entry's key compared with one (DynamicVars.Any(entry => entry.Key != "Damage")), or a relic counter's
    /// threshold (RelicCounterSpec's ThresholdVar). Each must be one of ValueKeys, which the game's code holds.
    /// </summary>
    internal static List<string> LiteralKeys(IEnumerable<SyntaxNode> roots)
    {
        var found = new List<string>();
        static bool IsText(ExpressionSyntax? expression) => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression);
        // The member a call names with what it's called on, through a conditional access (board.Vars?.ContainsKey: "board.Vars.ContainsKey").
        static string Called(InvocationExpressionSyntax call) => call.Expression switch
        {
            MemberAccessExpressionSyntax access => access.ToString(),
            MemberBindingExpressionSyntax binding when call.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>() is { } conditional => conditional.Expression + binding.ToString(),
            _ => "",
        };
        static bool IsVars(string receiver) => receiver.EndsWith("Vars", StringComparison.Ordinal);
        static bool LooksUp(string called) => called.LastIndexOf('.') is var dot and > 0 && IsVars(called[..dot]) && called[(dot + 1)..] is "TryGetValue" or "ContainsKey";
        static bool ArgumentIsText(BaseArgumentListSyntax arguments, int index) => arguments.Arguments.Count > index && IsText(arguments.Arguments[index].Expression);
        // Inside a call on a model's vars (card.DynamicVars.Any(entry => ...)).
        static bool InVarsCall(SyntaxNode node) => node.Ancestors().OfType<InvocationExpressionSyntax>()
            .Any(call => call.Expression is MemberAccessExpressionSyntax { Expression: var receiver } && IsVars(receiver.ToString()));
        foreach (var root in roots)
            foreach (var node in root.DescendantNodes())
            {
                var literal = node switch
                {
                    InvocationExpressionSyntax call when Called(call).EndsWith("Sts2State.Var", StringComparison.Ordinal) || Called(call) == "HistoryLedger.LoggedOf" =>
                        ArgumentIsText(call.ArgumentList, 1),
                    InvocationExpressionSyntax call when LooksUp(Called(call)) => ArgumentIsText(call.ArgumentList, 0),
                    ElementAccessExpressionSyntax index when IsVars(index.Expression.ToString()) => ArgumentIsText(index.ArgumentList, 0),
                    RecursivePatternSyntax { Type: var type, PropertyPatternClause: { } properties } when type?.ToString() == "CardValue" =>
                        properties.Subpatterns.Any(sub => sub.NameColon?.Name.Identifier.ValueText == "Key" && sub.Pattern is ConstantPatternSyntax { Expression: var constant } && IsText(constant)),
                    BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) && coalesce.Left is IdentifierNameSyntax left
                        && left.Identifier.ValueText.EndsWith("key", StringComparison.OrdinalIgnoreCase) => IsText(coalesce.Right),
                    BinaryExpressionSyntax compare when compare.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && InVarsCall(compare) =>
                        compare.Left is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Key" } && IsText(compare.Right)
                        || compare.Right is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Key" } && IsText(compare.Left),
                    ObjectCreationExpressionSyntax { Type: var created, ArgumentList: { } arguments } when created.ToString() == nameof(Data.RelicCounterSpec) =>
                        arguments.Arguments.Select((argument, position) => (argument, position)).Any(entry => IsText(entry.argument.Expression)
                            && (entry.argument.NameColon?.Name.Identifier.ValueText == nameof(Data.RelicCounterSpec.ThresholdVar) || entry.argument.NameColon == null && entry.position == 2)),
                    _ => false,
                };
                if (literal) found.Add($"{node.SyntaxTree.FilePath}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {node}");
            }
        return found;
    }

    [Fact]
    public void TheModNamesNoValueKeyByALiteral()
    {
        var root = HookProgramTests.RepoRoot();
        var roots = new[] { Path.Combine(root, "mods"), Path.Combine(root, "core") }
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: Path.GetRelativePath(root, file)).GetRoot()).ToList();
        Assert.True(roots.Count > 200, $"only {roots.Count} files of the mods and core read");
        var found = LiteralKeys(roots);
        Assert.True(found.Count == 0, $"{found.Count} value keys the mod names by a literal: name each from ValueKeys (with the game classes that give it), "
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
                    _ = card.DynamicVars.ContainsKey("Summon");
                    _ = board.Vars?.ContainsKey("Cards");
                    _ = card.DynamicVars.Any(entry => entry.Key != "Damage");
                    _ = new RelicCounterSpec(nameof(Kunai), CounterKind.Counter, "Cards");
                    _ = new RelicCounterSpec(nameof(Kunai), CounterKind.Counter, ThresholdVar: "Cards");
                    Sts2State.Var(card, ValueKeys.Cards);
                    Sts2State.Var(card, read);
                    card.DynamicVars.TryGetValue(ValueKeys.Block, out var named);
                    _ = board.Vars?.ContainsKey(loop.Over);
                    _ = card.DynamicVars.Any(entry => entry.Key != ValueKeys.Damage);
                    _ = attributes.Any(attribute => attribute.Key == "GitDirty");
                    _ = new RelicCounterSpec(nameof(Kunai), CounterKind.Counter, ValueKeys.Cards);
                }
            }
            """;
        var found = LiteralKeys(new[] { CSharpSyntaxTree.ParseText(source, path: "sample.cs").GetRoot() });
        Assert.Equal(new[] { 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 }, found.Select(entry => int.Parse(entry.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture)).ToArray());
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
        Assert.Contains("DexterityPower", ModelValueKeyCheck.GameKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai))!);
        Assert.DoesNotContain("Dexterity", ModelValueKeyCheck.GameKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai))!);
        Assert.Contains("DexterityPower", ModelValueKeyCheck.KeysFromCode(typeof(MegaCrit.Sts2.Core.Models.Relics.Kunai), Procs.Programs.RuntimeCode.Read)!);
        // Pael's Claw's values can't be made outside a run (its EnchantmentName is Goopy's localized title): its keys are read from its code.
        Assert.Null(ModelValueKeyCheck.HeldKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.PaelsClaw)));
        Assert.Equal(new[] { "Cards", "EnchantmentName" }, ModelValueKeyCheck.GameKeys(typeof(MegaCrit.Sts2.Core.Models.Relics.PaelsClaw))!.Order(StringComparer.Ordinal));
    }
}
