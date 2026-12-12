using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A string built by interpolation ($"..."): a DefaultInterpolatedStringHandler built in place, given each part by its own AppendLiteral and
/// AppendFormatted, then made a string by ToStringAndClear, read as its parts joined in order (decision #801), as string.Concat joins them; a part with
/// a format or an alignment as string.Format makes it with the same composite format. Any other use of the handler is unknown.
/// </summary>
public class InterpolatedStringTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const BindingFlags Own = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>What a method returns: its one value, else its ways (a value on each way to a return).</summary>
    private static ProgramValue Returned(string method)
    {
        var read = typeof(InterpolatedStringTests).GetMethod(method, Own)!;
        return ProgramReader.ReadReturnedValue(typeof(InterpolatedStringTests), read, RuntimeCode.Read)
            ?? ProgramReader.ReadReturnedWays(typeof(InterpolatedStringTests), read, RuntimeCode.Read);
    }

    private static ProgramValue Unstored(ProgramValue value) => value is StoredValue stored ? Unstored(stored.Value) : value;

    private static QueryValue Joined(ProgramValue value) =>
        Assert.IsType<QueryValue>(Unstored(value)) is { Type: "String", Name: "Concat", Of: null } joined ? joined : throw new InvalidOperationException(value + " isn't joined");

    private static bool IsText(ProgramValue value, string text) => value is NamedValue { Name: var name } && name == "\"" + text + "\"";

    private static bool Reads(ProgramValue value, string name) => Unstored(value).Parts().Any(part => part is ParameterValue parameter && parameter.Name == name);

    private static string Plain(string name, int count) => $"{name} x{count}!";

    /// <summary>Literals and values, in order: the value, " x", the count, "!".</summary>
    [Fact]
    public void AnInterpolatedStringIsItsPartsJoined()
    {
        var returned = Returned(nameof(Plain));
        output.WriteLine(returned.ToString());
        var joined = Joined(returned);
        Assert.Equal(4, joined.Arguments.Count);
        Assert.True(Reads(joined.Arguments[0], "name"), joined.ToString());
        Assert.True(IsText(joined.Arguments[1], " x"), joined.ToString());
        Assert.True(Reads(joined.Arguments[2], "count"), joined.ToString());
        Assert.True(IsText(joined.Arguments[3], "!"), joined.ToString());
    }

    private static string Upgraded(string title) => $"{title}+";

    private static string Downgraded(string title) => $"{title}-";

    /// <summary>Two strings of the same length and holes (the reading #798 left unknown, and before it read alike): each its own text.</summary>
    [Fact]
    public void TwoStringsOfTheSameShapeReadApart()
    {
        var upgraded = Joined(Returned(nameof(Upgraded)));
        var downgraded = Joined(Returned(nameof(Downgraded)));
        Assert.True(IsText(upgraded.Arguments[1], "+"), upgraded.ToString());
        Assert.True(IsText(downgraded.Arguments[1], "-"), downgraded.ToString());
        Assert.NotEqual(upgraded.ToString(), downgraded.ToString());
    }

    private static string Formatted(decimal amount, int width) => $"{amount:F2}|{width,4}|{width,-3:D2}";

    /// <summary>A format and an alignment: string.Format with the same composite format of the value ("{0:F2}", "{0,4}", "{0,-3:D2}"), which gives the same text.</summary>
    [Fact]
    public void AFormatAndAnAlignmentAreTheValueFormattedSo()
    {
        var returned = Returned(nameof(Formatted));
        output.WriteLine(returned.ToString());
        var joined = Joined(returned);
        Assert.Equal(5, joined.Arguments.Count);
        static void Format(ProgramValue part, string composite, string value)
        {
            var format = Assert.IsType<QueryValue>(part);
            Assert.True(format is { Type: "String", Name: "Format", Arguments: [var text, var formatted] } && IsText(text, composite) && Reads(formatted, value), part.ToString());
        }
        Format(joined.Arguments[0], "{0:F2}", "amount");
        Format(joined.Arguments[2], "{0,4}", "width");
        Format(joined.Arguments[4], "{0,-3:D2}", "width");
        Assert.True(IsText(joined.Arguments[1], "|") && IsText(joined.Arguments[3], "|"), joined.ToString());
    }

    private static string OnEachWay(bool upgraded, string title) => upgraded ? $"{title}+" : $"<{title}>";

    /// <summary>Two interpolations on two ways (their handler a local the compiler may share): each way's own string.</summary>
    [Fact]
    public void EachWaysStringIsItsOwn()
    {
        var value = Unstored(Returned(nameof(OnEachWay)));
        output.WriteLine(value.ToString());
        var texts = value.Parts().OfType<QueryValue>().Where(part => part is { Type: "String", Name: "Concat" }).Select(part => part.ToString()).ToList();
        Assert.Equal(2, texts.Count);
        Assert.Contains(texts, text => text.Contains("\"+\"", StringComparison.Ordinal));
        Assert.Contains(texts, text => text.Contains("\"<\"", StringComparison.Ordinal) && text.Contains("\">\"", StringComparison.Ordinal));
        Assert.DoesNotContain(value.Parts(), part => part is UnknownValue);
    }

    private static string AHoleThatBranches(bool more, int amount) => $"[{(more ? amount + 1 : amount)}]";

    /// <summary>A hole whose value is worked out on two ways (a ternary): the parts as before, the hole the value merged where its ways meet.</summary>
    [Fact]
    public void AHoleThatBranchesIsItsValue()
    {
        var returned = Returned(nameof(AHoleThatBranches));
        output.WriteLine(returned.ToString());
        var joined = Joined(returned);
        Assert.Equal(3, joined.Arguments.Count);
        Assert.True(IsText(joined.Arguments[0], "[") && IsText(joined.Arguments[2], "]"), joined.ToString());
        Assert.True(Reads(joined.Arguments[1], "amount"), joined.ToString());
    }

    private static string Nested(string name, int count) => $"<{$"{name}:{count}"}>";

    /// <summary>An interpolated string inside another's hole: its own handler, read as its own join inside the outer one's.</summary>
    [Fact]
    public void AnInterpolationInsideAnotherIsItsOwnJoin()
    {
        var returned = Returned(nameof(Nested));
        output.WriteLine(returned.ToString());
        var joined = Joined(returned);
        Assert.Equal(3, joined.Arguments.Count);
        var inner = Joined(joined.Arguments[1]);
        Assert.True(Reads(inner.Arguments[0], "name") && IsText(inner.Arguments[1], ":") && Reads(inner.Arguments[2], "count"), inner.ToString());
    }

