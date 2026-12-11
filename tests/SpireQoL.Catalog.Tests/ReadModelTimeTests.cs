using System.Diagnostics;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// How long the game takes to read every model from its code as it starts (ReadModels.Specs, binding included: decisions #777, #780; measured, decision #782), held to a
/// generous bound: the game reads them on a worker as it loads (ModEntry.StartReadingCode logs "[load] N models read from the game's code in X ms"), and
/// a reading that grows past the bound is one a player waits on before their first fight's predictions. Binding is timed on its own too, over the same
/// classes' readings: it writes each value out to tell two alike, so a change that made it cost what the reading does would show here first.
/// </summary>
public class ReadModelTimeTests(ITestOutputHelper output)
{
    /// <summary>The most every model's reading may take, binding included (about 3 s in the game; the test runs beside the others, so far more).</summary>
    private static readonly TimeSpan MostToRead = TimeSpan.FromSeconds(60);

    /// <summary>The most binding every reading may take (well under a second alone).</summary>
    private static readonly TimeSpan MostToBind = TimeSpan.FromSeconds(10);

    [Fact]
    public void EveryModelIsReadAndBoundWithinItsBound()
    {
        var types = CoverageLedger.ModelTypes().ToList();
        var watch = Stopwatch.StartNew();
        var specs = ReadModels.Specs(types, RuntimeCode.Read);
        var read = watch.Elapsed;
        // The same classes' readings as Specs reads them, before they're bound, then bound alone.
        var readings = new List<ModelSpec>();
        void Add(Func<ModelReading> reading)
        {
            try { readings.Add(reading().Spec); }
            catch (Exception) { /* not read: Specs keeps it as a gap, nothing to bind */ }
        }
        foreach (var type in HookReader.Powers(types).Concat(HookReader.Relics(types)).Concat(MonsterCode.Monsters(types).Where(type => !type.IsAbstract)))
            Add(() => HookReader.Read(type, RuntimeCode.Read));
        foreach (var type in HookReader.Cards(types)) Add(() => HookReader.ReadCard(type, RuntimeCode.Read));
        foreach (var type in HookReader.Orbs(types)) Add(() => HookReader.ReadOrb(type, RuntimeCode.Read));
        foreach (var type in HookReader.Enchantments(types)) Add(() => HookReader.ReadEnchantment(type, RuntimeCode.Read));
        foreach (var type in HookReader.Afflictions(types)) Add(() => HookReader.ReadAffliction(type, RuntimeCode.Read));
        watch.Restart();
        var bindings = readings.Sum(spec => HookBindings.Bound(spec).Hooks.Sum(program => program.Bound?.Count ?? 0));
        var bind = watch.Elapsed;
        output.WriteLine($"{specs.Count} models read from the game's code in {read.TotalMilliseconds:F0} ms; {readings.Count} classes' readings bound in {bind.TotalMilliseconds:F0} ms ({bindings} bindings)");
        Assert.True(read < MostToRead, $"{specs.Count} models read in {read.TotalMilliseconds:F0} ms, past {MostToRead.TotalMilliseconds:F0} ms");
        Assert.True(bind < MostToBind, $"{readings.Count} readings bound in {bind.TotalMilliseconds:F0} ms, past {MostToBind.TotalMilliseconds:F0} ms");
    }
}
