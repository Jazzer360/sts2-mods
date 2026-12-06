using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #611: on main the landed check reads a hit on you back from the HP it took only where nothing in the fight can change that HP on a hit on you, which
/// each class's HP-loss passes say through their own owner tests (HpLossReaches), read from their code on both branches.
/// </summary>
public class HpLossReachTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryHpLossPassIsKeptToItsOwnersHitsOrItsOwnHits(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var reaches = code.Assembly.GetTypes()
            .Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true && !type.IsNested && !type.IsAbstract)
            .Where(type => type.GetMethods().Any(method => method.Name.StartsWith("ModifyHpLost", StringComparison.Ordinal) && method.DeclaringType == type))
            .Select(type => (type.Name, Reach: HpLossReaches.Of(code.HookReading(type).Spec.Hooks)))
            .OrderBy(entry => entry.Name, StringComparer.Ordinal).Select(entry => $"{entry.Name}: {entry.Reach}").ToList();
        // Hardened Shell on an enemy can't change a hit on you; Tungsten Rod, Buffer, Intangible on you can; your Boot only acts on the hits you deal.
        var expected = new List<string>
        {
            "BeatingRemnant: ItsOwner", "BufferPower: ItsOwner", "HardenedShellPower: ItsOwner", "IntangiblePower: ItsOwner", "SlipperyPower: ItsOwner",
            "TheBoot: ItsOwnersHits", "TungstenRod: ItsOwner",
        };
        if (branch == "beta") expected.Add("HardToKillPower: ItsOwner");
        Assert.Equal(expected.Order(StringComparer.Ordinal), reaches);
    }
}
