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
}
