using System.Text.Json;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A dev report's start states read whatever version of the mod wrote them (decision #864: ReportStarts): a trimmed report of each shape the mod ever
/// wrote (ReportShapes/*.json) reads, each to the same board, while what decision #844 keeps out of the simulator (a number no member ever had) still isn't
/// read.
/// </summary>
public class ReportStartsTests
{
    private static string Shape(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReportShapes", file));

    public static TheoryData<string> Shapes()
    {
        var shapes = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ReportShapes"), "*.json").Order(StringComparer.Ordinal))
            shapes.Add(Path.GetFileName(file));
        return shapes;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryShapeReadsToTheSameBoard(string file)
    {
        var starts = ReportStarts.Read(Shape(file));
        Assert.NotNull(starts);
        var draw = starts.State.You.Draw!;
        Assert.Equal(SimCardType.Attack, Assert.Single(draw.Rest).Card.Type);
        Assert.Equal(SimCardType.Status, Assert.Single(draw.Discard).Card.Type);
        Assert.Equal(OrbKind.Dark, Assert.Single(starts.State.You.Orbs).Kind);
        Assert.Equal(OrbKind.Lightning, Assert.Single(starts.After!.You.Orbs).Kind);
        Assert.Null(starts.Play);
    }

    [Fact]
    public void TheNumberedShapeReadsAsTheNamedOne()
    {
        var numbered = ReportStarts.Read(Shape("numbered-enums-1.x.json"))!;
        var named = ReportStarts.Read(Shape("named-enums-2.x.json"))!;
        Assert.Equal(named.State.ToJson(), numbered.State.ToJson());
        Assert.Equal(named.After!.ToJson(), numbered.After!.ToJson());
    }

    [Fact]
    public void AStateWrittenTodayReadsAsSimStateReadsIt()
    {
        var json = SimState.FromJson("""{"P":{"Hp":30,"Orbs":[{"Kind":"Frost","Passive":2,"Evoke":5}]}}""").ToJson();
        Assert.Equal(SimState.FromJson(json).ToJson(), ReportStarts.State(json).ToJson());
    }

    [Fact]
    public void ANumberNoMemberEverHadIsStillNotRead()
    {
        // Decision #844: the simulator is never handed a value no member has. 9 was never an orb's kind.
        Assert.Throws<JsonException>(() => ReportStarts.State("""{"P":{"Orbs":[{"Kind":9}]}}"""));
        Assert.Throws<JsonException>(() => ReportStarts.State("""{"P":{"Orbs":[{"Kind":"NoSuchOrb"}]}}"""));
    }

    [Fact]
    public void AReportWithoutAStartStateHasNone() => Assert.Null(ReportStarts.Read("""{"extra":{"details":"a crash"}}"""));

    /// <summary>
    /// Each name the numbered table gives is one its enum still has, so a report of 1.x reads after a rename: a member renamed or taken out since breaks
    /// this, and the table maps its old number to what reads now (or the decision that dropped it says why it can't).
    /// </summary>
    [Fact]
    public void EveryNumberedNameIsStillAMember()
    {
        var enums = typeof(SimState).Assembly.GetTypes().Where(type => type.IsEnum).ToLookup(type => type.Name, StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var (name, numbers) in ReportStarts.Numbered)
        {
            if (!enums[name].Any()) continue; // an enum the simulator no longer has: nothing reads it
            foreach (var member in numbers.Values)
                if (!enums[name].Any(type => Enum.GetNames(type).Contains(member, StringComparer.Ordinal)) && !ReportStarts.NumberedGone.Contains(name + "." + member))
                    missing.Add(name + "." + member);
        }
        Assert.Empty(missing);
    }
}
