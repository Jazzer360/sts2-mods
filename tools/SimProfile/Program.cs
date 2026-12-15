using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using SpireQoL.Sim;
using SpireQoL.Sim.Tests;

namespace SimProfile;

/// <summary>
/// The simulator's Release build on the simulator tests' performance scenarios, their golden fights and, with --reports, the start states of your own
/// dev reports (each report's simulator start state: its turn forecast, a branch key and a state copy), with time, bytes allocated, copies and states
/// held, and one state copy's size by part (docs/DEVELOPMENT.md "Profiling the simulator"). Each timing is the best of --repeat runs, after a warm-up.
/// Nothing is written: it prints a report.
/// </summary>
internal static class Program
{
    private const string Usage = """
        tools/SimProfile: profiles the simulator's Release build (run it with -c Release).
          --repeat N         best of N runs for each timing (default 5)
          --only PARTS       a comma-separated list of: scenarios, golden, copy, caps, reports (default: all but caps and reports)
          --reports [DIR]    also your dev reports' start states (default DIR: %USERPROFILE%\SpireQoL-dev\reports)
          --scenario NAME    of the performance scenarios, only those whose name holds NAME (to trace one board's allocations)
          --forecasts-only   of your dev reports, only their forecasts, no key or copy timed (to trace the forecasts' allocations)
          --unknowns [DIR]   only: your dev reports' unknowns, each reason a simulation of theirs left unmodelled, ranked by the reports it's in
                             (their forecasts from sim_state and sim_state_after, and their play from sim_state; default DIR as --reports)
          --reasons [DIR]    only: why your dev sessions' checks were skipped (sessions.jsonl) and their predictions unknown (stream-*.jsonl),
                             each reason with the oldest and newest mod version it came from and a play's with its cards, most first
                             (default DIR: %USERPROFILE%\SpireQoL-dev);
                             the current versions only (the newest minor line there) unless --since VERSION or --all-versions; --top N rows (40)
        """;

    private static int Main(string[] args)
    {
        var repeat = 5;
        var parts = new HashSet<string>(new[] { "scenarios", "golden", "copy" }, StringComparer.Ordinal);
        string? reports = null;
        string? scenario = null;
        var forecastsOnly = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--repeat" when i + 1 < args.Length && int.TryParse(args[i + 1], out var times) && times > 0:
                    repeat = times;
                    i++;
                    break;
                case "--only" when i + 1 < args.Length:
                    parts = new HashSet<string>(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.Ordinal);
                    break;
                case "--scenario" when i + 1 < args.Length:
                    scenario = args[++i];
                    break;
                case "--forecasts-only":
                    forecastsOnly = true;
                    break;
                case "--reasons":
                    return ReasonsFrom(args, i + 1);
                case "--unknowns":
                    return Unknowns(i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : DefaultReports);
                case "--reports":
                    reports = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i]
                        : DefaultReports;
                    parts.Add("reports");
                    break;
                default:
                    Console.Error.WriteLine(Usage);
                    return 1;
            }
        }
#if DEBUG
        Console.WriteLine("Warning: a Debug build, about four times slower than the game's: run it with -c Release.");
