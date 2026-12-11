using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A read model matches values alike, read live or loaded (decision #778). The game reads its specs from its code as it starts; the simulator's tests
/// load them from read-models.json. Where a read model matches one value with another (a payout's amount found by its condition, the steps on one
/// condition logging one firing, its low-HP bound), the two forms must decide the same, though a loaded spec's values are separate objects where the
/// live one's may be one.
/// </summary>
public class LoadedReadModelTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>What each read model's matches decided, by its name.</summary>
    private static Dictionary<string, List<string>> MatchesOf(IEnumerable<ModelSpec> specs)
    {
        var decided = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var spec in specs)
        {
            var matches = new List<string>();
            _ = new ReadModel(spec, matches);
            decided[spec.Name] = matches;
        }
        return decided;
    }

    private static List<string> Differences(IReadOnlyCollection<ModelSpec> live, IReadOnlyCollection<ModelSpec> loaded)
    {
        var (fromLive, fromLoaded) = (MatchesOf(live), MatchesOf(loaded));
        var differ = new List<string>();
        foreach (var (name, matches) in fromLive)
        {
            if (!fromLoaded.TryGetValue(name, out var others)) differ.Add($"{name}: not loaded");
            else if (!matches.SequenceEqual(others, StringComparer.Ordinal))
                differ.Add($"{name}: live [{string.Join("; ", matches)}], loaded [{string.Join("; ", others)}]");
        }
        differ.AddRange(fromLoaded.Keys.Where(name => !fromLive.ContainsKey(name)).Select(name => $"{name}: loaded, not read live"));
        return differ;
    }

    /// <summary>The installed game's read models, read live, match as read-models.json's do (the file the simulator's tests run).</summary>
    [Fact]
    public void TheFilesReadModelsMatchAsTheInstalledGamesDo()
    {
        var path = Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Sim.Tests", "ReadModels", "read-models.json");
        var live = InstalledCode.Specs.Where(spec => spec.Unread == null).ToList();
        var loaded = HookProgramJson.Read(File.ReadAllText(path)).Where(spec => spec.Unread == null).ToList();
        var differ = Differences(live, loaded);
        Assert.True(differ.Count == 0, $"read live and loaded, matched differently:\n{string.Join("\n", differ)}");
        Assert.Contains(MatchesOf(live).Values.SelectMany(matches => matches), match => match.Contains("the condition of", StringComparison.Ordinal));
    }

    /// <summary>Each branch's read models, read live and written to the file's JSON and loaded again, match alike.</summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EachBranchsReadModelsMatchAsLoaded(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var live = BranchCode.Of(PathOf(branch)).Specs().Where(spec => spec.Unread == null).ToList();
        var loaded = HookProgramJson.Read(HookProgramJson.Write(live));
        var differ = Differences(live, loaded);
        Assert.True(differ.Count == 0, $"{branch}: read live and loaded, matched differently:\n{string.Join("\n", differ)}");
    }
}
