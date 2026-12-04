using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The play logs (SimState.Fired and FiredAny, Flashed and FlashedAny) as decision #548 makes them: an entry logged in one look (NamedSet.Plus), two
/// logs merged in one array (NamedSet.Merged), and a branch's every and any logs one set until a merge tells them apart. The same entries in the same
/// order as before: each is checked against the way they were made before (With for each entry).
/// </summary>
public class PlayLogMergeTests
{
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

    private static NamedCounts RandomLog(Random random)
    {
        var log = NamedCounts.Empty;
        var names = new[] { "Thorns", "Thorns@1", "~Thorns", "Pen Nib", "Kunai", "Shuriken", "Orichalcum" };
        for (var i = random.Next(6); i > 0; i--)
            log = log.With(names[random.Next(names.Length)], random.Next(4), random.Next(-1, 9));
        return log;
    }

    [Fact]
    public void TwoLogsMergeAsTheyDidEntryByEntry()
    {
        var random = new Random(548);
        for (var trial = 0; trial < 2_000; trial++)
        {
            var log = RandomLog(random);
            var other = RandomLog(random);
            foreach (var every in new[] { true, false })
            {
                var merged = SimState.MergeLog(log, other, every);
                Assert.Equal(MergedBefore(log, other, every).Items, merged.Items);
                Assert.Equal(MergedBefore(log, other, every).Digest, merged.Digest);
            }
        }
    }

    [Fact]
    public void AMergeThatChangesNothingKeepsTheSet()
    {
        var log = NamedCounts.Empty.With("Thorns", amount: 2, data: 3).With("Kunai", amount: 1, data: 0);
        var same = NamedCounts.Empty.With("Thorns", amount: 2, data: 3).With("Kunai", amount: 1, data: 0);
        Assert.Same(log, SimState.MergeLog(log, same, every: true));
        Assert.Same(log, SimState.MergeLog(log, same, every: false));
        Assert.Same(log, SimState.MergeLog(log, NamedCounts.Empty, every: false));
    }

    [Fact]
    public void AnEntryLoggedInOneLookIsTheOneWithMade()
    {
        var random = new Random(5480);
        for (var trial = 0; trial < 2_000; trial++)
        {
            var log = RandomLog(random);
            var name = new[] { "Thorns", "Kunai", "Akabeko" }[random.Next(3)];
            var times = random.Next(2);
            var data = random.Next(-2, 3);
            Assert.Equal(log.With(name, log[name] + times, log.DataOf(name) + data).Items, log.Plus(name, times, data).Items);
        }
    }

    [Fact]
    public void ABranchsTwoLogsAreOneSetUntilAMergeTellsThemApart()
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
