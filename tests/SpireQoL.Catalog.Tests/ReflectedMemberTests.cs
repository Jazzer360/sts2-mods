using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sts2Mods.Core.Game;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every game member the mods reach by its name (Sts2State.Private, AccessTools, Traverse, a type's GetField, GetProperty or GetMethod) is one of
/// ReflectedMembers (decision #809), held against both branches' code here: it exists on each class the entry names, as the read finds it (a property
/// first, then a field, on the class or a base), and is of a type the read can use (one its reader's type holds; exactly that type through a field
/// reference; a method's return and parameters). A public member is named with nameof instead, which the build checks. And no file of the mods or
/// core names a member by a literal, at those calls or at a helper of their own that passes its name on to one.
/// </summary>
public class ReflectedMemberTests(ITestOutputHelper output)
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>A type's name the same in any load context: the loaded game's and main's metadata-only one.</summary>
    internal static string Describe(Type type)
    {
        if (type.IsGenericParameter) return type.Name;
        if (type.IsArray) return Describe(type.GetElementType()!) + "[]";
        if (type.IsByRef) return Describe(type.GetElementType()!) + "&";
        var name = type.IsNested ? Describe(type.DeclaringType!) + "+" + type.Name : type.Namespace + "." + type.Name;
        return type.IsGenericType && !type.IsGenericTypeDefinition ? name + "<" + string.Join(",", type.GetGenericArguments().Select(Describe)) + ">" : name;
    }

    /// <summary>A value of <paramref name="actual"/>'s type can be read as <paramref name="wanted"/>: the same type, a base class or an interface of it.</summary>
    internal static bool Holds(Type wanted, Type actual)
    {
        wanted = Nullable.GetUnderlyingType(wanted) ?? wanted;
        if (wanted == typeof(object)) return true;
        var name = Describe(wanted);
        for (var type = actual; type != null; type = type.BaseType)
            if (Describe(type) == name) return true;
        return actual.GetInterfaces().Any(face => Describe(face) == name);
    }

    private static IEnumerable<Type> Hierarchy(Type type)
    {
        for (var each = type; each != null; each = each.BaseType) yield return each;
    }

    /// <summary>
    /// What's wrong with each entry on <paramref name="branch"/>, whose code is <paramref name="game"/>: "Class.Member: why", none when every one holds. An
    /// entry only the other branch has must be missing here: once this branch has it too, the entry naming it otherwise (and its fallback) goes.
    /// </summary>
    internal static List<string> Issues(Assembly game, GameBranch branch, IEnumerable<ReflectedMember> members)
    {
        var issues = new List<string>();
        foreach (var member in members)
        {
            var found = Issues(game, member);
            if (member.OnlyOn is not { } only || only == branch) issues.AddRange(found);
            else if (found.Count == 0) issues.Add($"{member}: {branch} has it now, not only {only}: name it once for both, and take the entry naming it otherwise out");
        }
        return issues;
    }

    /// <summary>What's wrong with one entry on the branch whose code is <paramref name="game"/>.</summary>
    private static List<string> Issues(Assembly game, ReflectedMember member)
    {
        var issues = new List<string>();
        foreach (var owner in member.Owners)
            {
                var where = $"{owner.Name}{(member.Nested == null ? "" : "+" + member.Nested)}.{member.Name}";
                var type = game.GetType(owner.FullName + (member.Nested == null ? "" : "+" + member.Nested));
                if (type == null) { issues.Add($"{where}: no such class"); continue; }
                var hidden = member.Nested != null && type.IsNestedPrivate; // a public member of a private type: nameof can't name it
                switch (member)
                {
                    case ReflectedMethod method:
                    {
                        var named = Hierarchy(type).SelectMany(each => each.GetMethods(Declared)).Where(found => found.Name == member.Name).ToList();
                        if (method.Parameters is { } wanted)
                            named = named.Where(found => found.GetParameters().Select(parameter => Describe(parameter.ParameterType)).SequenceEqual(wanted.Select(Describe))).ToList();
                        if (named.Count == 0) { issues.Add($"{where}: no such method" + (method.Parameters == null ? "" : $" taking ({string.Join(", ", method.Parameters.Select(Describe))})")); continue; }
                        if (method.Returns is { } returns && !named.Any(found => Holds(returns, found.ReturnType)))
                            issues.Add($"{where}: returns {Describe(named[0].ReturnType)}, read as {Describe(returns)}");
                        if (!hidden && named.All(found => found.IsPublic)) issues.Add($"{where}: public, name it with nameof");
                        break;
                    }
                    default:
                    {
                        var readAs = member.GetType().GetGenericArguments()[0];
                        var byReference = (bool)member.GetType().GetProperty(nameof(ReflectedValue<int>.ByReference))!.GetValue(member)!;
                        var property = Hierarchy(type).Select(each => each.GetProperty(member.Name, Declared)).FirstOrDefault(found => found != null);
                        var field = Hierarchy(type).Select(each => each.GetField(member.Name, Declared)).FirstOrDefault(found => found != null);
                        // Sts2State.Private and Traverse find a property first; a field reference (and AccessTools.Field) only a field.
                        var (kind, valueType, isPublic) = !byReference && property != null ? ("property", property.PropertyType, property.GetMethod?.IsPublic == true)
                            : field != null ? ("field", field.FieldType, field.IsPublic) : default;
                        if (valueType == null) { issues.Add($"{where}: no such {(byReference ? "field" : "field or property")}"); continue; }
                        if (byReference ? Describe(valueType) != Describe(readAs) : !Holds(readAs, valueType))
                            issues.Add($"{where}: a {kind} of {Describe(valueType)}, read as {Describe(readAs)}{(byReference ? " through a field reference" : "")}");
                        if (!hidden && isPublic) issues.Add($"{where}: public, name it with nameof");
                        break;
                    }
                }
            }
        return issues;
    }

    [Fact]
    public void EveryMemberTheModsReachByNameIsTheGamesOnBothBranches()
    {
        var members = ReflectedMembers.All().ToList();
        Assert.True(members.Count > 40, $"only {members.Count} entries in the table");
        var beta = Issues(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, GameBranch.Beta, members);
        Assert.True(beta.Count == 0, "game members the mods name (ReflectedMembers) the installed game doesn't have as read:\n" + string.Join("\n", beta));
        if (!File.Exists(BranchCode.MainPath)) return; // no decompile of main here (docs/DEVELOPMENT.md "Decompiled game source")
        var main = Issues(BranchCode.Of(BranchCode.MainPath).Assembly, GameBranch.Main, members);
        Assert.True(main.Count == 0, "game members the mods name (ReflectedMembers) main doesn't have as read:\n" + string.Join("\n", main));
    }

    /// <summary>
    /// A member the game renamed, retyped or made public fails on both branches: a field renamed (MoveState._onPerform as _perform), a field read as a
    /// type it doesn't hold (NIntent._timeOffset as an int), a field reference of another type (NPotionContainer._holders as a read-only list), a method
    /// renamed or taking other parameters, a class nested in another that isn't there, a public member (Book of Five Rings' CardsAdded), and one marked as
    /// the other branch's only that this branch has (beta's FilterForRun as main's).
    /// </summary>
    [Fact]
    public void ARenamedOrRetypedMemberFailsOnBothBranches()
    {
        var wrong = new ReflectedMember[]
        {
            new ReflectedValue<Delegate?>(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState), "_perform"),
            new ReflectedValue<int>(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NIntent), "_timeOffset"),
            new ReflectedValue<IReadOnlyList<MegaCrit.Sts2.Core.Nodes.Potions.NPotionHolder>>(typeof(MegaCrit.Sts2.Core.Nodes.Potions.NPotionContainer), "_holders", byReference: true),
            new ReflectedMethod(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NMouseCardPlay), "IsCardInZone"),
            new ReflectedMethod(typeof(MegaCrit.Sts2.Core.Commands.CardSelectCmd), "LogChoice", parameters: new[] { typeof(MegaCrit.Sts2.Core.Entities.Players.Player) }),
            new ReflectedValue<Delegate?>(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.ConditionalBranchState), "_conditionalLambda", nested: "Branch"),
            new ReflectedValue<int>(typeof(MegaCrit.Sts2.Core.Models.Relics.BookOfFiveRings), nameof(MegaCrit.Sts2.Core.Models.Relics.BookOfFiveRings.CardsAdded)),
            // Marked main's only, but beta has it (and main doesn't).
            new ReflectedMethod(typeof(MegaCrit.Sts2.Core.Factories.CardFactory), "FilterForRun") { OnlyOn = GameBranch.Main },
        };
        var beta = Issues(typeof(MegaCrit.Sts2.Core.Models.CardModel).Assembly, GameBranch.Beta, wrong);
        output.WriteLine(string.Join("\n", beta));
        Assert.Equal(wrong.Length, beta.Count);
        if (!File.Exists(BranchCode.MainPath)) return;
        Assert.Equal(wrong.Length, Issues(BranchCode.Of(BranchCode.MainPath).Assembly, GameBranch.Main, wrong).Count);
    }

    /// <summary>
    /// The private fields the board probe reads through the runtime's accessors (UnsafeAccessor) are main's too, of the type read (UnsafeAccessorTests holds
    /// them on the installed game), or are beta's only in the table (ReflectedMembers, OnlyOn beta), which the probe asks before reading them: an accessor
    /// to a field the game lacks throws on every read (the probe's read of the board failed on main for every hand from 1.24.6 to 2.2.1).
    /// </summary>
    [Fact]
    public void TheFieldsReadThroughUnsafeAccessorsAreMainsOrMarkedBetasOnly()
    {
        if (!File.Exists(BranchCode.MainPath)) return;
        var main = BranchCode.Of(BranchCode.MainPath).Assembly;
        var betaOnly = ReflectedMembers.All().Where(member => member.OnlyOn == GameBranch.Beta).SelectMany(member => member.Owners.Select(owner => (owner.FullName, member.Name))).ToHashSet();
        var wrong = new List<string>();
        var marked = 0;
        foreach (var type in typeof(SpireQoL.Combat.BoardProbe).Assembly.GetTypes())
            foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (method.GetCustomAttribute<System.Runtime.CompilerServices.UnsafeAccessorAttribute>() is not { Kind: System.Runtime.CompilerServices.UnsafeAccessorKind.Field } accessor) continue;
                var owner = method.GetParameters()[0].ParameterType;
                var field = main.GetType(owner.FullName!)?.GetField(accessor.Name!, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field == null && betaOnly.Contains((owner.FullName, accessor.Name!))) marked++;
                else if (field == null) wrong.Add($"{owner.Name}.{accessor.Name} isn't main's: mark it beta's only in ReflectedMembers, and read it only where the game has it");
                else if (Describe(field.FieldType) != Describe(method.ReturnType.GetElementType()!)) wrong.Add($"{owner.Name}.{accessor.Name} is {Describe(field.FieldType)} on main");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.Equal(2, marked); // CardModel's keywords added and removed from outside
    }

    // ------------------------------------------------------------------ the scan

    /// <summary>The calls that find a member by its name: Sts2State.Private, AccessTools', Traverse's and a type's.</summary>
    private static readonly HashSet<string> Finders = new(StringComparer.Ordinal)
    {
        "Private", "Field", "Property", "PropertyGetter", "PropertySetter", "Method", "DeclaredField", "DeclaredProperty", "DeclaredMethod", "DeclaredPropertyGetter",
        "FieldRefAccess", "StaticFieldRefAccess", "GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType",
    };

    private static string? CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };

    private static bool IsText(ExpressionSyntax expression) => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression);

    /// <summary>
    /// Every place a file names a game member by a literal, as "path:line: the call": a literal given to one of the finders, or to a helper of the mod's
    /// own (a method or local function) that passes that parameter on to a finder or, in its place, to another such helper. A private helper is one of
    /// its own file's.
    /// </summary>
    internal static List<string> LiteralMembers(IReadOnlyList<SyntaxNode> roots)
    {
        // The helpers: name → the positions of their parameters that reach a finder's name, and the file of a private one, found until no more are.
        var helpers = new Dictionary<string, List<(HashSet<int> Positions, SyntaxTree? File)>>(StringComparer.Ordinal);
        IEnumerable<HashSet<int>> HelperPositions(InvocationExpressionSyntax call) =>
            CalledName(call) is { } called && helpers.TryGetValue(called, out var found)
                ? found.Where(helper => helper.File == null || helper.File == call.SyntaxTree).Select(helper => helper.Positions) : Enumerable.Empty<HashSet<int>>();
        // The positions of a call's arguments that name a member: any of a finder's, a helper's own.
        bool NamesAt(InvocationExpressionSyntax call, int position) =>
            CalledName(call) is { } called && Finders.Contains(called) || HelperPositions(call).Any(positions => positions.Contains(position));
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var root in roots)
                foreach (var declared in root.DescendantNodes().Where(node => node is MethodDeclarationSyntax or LocalFunctionStatementSyntax))
                {
                    var (name, parameters, isPrivate) = declared switch
                    {
                        MethodDeclarationSyntax method => (method.Identifier.ValueText, method.ParameterList.Parameters,
                            !method.Modifiers.Any(modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword)),
                        LocalFunctionStatementSyntax local => (local.Identifier.ValueText, local.ParameterList.Parameters, true),
                        _ => ("", default(SeparatedSyntaxList<ParameterSyntax>), true),
                    };
                    for (var i = 0; i < parameters.Count; i++)
                    {
                        if (parameters[i].Type?.ToString() is not ("string" or "string?")) continue;
                        var parameter = parameters[i].Identifier.ValueText;
                        var passedOn = declared.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => call.ArgumentList.Arguments
                            .Select((argument, position) => (argument, position)).Any(entry => entry.argument.Expression is IdentifierNameSyntax { Identifier.ValueText: var passed }
                                && passed == parameter && NamesAt(call, entry.position)));
                        if (!passedOn) continue;
                        var file = isPrivate ? declared.SyntaxTree : null;
                        if (!helpers.TryGetValue(name, out var list)) helpers[name] = list = new();
                        var index = list.FindIndex(helper => helper.File == file);
                        if (index < 0) { list.Add((new HashSet<int> { i }, file)); grew = true; }
                        else if (list[index].Positions.Add(i)) grew = true;
                    }
                }
        }
        var literals = new List<string>();
        foreach (var root in roots)
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var arguments = call.ArgumentList.Arguments;
                if (Enumerable.Range(0, arguments.Count).Any(position => IsText(arguments[position].Expression) && NamesAt(call, position)))
                    literals.Add($"{call.SyntaxTree.FilePath}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {call}");
            }
        return literals;
    }

    private static List<SyntaxNode> ModsAndCore()
    {
        var root = HookProgramTests.RepoRoot();
        return new[] { Path.Combine(root, "mods"), Path.Combine(root, "core") }
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: Path.GetRelativePath(root, file)).GetRoot()).ToList();
    }

    [Fact]
    public void TheModsNameNoGameMemberByALiteral()
    {
        var roots = ModsAndCore();
        Assert.True(roots.Count > 200, $"only {roots.Count} files of the mods and core read");
        var found = LiteralMembers(roots);
        Assert.True(found.Count == 0, $"{found.Count} game members named by a literal: name a public one with nameof, any other from ReflectedMembers (with the class "
            + "that has it), so its check against the game's code on both branches holds it:\n" + string.Join("\n", found));
    }

    /// <summary>Every entry of the table is read somewhere: one nothing reads holds nothing.</summary>
    [Fact]
    public void EveryEntryOfTheTableIsRead()
    {
        var read = ModsAndCore().SelectMany(root => root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            .Where(access => access.Expression.ToString().EndsWith(nameof(ReflectedMembers), StringComparison.Ordinal)).Select(access => access.Name.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        var entries = typeof(ReflectedMembers).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => typeof(ReflectedMember).IsAssignableFrom(field.FieldType)).Select(field => field.Name);
        var unread = entries.Where(entry => !read.Contains(entry)).ToList();
        Assert.True(unread.Count == 0, "entries of ReflectedMembers nothing reads (take them out): " + string.Join(", ", unread));
    }

    /// <summary>The scan finds a literal at each finder and at a helper passing it on (through another helper too), and passes a name from the table or nameof.</summary>
    [Fact]
    public void TheScanFindsEachWayOfNamingAMemberByALiteral()
    {
        const string source = """
            class Sample
            {
                void Shapes(object relic, Type type, string read)
                {
                    Sts2State.Private(relic, "Cooldown", fallback: 1);
                    AccessTools.Field(typeof(NCard), "_previewTarget");
                    AccessTools.PropertyGetter(typeof(NTargetManager), "HoveredNode");
                    Traverse.Create(relic).Field<string>("_name");
                    type.GetMethod("OnUse", BindingFlags.NonPublic);
                    Of<int>("_holders");
                    Twice("_popup");
                    Sts2State.Private(relic, ReflectedMembers.PaelsLegionCooldown, fallback: 1);
                    AccessTools.Field(typeof(NCard), ReflectedMembers.PreviewTarget.Name);
                    type.GetMethod(nameof(IAsyncStateMachine.MoveNext));
                    Sts2State.Private<object?>(relic, read, fallback: null);
                    Of<int>(read);
                    Log("_name");
                }
                static AccessTools.FieldRef<NAssetLoader, T>? Of<T>(string name) => AccessTools.FieldRefAccess<NAssetLoader, T>(name);
                static object Twice(string field) => Of<object>(field);
                static void Log(string text) => Console.WriteLine(text);
            }
            """;
        var found = LiteralMembers(new[] { CSharpSyntaxTree.ParseText(source, path: "sample.cs").GetRoot() });
        Assert.Equal(new[] { 5, 6, 7, 8, 9, 10, 11 }, found.Select(entry => int.Parse(entry.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }
}