#endif
        // The read models as the simulator tests have them (ReadModels/*.json, which the catalog tests write from the installed game's code).
        ReadModelsFile.Use();
        Console.WriteLine($"SimProfile: best of {repeat} runs, {Environment.ProcessorCount} processors, .NET {Environment.Version}");
        if (parts.Contains("scenarios")) Scenarios(repeat, scenario);
        if (parts.Contains("golden")) Golden(repeat);
        if (parts.Contains("copy")) CopyByPart();
        if (parts.Contains("caps")) Caps();
        if (parts.Contains("reports"))
        {
            if (reports == null || !Directory.Exists(reports))
            {
                Console.Error.WriteLine($"No reports folder: {reports ?? "(none given)"}");
                return 1;
            }
            Reports(reports, repeat, forecastsOnly);
        }
        return 0;
    }

    /// <summary>Your dev reports' folder.</summary>
    private static string DefaultReports => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SpireQoL-dev", "reports");
    private static string DefaultDevFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SpireQoL-dev");

    /// <summary>One measured run: its time, the bytes it allocated on this thread, and the most work any of its simulations did.</summary>
    private readonly record struct Run(double Ms, long Bytes, int Copies, int Stepped, int Steps, int Held)
    {
        public static Run Best(IEnumerable<Run> runs) => runs.MinBy(run => run.Ms);
    }

    /// <summary>Runs <paramref name="work"/> once to warm up, then <paramref name="repeat"/> times, and returns each run's measures.</summary>
    private static List<Run> Measure(int repeat, Func<Run> work)
    {
        work();
        var runs = new List<Run>(repeat);
        for (var i = 0; i < repeat; i++)
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var stopwatch = Stopwatch.StartNew();
            var counts = work();
            stopwatch.Stop();
            runs.Add(counts with { Ms = stopwatch.Elapsed.TotalMilliseconds, Bytes = GC.GetAllocatedBytesForCurrentThread() - bytes });
        }
        return runs;
    }

    /// <summary>Simulations of one start, the most work any of them did.</summary>
    private static Run Simulate(SimState state, IReadOnlyList<SimPlay?> plays)
    {
        int copies = 0, stepped = 0, steps = 0, held = 0;
        foreach (var play in plays)
        {
            var outcome = SimEngine.Run(state, play);
            copies = Math.Max(copies, outcome.Copies);
            stepped = Math.Max(stepped, outcome.Stepped);
            steps = Math.Max(steps, outcome.Steps);
            held = Math.Max(held, outcome.PeakHeld);
        }
        return new Run(Ms: 0, Bytes: 0, copies, stepped, steps, held);
    }

    private static string Mb(double bytes) => (bytes / 1_000_000).ToString("0.000", CultureInfo.InvariantCulture);

    private static string Number(double value, string format = "0.000") => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>SimPerformanceTests' scenarios and its projection of a big board, a simulation's time and bytes.</summary>
    private static void Scenarios(int repeat, string? only)
    {
        bool Picked(string name) => only == null || name.Contains(only, StringComparison.OrdinalIgnoreCase);
        Console.WriteLine();
        Console.WriteLine("Performance scenarios (SimPerformanceTests), per simulation:");
        Console.WriteLine($"  {"scenario",-32} {"sims",5} {"ms",9} {"MB",9} {"copies",8} {"stepped",8} {"steps",6} {"held",7}");
        foreach (var row in SimPerformanceTests.Scenarios())
        {
            var name = (string)row[0];
            if (!Picked(name)) continue;
            var (state, plays) = SimPerformanceTests.Build(name);
            var best = Run.Best(Measure(repeat, () => Simulate(state, plays)));
            Console.WriteLine($"  {name,-32} {plays.Count,5} {Number(best.Ms / plays.Count),9} {Mb((double)best.Bytes / plays.Count),9} {best.Copies,8} {best.Stepped,8} {best.Steps,6} {best.Held,7}");
        }
        if (!Picked("projection of a big board")) return;
        var (board, turns) = ProjectionTests.BigBoard();
        var projection = Run.Best(Measure(repeat, () =>
        {
            var projected = SimEngine.Project(board, turns);
            return new Run(Ms: 0, Bytes: 0, projected.Copies, projected.Stepped, projected.Steps, projected.PeakHeld);
        }));
        Console.WriteLine($"  {"projection of a big board",-32} {1,5} {Number(projection.Ms),9} {Mb(projection.Bytes),9} {projection.Copies,8} {projection.Stepped,8} {projection.Steps,6} {projection.Held,7}");
    }

    /// <summary>SinglePlayerGoldenTests' 600 fights: their total time and bytes, and the slowest.</summary>
    private static void Golden(int repeat)
    {
        const int fights = 600;
        var scenarios = Enumerable.Range(0, fights).Select(SinglePlayerGoldenTests.Scenario).ToList();
        var each = new double[fights];
        var runs = Measure(repeat, () =>
        {
            int copies = 0, held = 0;
            for (var i = 0; i < fights; i++)
            {
                var stopwatch = Stopwatch.StartNew();
                var outcome = SimEngine.Run(scenarios[i].State, scenarios[i].Play);
                each[i] = Math.Min(each[i] == 0 ? double.MaxValue : each[i], stopwatch.Elapsed.TotalMilliseconds);
                copies += outcome.Copies;
                held = Math.Max(held, outcome.PeakHeld);
            }
            return new Run(Ms: 0, Bytes: 0, copies, Stepped: 0, Steps: 0, held);
        });
        var best = Run.Best(runs);
        var sorted = each.Order().ToArray();
        var slowest = Array.IndexOf(each, sorted[^1]);
        Console.WriteLine();
        Console.WriteLine($"Golden fights (SinglePlayerGoldenTests): {fights} fights in {Number(best.Ms, "0.0")} ms, {Mb(best.Bytes)} MB, {best.Copies} copies, "
            + $"most held {best.Held}; a fight's median {Number(sorted[fights / 2], "0.0000")} ms, p99 {Number(sorted[fights * 99 / 100])} ms, the slowest #{slowest} {Number(sorted[^1])} ms");
    }

    /// <summary>
    /// One state copy (SimState.Clone) of the four Defects scenario's start (four enemies, three shared teammates) as a run makes it, by part: each object
    /// a copy makes, its size (an instance's own bytes, worked out by allocating one) and its fields. Its enemies are shared (decisions #545, #546): each
    /// one a state changes is copied then, at the size shown.
    /// </summary>
    private static void CopyByPart()
    {
        var (state, _) = SimPerformanceTests.Build("four Defects");
        state.Work = new SimWork(); // inside a run: the copy shares the enemies
        state.Clone(); // warm up
        var total = BytesOf(() => state.Clone());
        Console.WriteLine();
        Console.WriteLine($"One state copy inside a run (four Defects' start: {state.Enemies.Count} shared enemies, {state.Teammates.Count} shared teammates): {total} bytes");
        void Part(string what, Type type, int count)
        {
            RuntimeHelpers.GetUninitializedObject(type); // warm up: the first makes the type's own cache
            var size = BytesOf(() => RuntimeHelpers.GetUninitializedObject(type));
            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length;
            Console.WriteLine($"  {what,-28} {count,2} x {size,5} B = {count * size,6} B   {fields} fields");
        }
        Part("the state (SimState)", typeof(SimState), 1);
        Part("you (SimPlayer)", typeof(SimPlayer), 1);
        Part("an enemy (SimEnemy)", typeof(SimEnemy), 0);
        var list = BytesOf(() => new List<SimEnemy>(state.Enemies.Count));
        Console.WriteLine($"  {"the enemy list",-28} {1,2} x {list,5} B = {list,6} B");
        if (state.Log) Console.WriteLine("  the end-of-turn logs (Log on): four lists more");
    }

    /// <summary>
    /// The searches a cap stopped in a dev review (the simulator tests' Cases/Caps: a report's start state and the card's play), once each with the
    /// game's caps: whether it finished or which cap stopped it, its steps, copies, most states held and time. Each takes seconds: run once, not best of.
    /// </summary>
    private static void Caps()
    {
        Console.WriteLine();
        Console.WriteLine("Capped searches (Cases/Caps), with the game's caps, one run each:");
        Console.WriteLine($"  {"case",-28} {"ended",-16} {"steps",9} {"copies",9} {"held",8} {"branches",8} {"ms",8}");
        foreach (var path in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Cases", "Caps"), "*.json").Order(StringComparer.Ordinal))
        {
            var file = Path.GetFileName(path);
            var (state, play) = SimPerformanceTests.CapCase(file);
            var stopwatch = Stopwatch.StartNew();
            var outcome = SimEngine.Run(state, SimScript.Of(play), new SimWork());
            stopwatch.Stop();
            Console.WriteLine($"  {Path.GetFileNameWithoutExtension(file),-28} {(outcome.Truncated ? outcome.CapHit : "finished"),-16} {outcome.Steps,9} {outcome.Copies,9} {outcome.PeakHeld,8} "
                + $"{outcome.Branches.Count,8} {Number(stopwatch.Elapsed.TotalMilliseconds, "0"),8}");
        }
    }

    /// <summary>The bytes <paramref name="make"/> allocates on this thread (its result kept until then).</summary>
    private static long BytesOf(Func<object> make)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var made = make();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(made);
        return bytes;
    }

    /// <summary>
    /// The start states your dev reports carry (each report's extra.sim_state, the board the simulation started from): its turn forecast's time,
    /// bytes, copies and states held, and a branch key's and a state copy's time and a copy's bytes. Read at run time; nothing is kept.
    /// </summary>
    private static void Reports(string folder, int repeat, bool forecastsOnly)
    {
        var states = new List<(string File, SimState State)>();
        var unread = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                using var report = JsonDocument.Parse(File.ReadAllText(file));
                if (!report.RootElement.TryGetProperty("extra", out var extra) || !extra.TryGetProperty("sim_state", out var start)) continue;
                states.Add((Path.GetFileName(file), ReportStarts.State(start.ValueKind == JsonValueKind.String ? start.GetString()! : start.GetRawText())));
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                unread++; // a report from an older format: its state no longer loads
            }
        }
        Console.WriteLine();
        Console.WriteLine($"Dev reports ({folder}): {states.Count} start states{(unread > 0 ? $", {unread} that no longer load" : "")}");
        if (states.Count == 0) return;
        var forecast = new double[states.Count];
        long bytes = 0, copyBytes = 0;
        double keyNs = 0, keyBytes = 0, copyNs = 0;
        int copies = 0, held = 0;
        for (var i = 0; i < states.Count; i++)
        {
            var state = states[i].State;
            var best = Run.Best(Measure(repeat, () => Simulate(state, new SimPlay?[] { null })));
            forecast[i] = best.Ms;
            bytes += best.Bytes;
            copies += best.Copies;
            held = Math.Max(held, best.Held);
            if (forecastsOnly) continue;
            // A key and a copy as a search makes them: of its run's start (SimState.StartOfRun), whose teammates' keys are kept while they're shared.
            const int times = 2_000;
            var searched = SimState.StartOfRun(state, new SimWork { CopyCap = long.MaxValue });
            var key = Measure(repeat, () =>
            {
                long sum = 0;
                for (var time = 0; time < times; time++) sum += searched.Key();
                GC.KeepAlive(sum);
                return default;
            });
            keyNs += Run.Best(key).Ms * 1_000_000 / times;
            keyBytes += (double)Run.Best(key).Bytes / times;
            var copy = Measure(repeat, () =>
            {
                for (var time = 0; time < times; time++) GC.KeepAlive(searched.Clone());
                return default;
            });
            copyNs += Run.Best(copy).Ms * 1_000_000 / times;
            copyBytes += BytesOf(() => searched.Clone());
        }
        var sorted = forecast.Order().ToArray();
        var slowest = Array.IndexOf(forecast, sorted[^1]);
        Console.WriteLine($"  a forecast: median {Number(sorted[sorted.Length / 2], "0.0000")} ms, mean {Number(forecast.Average(), "0.0000")} ms, the slowest "
            + $"{Number(sorted[^1])} ms ({states[slowest].File}); {Number(bytes / 1024.0 / states.Count, "0.0")} KB and {Number((double)copies / states.Count, "0.0")} copies a forecast, most held {held}");
        if (!forecastsOnly) Console.WriteLine($"  a branch key {Number(keyNs / states.Count, "0")} ns and {Number(keyBytes / states.Count, "0")} bytes; a state copy {Number(copyNs / states.Count, "0")} ns and {Number((double)copyBytes / states.Count, "0")} bytes");
    }

    /// <summary>One reason's count (Unknowns): the reports it's in, the simulations, and whether only the enemies' turn's end left it.</summary>
    private sealed class Counted
    {
        public readonly HashSet<string> Reports = new(StringComparer.Ordinal);
        public int Simulations;
        public bool AtTheirTurnEnd = true;
    }

    /// <summary>--reasons [DIR] [--since VERSION | --all-versions] [--top N]: DevReasons over the dev folder (decision #868).</summary>
    private static int ReasonsFrom(string[] args, int next)
    {
        var folder = next < args.Length && !args[next].StartsWith("--", StringComparison.Ordinal) ? args[next++] : DefaultDevFolder;
        string? since = null;
        var allVersions = false;
        var top = 40;
        for (var i = next; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--since" when i + 1 < args.Length:
                    since = args[++i];
                    break;
                case "--all-versions":
                    allVersions = true;
                    break;
                case "--top" when i + 1 < args.Length && int.TryParse(args[i + 1], out var rows) && rows > 0:
                    top = rows;
                    i++;
                    break;
                default:
                    Console.Error.WriteLine(Usage);
                    return 1;
            }
        }
        return DevReasons.Run(folder, since, allVersions, top);
    }

    /// <summary>
    /// What your dev reports' simulations leave unknown (decision #865): each report's start states read whatever format wrote them (ReportStarts), its turn
    /// forecast from its start state and from the state after its play (sim_state_after), and its play (sim_play) from its start, each with the game's caps;
    /// every reason a branch carries (SimState.Unmodelled, and UnmodelledAtTheirTurnEnd: what the enemies' turn's end left unknown), counted once a report
    /// and once a simulation, most reports first. A gap's rank in what you play; a report older than a field the simulator reads has it unset, so a reason can be its age. Reports that don't read are counted by their error.
    /// </summary>
    private static int Unknowns(string folder)
    {
        if (!Directory.Exists(folder))
        {
            Console.Error.WriteLine($"No reports folder: {folder}");
            return 1;
        }
        ReadModelsFile.Use();
        var reasons = new Dictionary<string, Counted>(StringComparer.Ordinal);
        var unread = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int reports = 0, simulations = 0, unknown = 0, capped = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            ReportStarts.Starts? starts;
            try { starts = ReportStarts.Read(File.ReadAllText(file)); }
            catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException)
            {
                var why = exception.Message.Split('\n')[0];
                if (!unread.TryGetValue(why, out var files)) unread[why] = files = new List<string>();
                files.Add(name);
                continue;
            }
            if (starts == null) continue;
            reports++;
            var runs = new List<(SimState State, SimPlay? Play)> { (starts.State, null) };
            if (starts.After != null) runs.Add((starts.After, null));
            if (starts.Play != null) runs.Add((starts.State, starts.Play));
            foreach (var (state, play) in runs)
            {
                simulations++;
                var outcome = SimEngine.Run(state, play == null ? null : SimScript.Of(play), new SimWork());
                if (outcome.Truncated) capped++;
                var met = outcome.Branches.Select(branch => (Why: branch.Unmodelled, AtTheirTurnEnd: false))
                    .Concat(outcome.Branches.Select(branch => (Why: branch.UnmodelledAtTheirTurnEnd, AtTheirTurnEnd: true)))
                    .Where(reason => reason.Why != null).DistinctBy(reason => reason.Why).ToList();
                if (met.Count > 0) unknown++;
                foreach (var (why, atTheirTurnEnd) in met)
                {
                    if (!reasons.TryGetValue(why!, out var counted)) reasons[why!] = counted = new Counted();
                    counted.Reports.Add(name);
                    counted.Simulations++;
                    counted.AtTheirTurnEnd &= atTheirTurnEnd;
                }
            }
        }
        Console.WriteLine($"Unknowns in your dev reports ({folder}): {reports} reports read, {simulations} simulations, {unknown} with a branch unknown, {capped} stopped at a cap");
        Console.WriteLine($"  {"reports",7} {"sims",5}  reason (\"[their turn's end]\": only what the enemies' turn's end left unknown)");
        foreach (var (why, counted) in reasons.OrderByDescending(pair => pair.Value.Reports.Count).ThenByDescending(pair => pair.Value.Simulations).ThenBy(pair => pair.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {counted.Reports.Count,7} {counted.Simulations,5}  {(counted.AtTheirTurnEnd ? "[their turn's end] " : "")}{why} (e.g. {counted.Reports.Min(StringComparer.Ordinal)})");
        if (unread.Count == 0) return 0;
        Console.WriteLine($"Reports that don't read: {unread.Values.Sum(files => files.Count)}");
        foreach (var (why, files) in unread.OrderByDescending(pair => pair.Value.Count))
            Console.WriteLine($"  {files.Count,4}  {why} (e.g. {files[0]})");
        return 0;
    }
}