#pragma warning disable CA1305 // the shape is what's read: a handler given a format provider, which changes how its values are written
    private static string WithAProvider(decimal amount)
    {
        var handler = new DefaultInterpolatedStringHandler(1, 1, CultureInfo.InvariantCulture);
        handler.AppendFormatted(amount);
        handler.AppendLiteral("!");
        return handler.ToStringAndClear();
    }
#pragma warning restore CA1305

    /// <summary>A handler given a format provider (its third argument) writes its values that provider's way: unknown, never the join.</summary>
    [Fact]
    public void AHandlerGivenAProviderIsUnknown()
    {
        var value = Unstored(Returned(nameof(WithAProvider)));
        output.WriteLine(value.ToString());
        Assert.Contains(value.Parts(), part => part is UnknownValue);
        Assert.DoesNotContain(value.Parts(), part => part is QueryValue { Name: "Concat" });
    }

    private static void Grow(ref DefaultInterpolatedStringHandler handler) => handler.AppendLiteral("?");

#pragma warning disable CA1305 // the shape is what's read: a handler passed on by its address
    private static string PassedOn(int amount)
    {
        var handler = new DefaultInterpolatedStringHandler(1, 1);
        handler.AppendFormatted(amount);
        Grow(ref handler);
        return handler.ToStringAndClear();
    }
#pragma warning restore CA1305

    /// <summary>A handler passed on by its address (another method can append to it): unknown, never the parts read here alone.</summary>
    [Fact]
    public void AHandlerPassedOnIsUnknown()
    {
        var value = Unstored(Returned(nameof(PassedOn)));
        output.WriteLine(value.ToString());
        Assert.Contains(value.Parts(), part => part is UnknownValue);
        Assert.DoesNotContain(value.Parts(), part => part is QueryValue { Name: "Concat" });
    }
}
