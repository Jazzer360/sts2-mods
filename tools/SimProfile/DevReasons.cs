using System.Text.Json;
using System.Text.RegularExpressions;

namespace SimProfile;

/// <summary>
/// Why your own play's checks went unchecked and its predictions unknown (decision #868), from the dev folder: every session's skip reasons
/// (sessions.jsonl: each check's totals, by audit) and every stream's predictions' unknown reasons (stream-*.jsonl: a check's `unknown`, SimState.Unmodelled
/// over its branches; read a line at a time, as a stream runs to 140 MB), each check once (a play's at its done line: its skip lines carry the same
/// reasons) with the cards a play's were met on (decision #873). Only the current versions by default (the newest minor line the data has:
/// 2.2.0 on when its newest is 2.2.1), from a version on with --since, every one with --all-versions; each reason with the oldest and newest version it
/// came from, so a reason only older builds gave reads as likely fixed. Each stream's build (its stream-started line's `build`: the version, the commit
/// it was built from, uncommitted or not) and its start are listed, with how many commits of this checkout's history came after that commit, and each
/// unknown reason says the newest build it came from (decision #883): a reason last met before a fix reads as such. A session's skip is grouped as today's build declares its reason
/// (Telemetry/SkipReasons.cs, read from the repo): a gap, held by something else, or nothing to check; a reason today's build no longer gives is apart.
/// Nothing is written: it prints a report.
/// </summary>
internal static class DevReasons
{
    /// <summary>A reason's count and the versions it came from.</summary>
    private sealed class Counted
    {
        public int Count;
        public Version Oldest = new(int.MaxValue, 0);
        public Version Newest = new(0, 0);

        /// <summary>The cards a play check's reason was met on, with how often (empty for the other audits).</summary>
        public readonly Dictionary<string, int> Cards = new(StringComparer.Ordinal);

        /// <summary>The newest stream it came from (its build and start), for the streams' reasons.</summary>
        public StreamStart? Last;

        public void Add(Version version, int count, StreamStart? stream = null)
        {
            Count += count;
            if (version < Oldest) Oldest = version;
            if (version > Newest) Newest = version;
            if (stream != null && (Last == null || stream.Started > Last.Started)) Last = stream;
        }
    }

    /// <summary>
    /// A stream's start (its first line, stream-started): the mod version, the build (BuildInfo.Label: "2.2.1-dev+c24e1b2", with " uncommitted, built
    /// ..." where it had uncommitted changes) and when it started.
    /// </summary>
    internal sealed record StreamStart(Version? Version, string Build, DateTime Started)
    {
        /// <summary>The commit it was built from (after the '+'), empty where the build doesn't say.</summary>
        public string Commit => Build.IndexOf('+') is var plus and >= 0 ? Build[(plus + 1)..].Split(' ')[0] : "";

        /// <summary>Built with changes not yet committed: its commit is only where it started from.</summary>
        public bool Uncommitted => Build.Contains(" uncommitted", StringComparison.Ordinal);

        /// <summary>The commit and day, short: "c24e1b2 Dec 12" ("+" after a commit built uncommitted, "?" where the build has none).</summary>
        public string Short => $"{(Commit.Length > 0 ? Commit : "?")}{(Uncommitted ? "+" : "")} {Started.ToLocalTime():MMM d}";
    }

