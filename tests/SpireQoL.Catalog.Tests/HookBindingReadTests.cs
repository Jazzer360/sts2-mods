using System.Text.Json;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The read models' bindings on the game's code (decision #777): binding a spec changes nothing read. Each read model's programs, written out again with
/// every binding where it's read (HookBindings.Inlined), are the programs the hook reader read from the class's code, on both branches.
/// </summary>
public class HookBindingReadTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>The class's reading as the hook reader gives it, unbound, by its kind's reader.</summary>
    private static ModelReading Unbound(BranchCode code, ModelSpec spec)
    {
        var types = code.Assembly.GetTypes();
        Type Named(IEnumerable<Type> classes) => classes.Single(type => type.Name == spec.Name);
        return spec.Kind switch
        {
            ModelKind.Power or ModelKind.Relic => HookReader.Read(Named(HookReader.Powers(types).Concat(HookReader.Relics(types))), code.Read),
            ModelKind.Monster => HookReader.Read(Named(MonsterCode.Monsters(types)), code.Read),
            ModelKind.Card => HookReader.ReadCard(Named(HookReader.Cards(types)), code.Read),
            ModelKind.Orb => HookReader.ReadOrb(Named(HookReader.Orbs(types)), code.Read),
            ModelKind.Enchantment => HookReader.ReadEnchantment(Named(HookReader.Enchantments(types)), code.Read),
            _ => HookReader.ReadAffliction(Named(HookReader.Afflictions(types)), code.Read),
        };
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void ABoundSpecIsTheSpecItWasRead(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var differ = new List<string>();
        var bound = 0;
        foreach (var spec in code.Specs().Where(spec => spec.Unread == null))
        {
            bound += spec.Hooks.Sum(program => program.Bound?.Count ?? 0);
            var written = JsonSerializer.Serialize(HookBindings.Inlined(spec).Hooks, HookProgramJson.Options);
            var read = JsonSerializer.Serialize(Unbound(code, spec).Spec.Hooks, HookProgramJson.Options);
            if (written != read) differ.Add(spec.Name);
        }
        Assert.True(differ.Count == 0, $"{branch}: bound, then written out again, not what was read: {string.Join(", ", differ)}");
        Assert.True(bound > 0, $"{branch}: no read model binds a value");
    }
}
