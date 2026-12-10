using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The enchantment hooks the simulator never needs to run, each told from its code on both branches (decision #726): Imbued's turn-start auto-play waits
/// on the fight's first turn, which no simulation reaches; Clone's rest-site option is out of fights. Neither is a gap, and neither is a program to run.
/// </summary>
public class EnchantmentReadingTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void ImbuedActsOnTheFirstTurnAloneAndCloneOutOfFights(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var enchantments = HookReader.Enchantments(code.Assembly.GetTypes()).ToDictionary(type => type.Name, StringComparer.Ordinal);
        foreach (var (name, hook, why) in new[]
                 {
                     ("Imbued", "AfterAutoPrePlayPhaseEntered", "the fight's first turn"),
                     ("Clone", "TryModifyRestSiteOptions", "outside fights"),
                 })
        {
            var reading = HookReader.ReadEnchantment(enchantments[name], code.Read);
            Assert.True(reading.Whole, $"{name} on {branch}: {string.Join("; ", reading.Gaps)}");
            Assert.Empty(reading.Spec.Hooks);
            // Main's Clone has no hook of its own (its rest site's option asks for it by name).
            if (reading.Hooks.SingleOrDefault(each => each.Hook == hook) is { } read) Assert.Contains(why, read.NotRun, StringComparison.Ordinal);
            else Assert.True(branch == "main" && name == "Clone", $"{name} on {branch} has no {hook}");
        }
    }

    /// <summary>
    /// The enchantments whose code reads whole with something to run that the simulator handles without compiling it, each with how (a reviewed
    /// reason, never "read from its code"). None on either reviewed build: Glam, Momentum and Vigorous stop at a hook the game's code runs live.
    /// </summary>
    private static readonly Dictionary<string, string> HandledWithoutCompiling = new(StringComparer.Ordinal);

    /// <summary>
    /// An enchantment whose code reads whole with something to run but that the simulator can't compile (ReadModel's constructor refuses it) is left out
    /// of the read models (ReadModels.Specs keeps only those it compiles), with no gap to show for it at run time unless it read whole at the reviewed
    /// builds (decision #731). So every such one fails here with why, as a power or relic read whole that stops compiling leaves the record
    /// (HookProgramTests): an enchantment read from its code that stops compiling (a reader or compiler change, a game update on a reviewed build), or a
    /// new one the compiler can't run, is taught to the compiler or reviewed in <see cref="HandledWithoutCompiling"/> with how the mod handles it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryEnchantmentReadWholeCompilesOrIsReviewed(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var offenders = new List<string>();
        var notCompiled = new HashSet<string>(StringComparer.Ordinal);
        var compiled = 0;
        foreach (var type in HookReader.Enchantments(code.Assembly.GetTypes()).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var reading = HookReader.ReadEnchantment(type, code.Read);
            if (!reading.Whole || reading.Spec.Hooks.Count == 0 && !reading.Spec.OnTopWhenShuffled) continue;
            if (NotCompiled(reading.Spec) is not { } why)
            {
                compiled++;
                continue;
            }
            notCompiled.Add(type.Name);
            if (!HandledWithoutCompiling.ContainsKey(type.Name)) offenders.Add($"{type.Name}: read whole, but the simulator can't compile it ({why})");
        }
        // A review whose class compiles now (or no longer reads whole) is stale: it's read from its code, or a gap the snapshots name.
        offenders.AddRange(HandledWithoutCompiling.Keys.Where(name => !notCompiled.Contains(name)).Select(name => $"{name}: reviewed as handled without compiling, but it isn't one now"));
        Assert.True(offenders.Count == 0, $"{branch}: " + string.Join("; ", offenders));
        // Adroit, Inky, Perfect Fit, Slither, Sown, Swift and Corrupted's own: the scan reads something.
        Assert.True(compiled >= 5, $"{branch}: only {compiled} enchantments compiled: the scan reads nothing");
    }

    /// <summary>Why the simulator can't compile a spec read whole (ReadModel's constructor refuses it), or null when it can.</summary>
    private static string? NotCompiled(ModelSpec spec)
    {
        try { _ = new ReadModel(spec); return null; }
        catch (InvalidOperationException exception) { return exception.Message; }
    }
}
