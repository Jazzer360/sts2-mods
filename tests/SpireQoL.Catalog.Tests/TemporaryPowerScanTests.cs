using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #620: a temporary stat power is read from its code (TemporaryPowers: its BeforeApplied one PowerCmd.Apply of another power, on the target,
/// by the applier and of the amount it's given), never from the class it's built on. On both branches, the scan finds every power the game itself
/// calls temporary (ITemporaryPower) and nothing else, each landing as a stat, so a new one written the same way is caught whatever it's built on.
/// </summary>
public class TemporaryPowerScanTests
{
    public static TheoryData<string> Branches() => new() { "beta", "main" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void TheScanFindsEveryTemporaryPowerAndNothingElse(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var problems = new List<string>();
        var found = 0;
        foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Powers" && type is { IsClass: true, IsAbstract: false }).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var temporary = type.GetInterfaces().Any(face => face.Name == "ITemporaryPower");
            var stat = TemporaryPowers.StatOf(type, code.Read);
            if (stat != null) found++;
            if (temporary && stat == null) problems.Add($"{type.Name}: the game calls it temporary, and the scan doesn't read its landing as a stat");
            if (!temporary && stat != null) problems.Add($"{type.Name}: read as landing as {stat.Name}, and the game doesn't call it temporary");
            if (stat != null && stat.Name is not ("StrengthPower" or "DexterityPower" or "FocusPower" or "ThornsPower")) problems.Add($"{type.Name}: lands as {stat.Name}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(found > 20, $"only {found} temporary powers found");
    }

    [Theory]
    [InlineData("HotfixPower", "FocusPower")]
    [InlineData("HyperbeamFocusDownPower", "FocusPower")]
    [InlineData("SynchronizePower", "FocusPower")]
    [InlineData("FocusedStrikePower", "FocusPower")]
    [InlineData("PiercingWailPower", "StrengthPower")]
    [InlineData("FlexPotionPower", "StrengthPower")]
    [InlineData("SpeedPotionPower", "DexterityPower")]
    public void EachLandsAsItsStat(string power, string stat)
    {
        var code = BranchCode.Of(BranchCode.BetaPath);
        var type = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.Powers." + power)!;
        Assert.Equal(stat, TemporaryPowers.StatOf(type, code.Read)?.Name);
    }
}
