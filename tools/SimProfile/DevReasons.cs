using System.Text.Json;
using System.Text.RegularExpressions;

namespace SimProfile;

/// <summary>
/// Why your own play's checks went unchecked and its predictions unknown (decision #868), from the dev folder: every session's skip reasons
/// (sessions.jsonl: each check's totals, by audit) and every stream's predictions' unknown reasons (stream-*.jsonl: a check's `unknown`, SimState.Unmodelled
/// over its branches; read a line at a time, as a stream runs to 140 MB), each check once (a play's at its done line: its skip lines carry the same
/// reasons) with the cards a play's were met on (decision #873). Only the current versions by default (the newest minor line the data has:
/// 2.2.0 on when its newest is 2.2.1), from a version on with --since, every one with --all-versions; each reason with the oldest and newest version it
/// came from, so a reason only older builds gave reads as likely fixed. A session's skip is grouped as today's build declares its reason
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

        public void Add(Version version, int count)
        {
            Count += count;
            if (version < Oldest) Oldest = version;
            if (version > Newest) Newest = version;
        }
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
        var streamVersions = streams.Select(file => (File: file, Version: StreamVersion(file))).ToList();
        var seen = sessions.Select(session => VersionOf(Text(session, "mod"))).Concat(streamVersions.Select(stream => stream.Version)).OfType<Version>().ToList();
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
        foreach (var (file, version) in streamVersions)
        {
            if (!Kept(version)) continue;
            streamsKept++;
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
                    counted.Add(version!, count: 1);
                    if (card != null) counted.Cards[card] = counted.Cards.GetValueOrDefault(card) + 1;
                }
            }
        }

        var window = allVersions ? "every version" : $"{from} on (newest {newest}; --since VERSION or --all-versions for older)";
        Console.WriteLine($"Why checks were skipped and predictions unknown in {folder}, {window}: {sessionsKept} of {sessions.Count} sessions, {streamsKept} of {streams.Count} streams");
        Console.WriteLine($"  checks: {string.Join(", ", checkedBy.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value.Checked} checked, {pair.Value.Skipped} skipped"))}");
        Console.WriteLine($"  skips by group: {string.Join(", ", groups.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}"))}");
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
            Console.WriteLine($"  {counted.Count,6}  {versions,-13} {parts[0],-9} {parts[1]}{(cards.Length > 0 ? $"  [{cards}]" : "")}");
        }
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

    /// <summary>A stream's mod version, from its first line (stream-started's `mod`).</summary>
    private static Version? StreamVersion(string file)
    {
        var first = Lines(file).FirstOrDefault();
        return first != null && Parse(first) is { } started ? VersionOf(Text(started, "mod")) : null;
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
