using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The play logs (SimState.Fired and FiredAny, Flashed and FlashedAny): logged by appending (decision #551: PlayLog.Plus), two logs merged in one array
/// (decision #548: PlayLog.Merged over NamedSet.Merged), and a branch's every and any logs one log until a merge tells them apart. The same entries in
/// the same order as before: each is checked against the way they were made before (a set, With for each entry).
/// </summary>
public class PlayLogMergeTests
{
    private static readonly string[] Names = { "Thorns", "Thorns@1", "~Thorns", "Pen Nib", "Kunai", "Shuriken", "Orichalcum" };

    /// <summary>Two logs as MergeLog merged them before decision #548: an entry at a time through With.</summary>
    private static NamedCounts MergedBefore(NamedCounts counts, NamedCounts otherCounts, bool every)
    {
        if (ReferenceEquals(counts, otherCounts)) return counts;
        var nextCounts = every ? NamedCounts.Empty : counts;
        if (every)
        {
            foreach (var entry in counts.Items)
                if (otherCounts.Has(entry.Name)) nextCounts = nextCounts.With(entry.Name, Math.Min(entry.Amount, otherCounts[entry.Name]), Math.Min(entry.Data, otherCounts.DataOf(entry.Name)));
            return nextCounts;
        }
        foreach (var entry in otherCounts.Items) nextCounts = nextCounts.With(entry.Name, Math.Max(entry.Amount, counts[entry.Name]), Math.Max(entry.Data, counts.DataOf(entry.Name)));
        return nextCounts;
    }

    /// <summary>An entry as a log's set took it before decision #551: added to its name's numbers through With (added if new, at 0 and 0 too).</summary>
    private static NamedCounts LoggedBefore(NamedCounts counts, string name, int times, int data) =>
        times == 0 && data == 0 && counts.Has(name) ? counts : counts.With(name, counts[name] + times, counts.DataOf(name) + data);

    /// <summary>A log of random entries (names logged again among them), and the set the same entries made before.</summary>
    private static (PlayLog Log, NamedCounts Before) RandomLog(Random random, PlayLog? from = null, NamedCounts? before = null)
    {
        var log = from ?? PlayLog.Empty;
        var counts = before ?? NamedCounts.Empty;
        for (var i = random.Next(12); i > 0; i--)
        {
            var name = Names[random.Next(Names.Length)];
            var times = random.Next(2);
            var data = random.Next(-1, 9);
            log = log.Plus(name, times, data);
            counts = LoggedBefore(counts, name, times, data);
        }
        return (log, counts);
    }

    [Fact]
    public void AnAppendedLogReadsAsTheSetItsEntriesMade()
    {
        var random = new Random(551);
        for (var trial = 0; trial < 2_000; trial++)
        {
            var (log, before) = RandomLog(random);
            // Read before its set is worked out (each entry looked at), then through the set.
            foreach (var name in Names)
                Assert.Equal((before.Has(name), before[name], before.DataOf(name)), (log.Has(name), log[name], log.DataOf(name)));
            Assert.Equal(before.Items, log.Items);
            Assert.Equal(before.Digest, log.Counts.Digest);
            foreach (var name in Names) Assert.Equal((before[name], before.DataOf(name)), (log[name], log.DataOf(name)));
        }
    }

    [Fact]
    public void LogsThatGrewFromOneLogChangeNoneOfEachOther()
    {
        var random = new Random(5510);
        for (var trial = 0; trial < 500; trial++)
        {
            var (start, startBefore) = RandomLog(random);
            var startItems = start.Items;
            // Two branches from one log: the first takes the next place in its array, the second copies; then each grows on.
            var (first, firstBefore) = RandomLog(random, start, startBefore);
            var (second, secondBefore) = RandomLog(random, start, startBefore);
            var (later, laterBefore) = RandomLog(random, first, firstBefore);
            Assert.Equal(startItems, start.Items);
            Assert.Equal(startBefore.Items, new PlayLog(start.Items).Items);
            Assert.Equal(firstBefore.Items, first.Items);
            Assert.Equal(secondBefore.Items, second.Items);
            Assert.Equal(laterBefore.Items, later.Items);
        }
    }

    [Fact]
    public void LogsGrowingFromOneLogOnManyThreadsEachKeepTheirOwnEntries()
    {
        var start = PlayLog.Empty.Plus("Thorns", times: 1, data: 2).Plus("Kunai", times: 1, data: 0);
        var results = new PlayLog[64];
        Parallel.For(0, results.Length, branch =>
        {
            var log = start;
            for (var entry = 0; entry < 20; entry++) log = log.Plus($"Relic{branch}", times: 1, data: entry);
            results[branch] = log;
        });
        Assert.Equal(new[] { "Thorns", "Kunai" }, start.Items.Select(entry => entry.Name));
        for (var i = 0; i < results.Length; i++)
        {
            Assert.Equal(new[] { "Thorns", "Kunai", $"Relic{i}" }, results[i].Items.Select(entry => entry.Name));
            Assert.Equal((20, 190), (results[i][$"Relic{i}"], results[i].DataOf($"Relic{i}")));
        }
    }

    [Fact]
    public void TwoLogsMergeAsTheyDidEntryByEntry()
    {
        var random = new Random(548);
        for (var trial = 0; trial < 2_000; trial++)
        {
            var (log, before) = RandomLog(random);
            var (other, otherBefore) = random.Next(3) == 0 ? RandomLog(random, log, before) : RandomLog(random);
            foreach (var every in new[] { true, false })
            {
                var merged = SimState.MergeLog(log, other, every);
                Assert.Equal(MergedBefore(before, otherBefore, every).Items, merged.Items);
                Assert.Equal(MergedBefore(before, otherBefore, every).Digest, merged.Counts.Digest);
            }
        }
    }

    [Fact]
    public void AMergeThatChangesNothingKeepsTheLog()
    {
        var log = PlayLog.Empty.Plus("Thorns", times: 2, data: 3).Plus("Kunai", times: 1, data: 0);
        var same = PlayLog.Empty.Plus("Thorns", times: 1, data: 1).Plus("Kunai", times: 1, data: 0).Plus("Thorns", times: 1, data: 2);
        Assert.Same(log, SimState.MergeLog(log, same, every: true));
        Assert.Same(log, SimState.MergeLog(log, same, every: false));
        Assert.Same(log, SimState.MergeLog(log, PlayLog.Empty, every: false));
        // A log logging nothing new (a name it has, at 0 and 0) is the log itself.
        Assert.Same(log, log.Plus("Kunai", times: 0, data: 0));
    }

    private static PlayLog LogOf(int entries)
    {
        var log = PlayLog.Empty;
        for (var entry = 0; entry < entries; entry++) log = log.Plus(Names[entry % Names.Length], times: 1, data: entry);
        return log;
    }

    /// <summary>
    /// An entry logged at the end of a log makes the new log alone, however long the log (a set copied its every entry: decision #551); a branch beside
    /// it copies the entries once, added up, with room to append after them.
    /// </summary>
    [Fact]
    public void AnEntryLoggedAtALogsEndMakesOnlyTheNewLog()
    {
        long BytesToLog(PlayLog log)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            log.Plus("Kunai", times: 1, data: 2);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        BytesToLog(LogOf(entries: 3)); // warm up
        var shortLog = BytesToLog(LogOf(entries: 3));
        var longLog = BytesToLog(LogOf(entries: 20));
        Assert.Equal(shortLog, longLog);
        Assert.InRange(shortLog, 1, 48);

        var start = LogOf(entries: 20);
        var first = start.Plus("Akabeko", times: 1, data: 0);
        var beside = start.Plus("Akabeko", times: 1, data: 0);
        Assert.NotSame(first, beside);
        Assert.Equal(first.Items, beside.Items);
        Assert.Equal(Names.Length + 1, beside.Count);
    }

    /// <summary>A merge that changes nothing makes nothing, names logged twice or not (the merges of identical branches, most of a step's).</summary>
    [Fact]
    public void AMergeThatChangesNothingMakesNothing()
    {
        var log = LogOf(entries: 20);
        var smaller = LogOf(entries: 12);
        var other = LogOf(entries: 20).Plus("Thorns", times: 0, data: 0);
        SimState.MergeLog(log, smaller, every: true);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var any = SimState.MergeLog(log, smaller, every: false);
        var every = SimState.MergeLog(smaller, log, every: true);
        var same = SimState.MergeLog(log, other, every: true);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, bytes);
        Assert.Same(log, any);
        Assert.Same(smaller, every);
        Assert.Same(log, same);
    }

    [Fact]
    public void ALogIsWrittenAsTheSetItReadsAs()
    {
        var state = new SimState();
        state.LogFired("Thorns", amount: 3);
        state.LogFired("Kunai");
        state.LogFired("Thorns", amount: 2);
        var json = state.ToJson();
        Assert.Contains("\"Fired\":{\"Items\":[{\"Name\":\"Thorns\",\"Amount\":2,\"Data\":5},{\"Name\":\"Kunai\",\"Amount\":1,\"Data\":0}]}", json);
        var read = SimState.FromJson(json);
        Assert.Equal(state.Fired.Items, read.Fired.Items);
        Assert.Equal(state.FiredAny.Items, read.FiredAny.Items);
        Assert.Empty(read.Flashed.Items);
    }

    [Fact]
    public void ABranchsTwoLogsAreOneLogUntilAMergeTellsThemApart()
    {
        var state = new SimState();
        state.LogFired("Thorns", amount: 3);
        state.LogFlash("Thorns", owner: Who.You);
        Assert.Same(state.Fired, state.FiredAny);
        Assert.Same(state.Flashed, state.FlashedAny);
        var other = new SimState();
        other.LogFired("Kunai", amount: 1);
        state.MergeResults(other);
        // Every: in both, none; any: in either, both.
        Assert.Empty(state.Fired.Items);
        Assert.Equal(new[] { "Thorns", "Kunai" }, state.FiredAny.Items.Select(entry => entry.Name));
        state.LogFired("Thorns", amount: 2);
        Assert.Equal((1, 2), (state.Fired["Thorns"], state.Fired.DataOf("Thorns")));
        Assert.Equal((2, 5), (state.FiredAny["Thorns"], state.FiredAny.DataOf("Thorns")));
    }
}
