using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Every match on a hook value's shape sees through a read of a binding (decisions #777, #780, #781). A kind a binding can hold (HookBindings.Kinds: a
/// test, a sum, a not, ways...) can stand anywhere in a read model's program as a read by name (HookBound), so a match naming one is right only where
/// what it matches has been seen through: the value read through its bindings (HookBound.Through), or a switch with its own HookBound arm. A kind named
/// inside another pattern (HookNot { Inner: HookTest }) can't see through, whatever the arms beside it: match the inner value, seen through, on its own.
/// The scan reads every source file of the mod and of the tests, so a new walk that would read a binding as nothing fails here, not in a player's game.
/// </summary>
public class HookBoundScanTests
{
    /// <summary>
    /// The files that only ever see a reading before it's bound, with why: the hook reader makes the readings HookBindings.Bound binds (decision #777: its
    /// analyses run on the readings before they're bound), and the binder itself maps every kind by Inside.
    /// </summary>
    private static readonly Dictionary<string, string> Unbound = new(StringComparer.Ordinal)
    {
        ["mods/SpireQoL/Sim/Adapter/HookReader.cs"] = "the hook reader translates the program reader's values: its readings are bound only after it's done",
        ["mods/SpireQoL/Sim/Programs/HookBindings.cs"] = "the binder: what it maps it maps by Inside, a read by name its own case",
    };

    /// <summary>
    /// The members whose matches see no read of a binding (the file's path and the member), with why: a test of what the hook reader reads (a reading as
    /// it makes it, never a read model's bound spec), or of values the test builds itself.
    /// </summary>
    private static readonly Dictionary<string, string> UnboundMembers = new(StringComparer.Ordinal)
    {
        ["tests/SpireQoL.Catalog.Tests/CardHookReadTests.cs:ACardsHooksTheEngineDoesntRunAreUnknownWhereTheyActOrReviewed"] = "the hook reader's card readings",
        ["tests/SpireQoL.Sim.Tests/HookBindingTests.cs:ALocalsDifferentWaysAreDifferentBindings"] = "a binding's own value (the table's, never a read by name)",
        ["tests/SpireQoL.Sim.Tests/ReadModelLoadedMatchTests.cs:TwoValuesAreAlikeByWhatTheyAre"] = "a test it builds itself",
    };

    /// <summary>The methods whose every value they return is seen through (the file's path and the method), with why.</summary>
    private static readonly Dictionary<string, string> SeenThroughHelpers = new(StringComparer.Ordinal)
    {
        ["mods/SpireQoL/Sim/Adapter/SimAdapter.Spawns.cs:Plain"] = "a test without its places: a test or a read gone through first, a not's inner its own Plain",
    };

    /// <summary>A node's file, as the scan names it (its path from the repository's root).</summary>
    private static string PathOf(SyntaxNode node) => node.SyntaxTree.FilePath;

    /// <summary>The reviewed entries the scan used: one it didn't is stale (take it off).</summary>
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    [Fact]
    public void EveryMatchOnABindableKindSeesThroughABinding()
    {
        var kinds = HookBindings.Kinds.Select(kind => kind.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(nameof(HookTest), kinds);
        var found = new List<string>();
        foreach (var folder in new[] { "mods", "tests" })
            foreach (var (path, lines) in RepoFiles.Sources(folder))
            {
                if (path.Split('/').Any(part => part is "bin" or "obj")) continue;
                if (Unbound.ContainsKey(path))
                {
                    _used.Add(path);
                    continue;
                }
                var root = CSharpSyntaxTree.ParseText(string.Join('\n', lines), path: path).GetRoot();
                foreach (var name in root.DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    if (!kinds.Contains(name.Identifier.Text) || Why(name) is not { } why) continue;
                    if (UnboundMembers.ContainsKey($"{path}:{MemberOf(name)}"))
                    {
                        _used.Add($"{path}:{MemberOf(name)}");
                        continue;
                    }
                    var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    found.Add($"{path}:{line}: {name.Identifier.Text} {why}");
                }
            }
        Assert.True(found.Count == 0, $"{found.Count} matches on a kind a binding can hold that don't see through one (match HookBound.Through(value), or give the switch a HookBound arm): "
            + string.Join("; ", found));
        var stale = Unbound.Keys.Concat(UnboundMembers.Keys).Concat(SeenThroughHelpers.Keys).Where(key => !_used.Contains(key)).ToList();
        Assert.True(stale.Count == 0, "reviewed entries the scan no longer needs (take them off): " + string.Join("; ", stale));
    }

    /// <summary>Why a kind named here doesn't see through a binding; null where it does, or where it isn't a match on a value's shape.</summary>
    private string? Why(IdentifierNameSyntax name)
    {
        SyntaxNode node = name;
        if (node.Parent is QualifiedNameSyntax { Right: var right } qualified && right == node) node = qualified;
        switch (node.Parent)
        {
            case TypeArgumentListSyntax { Parent: GenericNameSyntax { Identifier.Text: "OfType" or "Cast" } generic }:
                return generic.Parent is MemberAccessExpressionSyntax { Expression: var list } && Walk(list) ? null
                    : "picked from a list by its kind (OfType): see each item through first";
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AsExpression or (int)SyntaxKind.IsExpression } binary when binary.Right == node:
                return SeenThrough(binary.Left) ? null : "matched (is, as) on a value not seen through";
            case CastExpressionSyntax cast:
                return SeenThrough(cast.Expression) ? null : "cast from a value not seen through";
            case DeclarationPatternSyntax or RecursivePatternSyntax or TypePatternSyntax:
                return PatternWhy((PatternSyntax)node.Parent);
            case ConstantPatternSyntax constant:
                return PatternWhy(constant);
            default:
                return null;
        }
    }

