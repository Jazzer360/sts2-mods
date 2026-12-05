using SpireQoL.Diagnostics;
using SpireQoL.Telemetry;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A check skipped because the play ended the fight is an expected skip (decisions #108, #577: SkipGroups): it says so with
/// CheckSkip.FightEnded, so it isn't held against the turn. The preview's own wording ("the play ended the fight") made every fight's
/// winning turn count as unchecked in the session summary.
/// </summary>
public class CheckSkipReasonTests
{
    [Fact]
    public void TheFightEndedIsAnExpectedSkip()
    {
        Assert.Equal(SkipGroup.Expected, new CheckSkip("preview", CheckSkip.FightEnded).Group);
        Assert.Equal(SkipGroup.Expected, new CheckSkip("lethal", CheckSkip.FightEnded + ": who it killed wasn't read").Group);
        Assert.Equal(SkipGroup.Expected, new CheckSkip("state after the play", CheckSkip.TurnEnded).Group);
    }

    [Fact]
    public void NoCheckWordsTheFightEndingItsOwnWay()
    {
        var diagnostics = Path.Combine(RepoRoot(), "mods", "SpireQoL", "Diagnostics");
        var offenders = Directory.GetFiles(diagnostics, "*.cs")
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, index)))
            .Where(entry => entry.line.Contains("Skip(", StringComparison.Ordinal) && entry.line.Contains("ended the fight\"", StringComparison.Ordinal))
            .Select(entry => $"{Path.GetFileName(entry.file)}:{entry.index + 1}")
            .ToList();
        Assert.True(offenders.Count == 0, "a skip for the fight ending must use CheckSkip.FightEnded: " + string.Join(", ", offenders));
    }

    /// <summary>The checks' names a skip starts with ("block: ..."): the first argument of a play check's skip, never a reason.</summary>
    private static readonly HashSet<string> Whats = new(StringComparer.Ordinal)
    {
        "state after the play", "no tab", "given up", "didn't fire", "damage to enemies", "unexplained powers", "cards made by tabs",
        "unexplained created cards", "your cards, relics and resources after the play",
    };

    /// <summary>Pieces of a reason or a detail on a skip's line: "not projected" ends "projection: ..."; "didn't happen" is a shuffle's detail.</summary>
    private static readonly HashSet<string> Fragments = new(StringComparer.Ordinal) { "not projected", "didn't happen" };

    /// <summary>
    /// Decision #577: every skip reason an audit gives is sorted (SkipGroups): held by another check, nothing to check, or a gap with its
    /// TRACKER item. Scans each skip call's plain string literals (a reason, or the start of one) in the audits and the features that check
    /// themselves; a new reason no rule names fails here, not as an amber turn nobody can place.
    /// </summary>
    [Fact]
    public void EverySkipReasonTheAuditsGiveIsSorted()
    {
        var mod = Path.Combine(RepoRoot(), "mods", "SpireQoL");
        var files = Directory.GetFiles(Path.Combine(mod, "Diagnostics"), "*.cs")
            .Concat(Directory.GetFiles(Path.Combine(mod, "Features"), "RunReminders*.cs"))
            .Append(Path.Combine(mod, "Features", "RestPreviewFeature.cs"));
        var skipCall = new System.Text.RegularExpressions.Regex(@"(\.Skip\(""|\bSkip\(""|Skipped\(|\b(ShownSkip|AfterSkipped|Skipped|picksUnread)\s*=\s*""|const string \w*(Skip|Apart|Itself)\s*=)");
        var literal = new System.Text.RegularExpressions.Regex(@"(?<!\$)""((?:[^""\\]|\\.)*)""");
        var unsorted = new List<string>();
        var seen = 0;
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!skipCall.IsMatch(lines[i])) continue;
                // The statement, to its end (a skip's arguments can run over a few lines).
                var statement = lines[i];
                for (var j = i + 1; j < lines.Length && !statement.TrimEnd().EndsWith(';') && !statement.Contains("continue;", StringComparison.Ordinal) && j <= i + 3; j++)
                    statement += " " + lines[j];
                foreach (System.Text.RegularExpressions.Match match in literal.Matches(statement))
                {
                    var text = match.Groups[1].Value;
                    // A check's name, a detail's or a reason's piece (": who it killed wasn't read" after CheckSkip.FightEnded, a prefix
                    // ending ": "), or a word: not a reason of its own.
                    if (!text.Contains(' ', StringComparison.Ordinal) || Whats.Contains(text) || Fragments.Contains(text) || !char.IsLetter(text[0])
                        || text.EndsWith(' ')) continue;
                    // What the shown-tabs check says is counted after "tabs shown: " (ProcAudit.Report).
                    if (lines[i].Contains("ShownSkip", StringComparison.Ordinal)) text = "tabs shown: " + text;
                    seen++;
                    if (SkipGroups.Of(text).Item == SkipGroups.Unsorted) unsorted.Add($"{Path.GetFileName(file)}:{i + 1}: \"{text}\"");
                }
            }
        }
        Assert.True(seen > 60, $"the scan found only {seen} reasons: it no longer reads the skip calls");
        Assert.True(unsorted.Count == 0, "skip reasons no rule of SkipGroups sorts (a gap with its TRACKER item, nothing to check, or held):\n" + string.Join("\n", unsorted));
    }

    /// <summary>Decision #577: every gap's TRACKER item is an open item there (its line starts with the words SkipGroups names).</summary>
    [Fact]
    public void EveryGapNamesAnOpenTrackerItem()
    {
        var open = File.ReadAllLines(Path.Combine(RepoRoot(), "docs", "TRACKER.md"))
            .Where(line => line.StartsWith("- [ ] ", StringComparison.Ordinal) || line.StartsWith("- [~] ", StringComparison.Ordinal))
            .Select(line => line[6..]).ToList();
        var missing = SkipGroups.TrackerItems.Where(item => !open.Any(line => line.StartsWith(item, StringComparison.Ordinal))).ToList();
        Assert.True(missing.Count == 0, "gap items with no open TRACKER line starting with their words: " + string.Join("; ", missing));
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "CLAUDE.md"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
