using System.Text.RegularExpressions;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Decision #840: an enum member is read by a name it has, never by a number or a list. A modded card's CardTag the game doesn't name prints as its number
/// (BaseLib's tags, -1092492883), and Enum.TryParse took that number as a SimCardTag no table has a slot for: SimKeys.FirstThisTurn's IndexOutOfRangeException
/// (crash reports from 2.2.1, a modded character's first play).
/// </summary>
public class EnumNamesTests
{
    [Theory]
    [InlineData("Strike", true)]
    [InlineData("Ki", true)]
    [InlineData("-1092492883", false)]
    [InlineData("42", false)]
    [InlineData("+3", false)]
    [InlineData(" 7", false)]
    [InlineData("Strike, Defend", false)]
    [InlineData("strike", false)]
    [InlineData("NotATag", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyAMembersOwnNameReadsAsIt(string? name, bool read)
    {
        Assert.Equal(read, EnumNames.TryParse<SimCardTag>(name, out var tag));
        if (read) Assert.Equal(name, tag.ToString());
        else Assert.Equal(default, tag);
    }

    [Fact]
    public void IgnoringCaseStillWantsAName()
    {
        Assert.True(EnumNames.TryParse<SimCardTag>("strike", out var tag, ignoreCase: true));
        Assert.Equal(SimCardTag.Strike, tag);
        Assert.False(EnumNames.TryParse<SimCardTag>("3", out _, ignoreCase: true));
    }

    [Fact]
    public void ParseThrowsForANumber()
    {
        Assert.Equal(SimCardTag.Shiv, EnumNames.Parse<SimCardTag>("Shiv"));
        Assert.Throws<ArgumentException>(() => EnumNames.Parse<SimCardTag>("4"));
    }

    [Fact]
    public void AModdedTagNeverReachesAPlaysCount()
    {
        // The reports' card: an Attack with a tag the game's CardTag doesn't name, as the adapter read it before (cardTag.ToString() is its number).
        var tags = new HashSet<SimCardTag>();
        foreach (var printed in new[] { "Strike", "-1092492883" })
            if (EnumNames.TryParse<SimCardTag>(printed, out var tag)) tags.Add(tag);
        var card = new SimCard("SparkStrike", SimCardType.Attack) { Tags = tags };
        var bits = SimKeys.FirstThisTurn(NamedCounts.Empty, card);
        Assert.Equal(1 | SimKeys.FirstOfType(SimCardType.Attack) | SimKeys.FirstWithTag(SimCardTag.Strike), bits);
    }

    private static readonly Regex FrameworkParse = new(@"\bEnum\.(Try)?Parse\b");

    [Fact]
    public void EveryEnumNameTheModReadsGoesThroughEnumNames()
    {
        var root = RepoFiles.Root();
        var separator = Path.DirectorySeparatorChar;
        var found = new List<string>();
        foreach (var dir in new[] { "mods", "core" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}bin{separator}") || file.Contains($"{separator}obj{separator}") || Path.GetFileName(file) == "EnumNames.cs") continue;
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                    if (FrameworkParse.IsMatch(lines[i])) found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}");
            }
        Assert.True(found.Count == 0, "an enum read with the framework's parse, which takes numbers (use EnumNames): " + string.Join(", ", found));
    }
}