    /// <summary>Why a pattern naming a kind doesn't see through: it's inside another pattern, or what it matches isn't seen through.</summary>
    private string? PatternWhy(PatternSyntax pattern)
    {
        SyntaxNode node = pattern;
        while (node.Parent is BinaryPatternSyntax or UnaryPatternSyntax or ParenthesizedPatternSyntax) node = node.Parent;
        switch (node.Parent)
        {
            case SubpatternSyntax:
                return "named inside another pattern: match the inner value, seen through, on its own";
            case IsPatternExpressionSyntax isPattern:
                return SeenThrough(isPattern.Expression) ? null : "matched (is) on a value not seen through";
            case SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax switchExpression }:
                return SeenThrough(switchExpression.GoverningExpression) || switchExpression.Arms.Any(arm => NamesBound(arm.Pattern)) ? null
                    : "a switch arm, in a switch with no HookBound arm on a value not seen through";
            case CasePatternSwitchLabelSyntax { Parent: SwitchSectionSyntax { Parent: SwitchStatementSyntax switchStatement } }:
                return SeenThrough(switchStatement.Expression)
                    || switchStatement.Sections.SelectMany(section => section.Labels).OfType<CasePatternSwitchLabelSyntax>().Any(label => NamesBound(label.Pattern))
                    ? null : "a case, in a switch with no HookBound case on a value not seen through";
            default:
                return null;
        }
    }

    /// <summary>A pattern naming HookBound at its top (a switch's arm or case that sees through itself).</summary>
    private static bool NamesBound(PatternSyntax pattern) => pattern switch
    {
        DeclarationPatternSyntax declaration => TypeName(declaration.Type) == nameof(HookBound),
        RecursivePatternSyntax { Type: { } type } => TypeName(type) == nameof(HookBound),
        TypePatternSyntax typePattern => TypeName(typePattern.Type) == nameof(HookBound),
        ConstantPatternSyntax constant => constant.Expression is NameSyntax typeName && TypeName(typeName) == nameof(HookBound),
        BinaryPatternSyntax binary => NamesBound(binary.Left) || NamesBound(binary.Right),
        ParenthesizedPatternSyntax parenthesized => NamesBound(parenthesized.Pattern),
        _ => false,
    };

    private static string TypeName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
        SimpleNameSyntax simple => simple.Identifier.Text,
        _ => type.ToString(),
    };

    /// <summary>The member a node is in (its method, property, constructor or field), by name.</summary>
    private static string MemberOf(SyntaxNode node) => node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
    {
        MethodDeclarationSyntax method => method.Identifier.Text,
        PropertyDeclarationSyntax property => property.Identifier.Text,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.Text,
        FieldDeclarationSyntax field => field.Declaration.Variables.First().Identifier.Text,
        _ => "",
    };

    /// <summary>
    /// A value seen through its bindings: HookBound.Through's; or an item of a walk over every value inside (ModelSpec.Values, ModelSpec.ValuesIn: every
    /// value, a binding's value with it), a lambda's parameter or a loop's variable over one.
    /// </summary>
    private bool SeenThrough(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;
        if (expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "Through" } or IdentifierNameSyntax { Identifier.Text: "Through" } }) return true;
        if (expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: var helper } } && SeenThroughHelpers.ContainsKey($"{PathOf(expression)}:{helper}"))
        {
            _used.Add($"{PathOf(expression)}:{helper}");
            return true;
        }
        if (expression is not IdentifierNameSyntax { Identifier.Text: var identifier }) return false;
        // A local (or a parameter) every store to which in its member is a value seen through (returns = HookBound.Through(returns)).
        var member = expression.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault();
        var stores = (member?.DescendantNodes() ?? Enumerable.Empty<SyntaxNode>()).Select(node => node switch
        {
            VariableDeclaratorSyntax { Initializer.Value: var value } declarator when declarator.Identifier.Text == identifier => value,
            AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.Text: var assigned }, Right: var value } when assigned == identifier => value,
            _ => null,
        }).OfType<ExpressionSyntax>().ToList();
        if (stores.Count > 0 && stores.All(store => store is not IdentifierNameSyntax && SeenThrough(store))) return true;
        foreach (var ancestor in expression.Ancestors())
            switch (ancestor)
            {
                case SimpleLambdaExpressionSyntax lambda when lambda.Parameter.Identifier.Text == identifier:
                    return lambda.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } } argumentOf
                        && (invocation.Expression is MemberAccessExpressionSyntax { Expression: var over } && Walk(over)
                            || invocation.ArgumentList.Arguments.Any(argument => argument != argumentOf && Walk(argument.Expression)));
                case ParenthesizedLambdaExpressionSyntax lambda when lambda.ParameterList.Parameters.Any(parameter => parameter.Identifier.Text == identifier):
                    return false;
                case ForEachStatementSyntax loop when loop.Identifier.Text == identifier:
                    return Walk(loop.Expression);
            }
        return false;
    }

    /// <summary>A list of every value inside (ModelSpec.Values, ValuesIn), or a local the member holds one in.</summary>
    private static bool Walk(ExpressionSyntax expression)
    {
        if (expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression switch
            {
                MemberAccessExpressionSyntax member => member.Name.Identifier.Text is "Values" or "ValuesIn",
                IdentifierNameSyntax name => name.Identifier.Text is "Values" or "ValuesIn",
                _ => false,
            })) return true;
        if (expression is not IdentifierNameSyntax { Identifier.Text: var identifier }) return false;
        var declared = expression.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault()?.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .FirstOrDefault(declarator => declarator.Identifier.Text == identifier);
        return declared?.Initializer?.Value is { } value and not IdentifierNameSyntax && Walk(value);
    }
}
