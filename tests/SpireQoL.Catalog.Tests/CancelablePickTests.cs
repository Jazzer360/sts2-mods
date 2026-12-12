using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A pick's selector given Cancelable (CardSelectorPrefs.Cancelable) changes what the pick takes only on a screen that reads it (decision #802). The
/// model reader reads it as changing nothing for every pick of CardSelectCmd's but <see cref="CardEffects.PicksYouCanCancel"/> (the deck's picks),
/// which is every pick a fight makes. Held against both branches' code: every class that reads Cancelable is a reviewed one here, and the picks of
/// CardSelectCmd's that open one (call any member of it, or a pick of its own that does) are exactly that list. A game update that lets a fight's pick
/// screen (NSimpleCardSelectScreen, NCombatPileCardSelectScreen, the hand's selection) or a selector (the automatic one, a teammate's) read it fails
/// here, as does a fight's pick that starts opening a deck screen, before the reader takes a pick you can cancel as one that takes its cards.
/// </summary>
public class CancelablePickTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Each class that reads a selector's Cancelable, by its outermost class, with which picks open it.</summary>
    private static readonly Dictionary<string, string> Readers = new(StringComparer.Ordinal)
    {
        ["NDeckCardSelectScreen"] = "the deck's pick screen (CardSelectCmd.FromDeckGeneric, FromDeckForRemoval through it): its close button works when Cancelable",
        ["NDeckUpgradeSelectScreen"] = "the deck's upgrade pick screen (CardSelectCmd.FromDeckForUpgrade): its close button works when Cancelable",
        ["NDeckTransformSelectScreen"] = "the deck's transform pick screen (CardSelectCmd.FromDeckForTransformation): its close button works when Cancelable",
        ["NDeckEnchantSelectScreen"] = "the deck's enchant pick screen (CardSelectCmd.FromDeckForEnchantment): its close button works when Cancelable",
    };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private static Type Outermost(Type type) => type.DeclaringType is { } declaring ? Outermost(declaring) : type;

    /// <summary>The method a body is the code of: itself, or the method whose state machine, lambda or local function it is (its name in angle brackets).</summary>
    private static string OuterName(Type declaring, MethodBase method)
    {
        if (declaring.Name.StartsWith('<') && declaring.Name.IndexOf('>') is > 1 and var end) return declaring.Name[1..end];
        if (method.Name.StartsWith('<') && method.Name.IndexOf('>') is > 1 and var close) return method.Name[1..close];
        return method.Name;
    }

    private static IEnumerable<Type> WithNested(Type type) => new[] { type }.Concat(type.GetNestedTypes(All).SelectMany(WithNested));

    /// <summary>Every body of <paramref name="type"/> and its nested types (state machines, lambdas), each with the members its code names.</summary>
    private static IEnumerable<(Type Declaring, MethodBase Method, List<CodeOp> Ops)> Bodies(BranchCode code, Type type)
    {
        foreach (var declaring in WithNested(type))
            foreach (var method in declaring.GetMethods(All).Cast<MethodBase>().Concat(declaring.GetConstructors(All)))
            {
                List<CodeOp> ops;
                try { ops = code.Read(method); }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or BadImageFormatException) { continue; }
                yield return (declaring, method, ops);
            }
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void OnlyTheDecksPicksLetYouCancel(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var types = code.Assembly.GetTypes().Where(type => !type.IsNested).ToList();

        // Every class whose code reads a selector's Cancelable (_prefs.Cancelable: ldflda; call CardSelectorPrefs.get_Cancelable).
        var readers = types.Where(type => type.Name != "CardSelectorPrefs")
            .Where(type => Bodies(code, type).Any(body => body.Ops.Any(instruction => instruction.Member is { DeclaringType: "CardSelectorPrefs", Name: "get_Cancelable" })))
            .Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        var issues = readers.Where(reader => !Readers.ContainsKey(reader))
            .Select(reader => $"{reader} reads CardSelectorPrefs.Cancelable (not reviewed: does a fight's pick open it? then CardEffects.PicksYouCanCancel and the reader change)").ToList();
        if (branch == "beta") issues.AddRange(Readers.Keys.Where(reader => !readers.Contains(reader)).Select(reader => $"{reader}: reviewed, but no longer reads Cancelable"));

        // Which of CardSelectCmd's picks open a reader: one naming any member of a reader class, or a pick of its own that does.
        var commands = types.Single(type => type.Name == nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd));
        var named = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var ownCalls = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (declaring, method, ops) in Bodies(code, commands))
        {
            var outer = OuterName(declaring, method);
            foreach (var member in ops.Select(instruction => instruction.Member).OfType<CodeMember>())
            {
                if (readers.Contains(member.DeclaringType)) (named.TryGetValue(outer, out var set) ? set : named[outer] = new HashSet<string>(StringComparer.Ordinal)).Add(member.DeclaringType);
                if (member.DeclaringType == commands.Name && member.Name != outer)
                    (ownCalls.TryGetValue(outer, out var calls) ? calls : ownCalls[outer] = new HashSet<string>(StringComparer.Ordinal)).Add(member.Name);
            }
        }
        var opening = named.Keys.ToHashSet(StringComparer.Ordinal);
        for (var grew = true; grew;)
        {
            var more = ownCalls.Where(entry => !opening.Contains(entry.Key) && entry.Value.Overlaps(opening)).Select(entry => entry.Key).ToList();
            opening.UnionWith(more);
            grew = more.Count > 0;
        }
        string Through(string pick) => string.Join(", ", named.TryGetValue(pick, out var screens) ? screens : ownCalls[pick].Where(opening.Contains));
        issues.AddRange(opening.Where(pick => !CardEffects.PicksYouCanCancel.Contains(pick))
            .Select(pick => $"CardSelectCmd.{pick} opens a screen that reads Cancelable (through {Through(pick)}), but the reader takes it as one you can't cancel"));
        issues.AddRange(CardEffects.PicksYouCanCancel.Where(pick => !opening.Contains(pick))
            .Select(pick => $"CardSelectCmd.{pick} is read as a pick you can cancel, but opens no screen that reads Cancelable"));
        Assert.True(issues.Count == 0, $"{branch}: picks whose Cancelable isn't read as the game's code has it:\n" + string.Join("\n", issues));
    }

    /// <summary>
    /// The fight's picks the reader reads today are among those that ignore Cancelable, and the deck's aren't: the list above means what the reader
    /// does with it.
    /// </summary>
    [Fact]
    public void AFightsPicksIgnoreCancelableAndTheDecksDont()
    {
        foreach (var pick in new[] { nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromHand), nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromSimpleGrid),
                     nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromCombatPile), nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromHandForDiscard) })
            Assert.True(CardEffects.IgnoresCancelable("CardSelectCmd." + pick), pick);
        foreach (var pick in CardEffects.PicksYouCanCancel) Assert.False(CardEffects.IgnoresCancelable("CardSelectCmd." + pick), pick);
        Assert.False(CardEffects.IgnoresCancelable("OtherCmd.FromHand"));
    }
}