    public static int Run(string folder, string? since, bool allVersions, int top)
    {
        if (!Directory.Exists(folder))
        {
            Console.Error.WriteLine($"No dev folder: {folder}");
            return 1;
        }
        var sessionsFile = Path.Combine(folder, "sessions.jsonl");
        var streams = Directory.EnumerateFiles(folder, "stream-*.jsonl").Order(StringComparer.Ordinal).ToList();
        var sessions = File.Exists(sessionsFile) ? Lines(sessionsFile).Select(Parse).OfType<JsonElement>().ToList() : new List<JsonElement>();
        var streamStarts = streams.Select(file => (File: file, Start: StartOf(file))).ToList();
        var seen = sessions.Select(session => VersionOf(Text(session, "mod"))).Concat(streamStarts.Select(stream => stream.Start?.Version)).OfType<Version>().ToList();
        if (seen.Count == 0)
        {
            Console.WriteLine($"Nothing in {folder}: no sessions.jsonl lines or streams with a mod version.");
            return 0;
        }
        var newest = seen.Max()!;
        var from = allVersions ? new Version(0, 0) : since != null ? VersionOf(since) ?? throw new ArgumentException($"not a version: {since}") : new Version(newest.Major, newest.Minor, 0);
        bool Kept(Version? version) => version != null && version >= from;

        var declared = Declared();
        var gaps = new Dictionary<string, Counted>(StringComparer.Ordinal);
        var retired = new Dictionary<string, Counted>(StringComparer.Ordinal);
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        var checkedBy = new Dictionary<string, (int Checked, int Skipped)>(StringComparer.Ordinal);
        var sessionsKept = 0;
        foreach (var session in sessions)
        {
            if (VersionOf(Text(session, "mod")) is not { } version || !Kept(version)) continue;
            sessionsKept++;
            foreach (var (audit, counts) in Audits(session))
            {
                var totals = checkedBy.GetValueOrDefault(audit);
                checkedBy[audit] = (totals.Checked + Number(counts, "checked"), totals.Skipped + Number(counts, "skipped"));
                if (!counts.TryGetProperty("skipReasons", out var reasons) || reasons.ValueKind != JsonValueKind.Object) continue;
                foreach (var reason in reasons.EnumerateObject())
                {
                    var count = reason.Value.ValueKind == JsonValueKind.Number ? reason.Value.GetInt32() : 0;
                    // The session says a skip's group where it isn't a gap (SessionStats: "... (expected)", "... (held)").
                    var group = reason.Name.EndsWith(" (expected)", StringComparison.Ordinal) ? "nothing to check"
                        : reason.Name.EndsWith(" (held)", StringComparison.Ordinal) ? "held" : "gap";
                    groups[group] = groups.GetValueOrDefault(group) + count;
                    if (group != "gap") continue;
                    var into = StillGiven(declared, reason.Name) ? gaps : retired;
                    var key = $"{audit}\t{reason.Name}";
                    if (!into.TryGetValue(key, out var counted)) into[key] = counted = new Counted();
                    counted.Add(version, count);
                }
            }
        }

        var unknown = new Dictionary<string, Counted>(StringComparer.Ordinal);
        var checksCarrying = 0;
        var streamsKept = 0;
        var builds = new List<StreamStart>();
        foreach (var (file, start) in streamStarts)
        {
            var version = start?.Version;
            if (!Kept(version)) continue;
            streamsKept++;
            builds.Add(start!);
            // A play's skip lines come before its done line, at its time, each with its card (ProcAudit.Report): the card its done line's reasons are counted on.
            var playCard = (Time: double.NaN, Card: (string?)null);
            foreach (var line in Lines(file))
            {
                if (!line.Contains("\"unknown\":[", StringComparison.Ordinal) || Parse(line) is not { } check) continue;
                if (!check.TryGetProperty("unknown", out var reasons) || reasons.ValueKind != JsonValueKind.Array || reasons.GetArrayLength() == 0) continue;
                var audit = Text(check, "audit") ?? "?";
                var kind = Text(check, "kind");
                var time = check.TryGetProperty("t", out var at) && at.ValueKind == JsonValueKind.Number ? at.GetDouble() : double.NaN;
                // A play is one check, counted at its done line; its skip lines only say its card.
                if (audit == "play" && kind == "check-skipped")
                {
                    playCard = (time, Text(check, "detail"));
                    continue;
                }
                checksCarrying++;
                // A play's done line names its card where it matched, the first issue's kind where it didn't: then its skip lines' card.
                var card = audit != "play" ? null
                    : check.TryGetProperty("matched", out var matched) && matched.ValueKind == JsonValueKind.True ? Text(check, "detail")
                    : playCard.Time.Equals(time) ? playCard.Card : null;
                foreach (var reason in reasons.EnumerateArray())
                {
                    if (reason.GetString() is not { } why) continue;
                    var key = $"{audit}\t{why}";
                    if (!unknown.TryGetValue(key, out var counted)) unknown[key] = counted = new Counted();
                    counted.Add(version!, count: 1, start);
                    if (card != null) counted.Cards[card] = counted.Cards.GetValueOrDefault(card) + 1;
                }
            }
        }

        var window = allVersions ? "every version" : $"{from} on (newest {newest}; --since VERSION or --all-versions for older)";
        Console.WriteLine($"Why checks were skipped and predictions unknown in {folder}, {window}: {sessionsKept} of {sessions.Count} sessions, {streamsKept} of {streams.Count} streams");
        Console.WriteLine($"  checks: {string.Join(", ", checkedBy.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value.Checked} checked, {pair.Value.Skipped} skipped"))}");
        Console.WriteLine($"  skips by group: {string.Join(", ", groups.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}"))}");
        PrintBuilds(builds, top);
        Print("Gap skips by reason (sessions; each skip counted; versions: the oldest and newest it came from):", gaps, top);
        Print("Predictions unknown by reason (streams' checks; each check once; a check can have several reasons; a play's with the cards it was met on):", unknown, top,
            checksCarrying == 0 ? "  none: no check in these streams carried a reason" : $"  checks with a reason: {checksCarrying}");
        if (retired.Count > 0) Print("Gap skips whose reason today's build no longer gives as a gap (fixed, regrouped or reworded since):", retired, top);
        return 0;
    }

    private static void Print(string title, Dictionary<string, Counted> reasons, int top, string? note = null)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        if (note != null) Console.WriteLine(note);
        if (reasons.Count == 0 && note == null) Console.WriteLine("  none");
        foreach (var (key, counted) in reasons.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Key, StringComparer.Ordinal).Take(top))
        {
            var parts = key.Split('\t', 2);
            var versions = counted.Oldest == counted.Newest ? $"{counted.Oldest}" : $"{counted.Oldest}-{counted.Newest}";
            var cards = string.Join(", ", counted.Cards.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Take(5).Select(pair => $"{pair.Key} {pair.Value}"));
            var last = counted.Last != null ? $" (last {counted.Last.Short})" : "";
            Console.WriteLine($"  {counted.Count,6}  {versions,-13} {parts[0],-9} {parts[1]}{last}{(cards.Length > 0 ? $"  [{cards}]" : "")}");
        }
    }

    /// <summary>
    /// The streams' builds, newest first: each build with its streams' count, the days they started, and how many commits of this checkout's history
    /// came after its commit (a fix among them may be why a reason it gave is gone).
    /// </summary>
    private static void PrintBuilds(List<StreamStart> builds, int top)
    {
        Console.WriteLine();
        Console.WriteLine("Streams by build (newest first; commits since: how far this checkout's history is past the build's commit):");
        if (builds.Count == 0) Console.WriteLine("  none");
        var byBuild = builds.GroupBy(stream => stream.Build, StringComparer.Ordinal)
            .Select(group => (First: group.MinBy(stream => stream.Started)!, Last: group.MaxBy(stream => stream.Started)!, Count: group.Count()))
            .OrderByDescending(build => build.Last.Started).ToList();
        foreach (var (first, last, count) in byBuild.Take(top))
        {
            var days = first.Started.Date == last.Started.Date ? $"{first.Started.ToLocalTime():MMM d}" : $"{first.Started.ToLocalTime():MMM d}-{last.Started.ToLocalTime():MMM d}";
            var since = CommitsSince(last.Commit) is { } commits ? $"{commits} commits since" : last.Commit.Length > 0 ? "not in this checkout's history" : "no commit";
            Console.WriteLine($"  {count,4} streams  {days,-13} {last.Build}  ({since}{(last.Uncommitted ? ", plus uncommitted changes" : "")})");
        }
        if (byBuild.Count > top) Console.WriteLine($"  ... and {byBuild.Count - top} older builds");
    }

    /// <summary>How many commits this checkout's HEAD has after <paramref name="commit"/> (git rev-list --count), null where git doesn't know it.</summary>
    private static int? CommitsSince(string commit)
    {
        if (commit.Length == 0 || RepoRoot() is not { } root) return null;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("git", $"rev-list --count {commit}..HEAD")
            {
                WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            };
            using var git = System.Diagnostics.Process.Start(start)!;
            var output = git.StandardOutput.ReadToEnd();
            git.StandardError.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode == 0 && int.TryParse(output.Trim(), out var count) ? count : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // no git
        }
    }

    /// <summary>The repo this tool runs from (the folder holding mods/SpireQoL), null where it isn't found.</summary>
    private static string? RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "mods", "SpireQoL"))) return folder.FullName;
        return null;
    }

    /// <summary>A session's checks by audit: the forecast check's, the play check's and each other's (others.intent, others.potion...).</summary>
    private static IEnumerable<(string Audit, JsonElement Counts)> Audits(JsonElement session)
    {
        if (session.TryGetProperty("forecast", out var forecast) && forecast.ValueKind == JsonValueKind.Object) yield return ("forecast", forecast);
        if (session.TryGetProperty("plays", out var plays) && plays.ValueKind == JsonValueKind.Object) yield return ("play", plays);
        if (!session.TryGetProperty("others", out var others) || others.ValueKind != JsonValueKind.Object) yield break;
        foreach (var other in others.EnumerateObject())
            if (other.Value.ValueKind == JsonValueKind.Object) yield return (other.Name, other.Value);
    }

    /// <summary>
    /// Today's skip reasons and their groups, read from the repo's Telemetry/SkipReasons.cs (decision #578: NothingToCheck, HeldBy, Gap);
    /// empty where the repo isn't found (then every reason counts as a gap).
    /// </summary>
    private static Dictionary<string, string> Declared()
    {
        var declared = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var file = Path.Combine(folder.FullName, "mods", "SpireQoL", "Telemetry", "SkipReasons.cs");
            if (!File.Exists(file)) continue;
            foreach (Match match in Regex.Matches(File.ReadAllText(file), "\\b(NothingToCheck|HeldBy|Gap)\\(\"((?:[^\"\\\\]|\\\\.)*)\""))
                declared[Regex.Unescape(match.Groups[2].Value)] = match.Groups[1].Value switch { "Gap" => "gap", "HeldBy" => "held", _ => "nothing to check" };
            break;
        }
        return declared;
    }

    /// <summary>
    /// Whether today's build still gives a session's gap: a declared reason it is, ends with after a check's name ("preview: ..."), or starts before
    /// what it names ("not modelled: ..."), declared a gap today. With nothing declared (no repo found), every one is.
    /// </summary>
    private static bool StillGiven(Dictionary<string, string> declared, string reason)
    {
        if (declared.Count == 0) return true;
        string? best = null;
        foreach (var text in declared.Keys)
            if ((reason == text || reason.EndsWith($": {text}", StringComparison.Ordinal) || reason.StartsWith($"{text}: ", StringComparison.Ordinal)
                    || reason.Contains($": {text}: ", StringComparison.Ordinal)) && (best == null || text.Length > best.Length))
                best = text;
        return best != null && declared[best] == "gap";
    }

    /// <summary>A stream's start, from its first line (stream-started's `mod`, `build` and `startedUtc`); null where it has none.</summary>
    private static StreamStart? StartOf(string file)
    {
        var first = Lines(file).FirstOrDefault();
        if (first == null || Parse(first) is not { } started) return null;
        var when = started.TryGetProperty("startedUtc", out var at) && at.ValueKind == JsonValueKind.String && at.TryGetDateTime(out var utc) ? utc : File.GetCreationTimeUtc(file);
        return new StreamStart(VersionOf(Text(started, "mod")), Text(started, "build") ?? "", DateTime.SpecifyKind(when, DateTimeKind.Utc));
    }

    private static Version? VersionOf(string? text)
    {
        if (text == null) return null;
        var plain = text.Split('-', '+')[0];
        return Version.TryParse(plain, out var version) ? version : null;
    }

    /// <summary>A file's lines, one at a time (a stream runs to 140 MB), shared with the game writing it.</summary>
    private static IEnumerable<string> Lines(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) yield return line;
    }

    private static JsonElement? Parse(string line)
    {
        if (line.Length == 0) return null;
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null; // a line the game was writing as it closed
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : 0;
}
